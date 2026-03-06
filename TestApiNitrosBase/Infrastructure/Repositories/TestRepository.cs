using System.Data;
using System.Text.Json;
using Dapper;
using Microsoft.Data.SqlClient;
using TestApiNitrosBase.Application.Abstractions;
using TestApiNitrosBase.Application.Common.Exceptions;
using TestApiNitrosBase.Application.Contracts.Requests;
using TestApiNitrosBase.Application.Contracts.Responses;
using TestApiNitrosBase.Infrastructure.Data;
using TestApiNitrosBase.Infrastructure.Sql;

namespace TestApiNitrosBase.Infrastructure.Repositories;

public sealed class TestRepository : ITestRepository
{
    private const int PendingIdempotencyStatusCode = -1;
    private static readonly TimeSpan CompletedIdempotencyTtl = TimeSpan.FromHours(24);
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private readonly ISqlConnectionFactory _connectionFactory;
    private readonly IIdempotencyContextAccessor _idempotencyContextAccessor;
    private readonly ILogger<TestRepository> _logger;

    public TestRepository(
        ISqlConnectionFactory connectionFactory,
        IIdempotencyContextAccessor idempotencyContextAccessor,
        ILogger<TestRepository> logger)
    {
        _connectionFactory = connectionFactory;
        _idempotencyContextAccessor = idempotencyContextAccessor;
        _logger = logger;
    }

    public async Task<Guid> CreateAsync(CreateTestRequest request, CancellationToken cancellationToken)
    {
        _logger.LogInformation("Начато создание теста в репозитории с именем {TestName}", request.Name);
        using var connection = _connectionFactory.CreateConnection();
        await connection.OpenAsync(cancellationToken);
        using var transaction = connection.BeginTransaction();

        try
        {
            var replay = await TryGetStoredIdempotencyResultAsync(connection, transaction, cancellationToken);
            if (replay is not null)
            {
                var replayId = DeserializeResponse<TestIdentifierResponse>(replay.ResponseBody).Id;
                _logger.LogInformation("Возвращен сохраненный idempotency результат создания теста {TestId}", replayId);
                return replayId;
            }

            await ValidateThemesExistAsync(connection, transaction, request.ThemeIds, cancellationToken);

            var testId = Guid.NewGuid();
            var now = DateTime.UtcNow;

            await ExecuteInsertTestAsync(connection, transaction, testId, request.Name, now, cancellationToken);
            await InsertThemesAsync(connection, transaction, testId, request.ThemeIds, cancellationToken);
            await InsertQuestionsAsync(connection, transaction, testId, request.Questions, cancellationToken);
            await PersistIdempotencyResultIfNeededAsync(
                connection,
                transaction,
                201,
                new TestIdentifierResponse { Id = testId },
                BuildTestLocation(testId, GetCurrentPathBase()),
                "application/json",
                cancellationToken);

            transaction.Commit();
            _logger.LogInformation("Тест создан в базе с идентификатором {TestId}", testId);
            return testId;
        }
        catch
        {
            SafeRollback(transaction);
            _logger.LogWarning("Транзакция создания теста отменена");
            throw;
        }
    }

    public async Task UpdateAsync(Guid testId, UpdateTestRequest request, CancellationToken cancellationToken)
    {
        _logger.LogInformation("Начато обновление теста {TestId}", testId);
        using var connection = _connectionFactory.CreateConnection();
        await connection.OpenAsync(cancellationToken);
        using var transaction = connection.BeginTransaction(IsolationLevel.Serializable);

        try
        {
            var replay = await TryGetStoredIdempotencyResultAsync(connection, transaction, cancellationToken);
            if (replay is not null)
            {
                _logger.LogInformation("Возвращен сохраненный idempotency результат обновления теста {TestId}", testId);
                return;
            }

            await EnsureTestExistsAsync(connection, transaction, testId, cancellationToken);
            await ValidateThemesExistAsync(connection, transaction, request.ThemeIds, cancellationToken);

            var updatedRows = await ExecuteUpdateTestAsync(
                connection,
                transaction,
                testId,
                request.Name,
                DateTime.UtcNow,
                cancellationToken);

            if (updatedRows == 0)
            {
                throw new NotFoundException($"Test '{testId}' was not found");
            }

            await connection.ExecuteAsync(new CommandDefinition(
                TestSqlQueries.DeleteTestThemesByTestId,
                new { TestId = testId },
                transaction,
                cancellationToken: cancellationToken));

            await connection.ExecuteAsync(new CommandDefinition(
                TestSqlQueries.DeleteQuestionsByTestId,
                new { TestId = testId },
                transaction,
                cancellationToken: cancellationToken));

            await InsertThemesAsync(connection, transaction, testId, request.ThemeIds, cancellationToken);
            await InsertQuestionsAsync(connection, transaction, testId, request.Questions, cancellationToken);
            await PersistIdempotencyResultIfNeededAsync(
                connection,
                transaction,
                204,
                null,
                null,
                null,
                cancellationToken);

            transaction.Commit();
            _logger.LogInformation("Тест {TestId} обновлен в базе", testId);
        }
        catch
        {
            SafeRollback(transaction);
            _logger.LogWarning("Транзакция обновления теста {TestId} отменена", testId);
            throw;
        }
    }

    public async Task DeleteAsync(Guid testId, CancellationToken cancellationToken)
    {
        _logger.LogInformation("Начато удаление теста {TestId}", testId);
        using var connection = _connectionFactory.CreateConnection();
        await connection.OpenAsync(cancellationToken);

        var affectedRows = await connection.ExecuteAsync(new CommandDefinition(
            TestSqlQueries.DeleteTestById,
            new { TestId = testId },
            cancellationToken: cancellationToken));

        if (affectedRows == 0)
        {
            _logger.LogWarning("Тест {TestId} не найден при удалении", testId);
            throw new NotFoundException($"Test '{testId}' was not found");
        }

        _logger.LogInformation("Тест {TestId} удален из базы", testId);
    }

    public async Task<Guid> CopyAsync(Guid sourceTestId, string newName, CancellationToken cancellationToken)
    {
        _logger.LogInformation("Начато копирование теста {SourceTestId} с новым именем {NewName}", sourceTestId, newName);
        using var connection = _connectionFactory.CreateConnection();
        await connection.OpenAsync(cancellationToken);
        using var transaction = connection.BeginTransaction(IsolationLevel.Serializable);

        try
        {
            var replay = await TryGetStoredIdempotencyResultAsync(connection, transaction, cancellationToken);
            if (replay is not null)
            {
                var replayId = DeserializeResponse<TestIdentifierResponse>(replay.ResponseBody).Id;
                _logger.LogInformation("Возвращен сохраненный idempotency результат копирования теста {TestId}", replayId);
                return replayId;
            }

            await EnsureTestExistsAsync(connection, transaction, sourceTestId, cancellationToken);

            var sourceQuestions = (await connection.QueryAsync<QuestionRow>(new CommandDefinition(
                TestSqlQueries.SelectQuestionsByTestId,
                new { TestId = sourceTestId },
                transaction,
                cancellationToken: cancellationToken))).ToList();

            var sourceAnswerOptions = (await connection.QueryAsync<AnswerOptionRow>(new CommandDefinition(
                TestSqlQueries.SelectAnswerOptionsByTestId,
                new { TestId = sourceTestId },
                transaction,
                cancellationToken: cancellationToken))).ToList();

            var sourceAnswerOptionsByQuestionId = sourceAnswerOptions
                .GroupBy(answerOption => answerOption.QuestionId)
                .ToDictionary(group => group.Key, group => group.ToList());

            var destinationTestId = Guid.NewGuid();
            var now = DateTime.UtcNow;

            await ExecuteInsertTestAsync(connection, transaction, destinationTestId, newName, now, cancellationToken);

            await connection.ExecuteAsync(new CommandDefinition(
                TestSqlQueries.CopyThemesToTargetTest,
                new { SourceTestId = sourceTestId, DestinationTestId = destinationTestId },
                transaction,
                cancellationToken: cancellationToken));

            foreach (var sourceQuestion in sourceQuestions)
            {
                var answerOptions = sourceAnswerOptionsByQuestionId.TryGetValue(sourceQuestion.Id, out var options)
                    ? options.Select(MapInsertAnswerOption).ToArray()
                    : Array.Empty<AnswerOptionInsertItem>();

                await InsertQuestionWithAnswerOptionsAsync(
                    connection,
                    transaction,
                    destinationTestId,
                    sourceQuestion.OrderNumber,
                    sourceQuestion.Text,
                    answerOptions,
                    cancellationToken);
            }

            await PersistIdempotencyResultIfNeededAsync(
                connection,
                transaction,
                201,
                new TestIdentifierResponse { Id = destinationTestId },
                BuildTestLocation(destinationTestId, GetCurrentPathBase()),
                "application/json",
                cancellationToken);

            transaction.Commit();
            _logger.LogInformation("Тест {SourceTestId} скопирован в тест {DestinationTestId}", sourceTestId, destinationTestId);
            return destinationTestId;
        }
        catch
        {
            SafeRollback(transaction);
            _logger.LogWarning("Транзакция копирования теста {SourceTestId} отменена", sourceTestId);
            throw;
        }
    }

    public async Task<TestDetailsResponse?> GetByIdAsync(Guid testId, CancellationToken cancellationToken)
    {
        _logger.LogInformation("Начато чтение теста {TestId} из базы", testId);
        using var connection = _connectionFactory.CreateConnection();
        await connection.OpenAsync(cancellationToken);

        var testRow = await connection.QuerySingleOrDefaultAsync<TestRow>(new CommandDefinition(
            TestSqlQueries.SelectTestHeaderById,
            new { TestId = testId },
            cancellationToken: cancellationToken));

        if (testRow is null)
        {
            _logger.LogWarning("Тест {TestId} не найден при чтении", testId);
            return null;
        }

        var themeRows = (await connection.QueryAsync<ThemeRow>(new CommandDefinition(
            TestSqlQueries.SelectThemesByTestId,
            new { TestId = testId },
            cancellationToken: cancellationToken))).ToList();

        var questionRows = (await connection.QueryAsync<QuestionRow>(new CommandDefinition(
            TestSqlQueries.SelectQuestionsByTestId,
            new { TestId = testId },
            cancellationToken: cancellationToken))).ToList();

        var answerOptionRows = (await connection.QueryAsync<AnswerOptionRow>(new CommandDefinition(
            TestSqlQueries.SelectAnswerOptionsByTestId,
            new { TestId = testId },
            cancellationToken: cancellationToken))).ToList();

        var answerOptionsByQuestionId = answerOptionRows
            .GroupBy(answerOption => answerOption.QuestionId)
            .ToDictionary(group => group.Key, group => group.Select(Map).ToArray());

        var response = new TestDetailsResponse
        {
            Id = testRow.Id,
            Name = testRow.Name,
            CreatedAtUtc = EnsureUtc(testRow.CreatedAtUtc),
            UpdatedAtUtc = EnsureUtc(testRow.UpdatedAtUtc),
            Themes = themeRows.Select(theme => new ThemeResponse
            {
                Id = theme.Id,
                Name = theme.Name
            }).ToArray(),
            Questions = questionRows.Select(question => new QuestionResponse
            {
                Id = question.Id,
                OrderNumber = question.OrderNumber,
                Text = question.Text,
                AnswerOptions = answerOptionsByQuestionId.GetValueOrDefault(question.Id, Array.Empty<AnswerOptionResponse>())
            }).ToArray()
        };

        _logger.LogInformation("Тест {TestId} прочитан из базы", testId);
        return response;
    }

    public async Task<int> CopyRandomQuestionsAsync(Guid sourceTestId, Guid destinationTestId, int questionsCount,
        CancellationToken cancellationToken)
    {
        _logger.LogInformation(
            "Начато копирование случайных вопросов из теста {SourceTestId} в тест {DestinationTestId} в количестве {QuestionsCount}",
            sourceTestId,
            destinationTestId,
            questionsCount);
        using var connection = _connectionFactory.CreateConnection();
        await connection.OpenAsync(cancellationToken);
        using var transaction = connection.BeginTransaction(IsolationLevel.Serializable);

        try
        {
            var replay = await TryGetStoredIdempotencyResultAsync(connection, transaction, cancellationToken);
            if (replay is not null)
            {
                var replayCount = DeserializeResponse<CopyRandomQuestionsResponse>(replay.ResponseBody).CopiedQuestionsCount;
                _logger.LogInformation(
                    "Возвращен сохраненный idempotency результат копирования случайных вопросов количество {CopiedCount}",
                    replayCount);
                return replayCount;
            }

            await EnsureTestExistsAsync(connection, transaction, sourceTestId, cancellationToken);
            await EnsureTestExistsAsync(connection, transaction, destinationTestId, cancellationToken);

            var sourceQuestionsCount = await connection.ExecuteScalarAsync<int>(new CommandDefinition(
                TestSqlQueries.SelectQuestionCountByTestId,
                new { TestId = sourceTestId },
                transaction,
                cancellationToken: cancellationToken));

            if (sourceQuestionsCount < questionsCount)
            {
                _logger.LogWarning(
                    "Недостаточно вопросов в источнике {SourceTestId} доступно {SourceQuestionsCount} запрошено {QuestionsCount}",
                    sourceTestId,
                    sourceQuestionsCount,
                    questionsCount);
                throw new ValidationException(
                    $"Source test contains {sourceQuestionsCount} question(s), requested {questionsCount}");
            }

            var sourceQuestions = (await connection.QueryAsync<SourceQuestionRow>(new CommandDefinition(
                TestSqlQueries.SelectRandomQuestionsByTestId,
                new { TestId = sourceTestId, QuestionsCount = questionsCount },
                transaction,
                cancellationToken: cancellationToken))).ToList();

            if (sourceQuestions.Count == 0)
            {
                await PersistIdempotencyResultIfNeededAsync(
                    connection,
                    transaction,
                    200,
                    new CopyRandomQuestionsResponse { CopiedQuestionsCount = 0 },
                    null,
                    "application/json",
                    cancellationToken);

                transaction.Commit();
                _logger.LogInformation(
                    "Копирование случайных вопросов завершено без вставки для источника {SourceTestId} и приемника {DestinationTestId}",
                    sourceTestId,
                    destinationTestId);
                return 0;
            }

            var sourceQuestionIds = sourceQuestions.Select(question => question.Id).ToArray();
            var sourceAnswerOptions = (await connection.QueryAsync<AnswerOptionRow>(new CommandDefinition(
                TestSqlQueries.SelectAnswerOptionsByQuestionIds,
                new { QuestionIds = sourceQuestionIds },
                transaction,
                cancellationToken: cancellationToken))).ToList();

            var sourceAnswerOptionsByQuestionId = sourceAnswerOptions
                .GroupBy(answerOption => answerOption.QuestionId)
                .ToDictionary(group => group.Key, group => group.ToList());

            var nextOrderNumber = await connection.ExecuteScalarAsync<int>(new CommandDefinition(
                TestSqlQueries.SelectMaxOrderNumberByTestId,
                new { TestId = destinationTestId },
                transaction,
                cancellationToken: cancellationToken));

            foreach (var sourceQuestion in sourceQuestions)
            {
                nextOrderNumber++;
                var answerOptions = sourceAnswerOptionsByQuestionId.TryGetValue(sourceQuestion.Id, out var options)
                    ? options.Select(MapInsertAnswerOption).ToArray()
                    : Array.Empty<AnswerOptionInsertItem>();

                await InsertQuestionWithAnswerOptionsAsync(
                    connection,
                    transaction,
                    destinationTestId,
                    nextOrderNumber,
                    sourceQuestion.Text,
                    answerOptions,
                    cancellationToken);
            }

            await connection.ExecuteAsync(new CommandDefinition(
                TestSqlQueries.UpdateTestUpdatedAt,
                new { TestId = destinationTestId, UpdatedAtUtc = DateTime.UtcNow },
                transaction,
                cancellationToken: cancellationToken));

            await PersistIdempotencyResultIfNeededAsync(
                connection,
                transaction,
                200,
                new CopyRandomQuestionsResponse { CopiedQuestionsCount = sourceQuestions.Count },
                null,
                "application/json",
                cancellationToken);

            transaction.Commit();
            _logger.LogInformation(
                "Скопировано {CopiedCount} случайных вопросов из теста {SourceTestId} в тест {DestinationTestId}",
                sourceQuestions.Count,
                sourceTestId,
                destinationTestId);
            return sourceQuestions.Count;
        }
        catch
        {
            SafeRollback(transaction);
            _logger.LogWarning(
                "Транзакция копирования случайных вопросов отменена для источника {SourceTestId} и приемника {DestinationTestId}",
                sourceTestId,
                destinationTestId);
            throw;
        }
    }

    public async Task<PagedResponse<TestListItemResponse>> GetPagedAsync(GetTestsQuery query,
        CancellationToken cancellationToken)
    {
        _logger.LogInformation(
            "Начато чтение списка тестов страница {PageNumber} размер {PageSize} фильтр имени {HasNameFilter} фильтр тем {ThemeFiltersCount}",
            query.PageNumber,
            query.PageSize,
            !string.IsNullOrWhiteSpace(query.Name),
            query.ThemeIds.Count);
        using var connection = _connectionFactory.CreateConnection();
        await connection.OpenAsync(cancellationToken);

        var whereParts = new List<string>();
        var parameters = new DynamicParameters();

        if (!string.IsNullOrWhiteSpace(query.Name))
        {
            whereParts.Add("t.Name LIKE @NamePattern");
            parameters.Add("NamePattern", $"%{query.Name}%");
        }

        if (query.ThemeIds.Count > 0)
        {
            whereParts.Add("""
                           EXISTS (
                               SELECT 1
                               FROM dbo.TestThemes tt
                               WHERE tt.TestId = t.Id
                                 AND tt.ThemeId IN @ThemeIds
                           )
                           """);
            parameters.Add("ThemeIds", query.ThemeIds.ToArray());
        }

        var whereClause = whereParts.Count == 0 ? string.Empty : $"WHERE {string.Join(" AND ", whereParts)}";

        var countSql = TestSqlQueries.SelectTestsPageCountTemplate.Replace("{WHERE}", whereClause);

        var totalCount = await connection.ExecuteScalarAsync<int>(new CommandDefinition(
            countSql,
            parameters,
            cancellationToken: cancellationToken));

        var offset = ((long)query.PageNumber - 1L) * query.PageSize;
        if (offset >= totalCount)
        {
            _logger.LogInformation(
                "Запрошенная страница {PageNumber} вне диапазона общее количество {TotalCount}",
                query.PageNumber,
                totalCount);
            return new PagedResponse<TestListItemResponse>
            {
                PageNumber = query.PageNumber,
                PageSize = query.PageSize,
                TotalCount = totalCount,
                Items = Array.Empty<TestListItemResponse>()
            };
        }

        parameters.Add("Offset", (int)offset);
        parameters.Add("PageSize", query.PageSize);

        var dataSql = TestSqlQueries.SelectTestsPageTemplate.Replace("{WHERE}", whereClause);

        var testRows = (await connection.QueryAsync<TestListItemRow>(new CommandDefinition(
            dataSql,
            parameters,
            cancellationToken: cancellationToken))).ToList();

        if (testRows.Count == 0)
        {
            _logger.LogInformation("Список тестов пуст для страницы {PageNumber}", query.PageNumber);
            return new PagedResponse<TestListItemResponse>
            {
                PageNumber = query.PageNumber,
                PageSize = query.PageSize,
                TotalCount = totalCount,
                Items = Array.Empty<TestListItemResponse>()
            };
        }

        var testIds = testRows.Select(row => row.Id).ToArray();
        var themeRows = (await connection.QueryAsync<ThemeByTestRow>(new CommandDefinition(
            TestSqlQueries.SelectThemesByTestIds,
            new { TestIds = testIds },
            cancellationToken: cancellationToken))).ToList();

        var themesByTestId = themeRows
            .GroupBy(row => row.TestId)
            .ToDictionary(
                group => group.Key,
                group => group.Select(row => new ThemeResponse
                {
                    Id = row.Id,
                    Name = row.Name
                }).ToArray() as IReadOnlyCollection<ThemeResponse>);

        var items = testRows.Select(row => new TestListItemResponse
        {
            Id = row.Id,
            Name = row.Name,
            CreatedAtUtc = EnsureUtc(row.CreatedAtUtc),
            UpdatedAtUtc = EnsureUtc(row.UpdatedAtUtc),
            QuestionsCount = row.QuestionsCount,
            Themes = themesByTestId.GetValueOrDefault(row.Id, Array.Empty<ThemeResponse>())
        }).ToArray();

        var response = new PagedResponse<TestListItemResponse>
        {
            PageNumber = query.PageNumber,
            PageSize = query.PageSize,
            TotalCount = totalCount,
            Items = items
        };

        _logger.LogInformation(
            "Прочитан список тестов страница {PageNumber} размер {PageSize} элементов {ItemsCount} всего {TotalCount}",
            response.PageNumber,
            response.PageSize,
            response.Items.Count,
            response.TotalCount);

        return response;
    }

    private static async Task ValidateThemesExistAsync(IDbConnection connection, IDbTransaction transaction,
        IReadOnlyCollection<Guid> themeIds, CancellationToken cancellationToken)
    {
        var existingThemesCount = await connection.ExecuteScalarAsync<int>(new CommandDefinition(
            TestSqlQueries.CountExistingThemesByIds,
            new { ThemeIds = themeIds.ToArray() },
            transaction,
            cancellationToken: cancellationToken));

        if (existingThemesCount != themeIds.Count)
        {
            throw new ValidationException("One or more specified themes do not exist");
        }
    }

    private static async Task InsertThemesAsync(IDbConnection connection, IDbTransaction transaction, Guid testId,
        IReadOnlyCollection<Guid> themeIds, CancellationToken cancellationToken)
    {
        foreach (var themeId in themeIds)
        {
            await connection.ExecuteAsync(new CommandDefinition(
                TestSqlQueries.InsertTestTheme,
                new { TestId = testId, ThemeId = themeId },
                transaction,
                cancellationToken: cancellationToken));
        }
    }

    private static async Task InsertQuestionsAsync(IDbConnection connection, IDbTransaction transaction, Guid testId,
        IReadOnlyCollection<TestQuestionRequest> questions, CancellationToken cancellationToken)
    {
        foreach (var question in questions.OrderBy(question => question.OrderNumber))
        {
            var answerOptions = question.AnswerOptions
                .Select(answerOption => new AnswerOptionInsertItem(answerOption.Text, answerOption.IsCorrect))
                .ToArray();

            await InsertQuestionWithAnswerOptionsAsync(
                connection,
                transaction,
                testId,
                question.OrderNumber,
                question.Text,
                answerOptions,
                cancellationToken);
        }
    }

    private static async Task InsertQuestionWithAnswerOptionsAsync(
        IDbConnection connection,
        IDbTransaction transaction,
        Guid testId,
        int orderNumber,
        string questionText,
        IReadOnlyCollection<AnswerOptionInsertItem> answerOptions,
        CancellationToken cancellationToken)
    {
        var questionId = Guid.NewGuid();
        await connection.ExecuteAsync(new CommandDefinition(
            TestSqlQueries.InsertQuestion,
            new
            {
                Id = questionId,
                TestId = testId,
                OrderNumber = orderNumber,
                Text = questionText
            },
            transaction,
            cancellationToken: cancellationToken));

        await InsertAnswerOptionsAsync(connection, transaction, questionId, answerOptions, cancellationToken);
    }

    private static async Task InsertAnswerOptionsAsync(
        IDbConnection connection,
        IDbTransaction transaction,
        Guid questionId,
        IReadOnlyCollection<AnswerOptionInsertItem> answerOptions,
        CancellationToken cancellationToken)
    {
        foreach (var answerOption in answerOptions)
        {
            await connection.ExecuteAsync(new CommandDefinition(
                TestSqlQueries.InsertAnswerOption,
                new
                {
                    Id = Guid.NewGuid(),
                    QuestionId = questionId,
                    Text = answerOption.Text,
                    IsCorrect = answerOption.IsCorrect
                },
                transaction,
                cancellationToken: cancellationToken));
        }
    }

    private static async Task EnsureTestExistsAsync(IDbConnection connection, IDbTransaction transaction, Guid testId,
        CancellationToken cancellationToken)
    {
        var exists = await connection.ExecuteScalarAsync<int>(new CommandDefinition(
            TestSqlQueries.SelectTestExistsById,
            new { TestId = testId },
            transaction,
            cancellationToken: cancellationToken));

        if (exists == 0)
        {
            throw new NotFoundException($"Test '{testId}' was not found");
        }
    }

    private static async Task ExecuteInsertTestAsync(IDbConnection connection, IDbTransaction transaction, Guid testId,
        string name, DateTime now, CancellationToken cancellationToken)
    {
        try
        {
            await connection.ExecuteAsync(new CommandDefinition(
                TestSqlQueries.InsertTest,
                new
                {
                    Id = testId,
                    Name = name,
                    CreatedAtUtc = now,
                    UpdatedAtUtc = now
                },
                transaction,
                cancellationToken: cancellationToken));
        }
        catch (SqlException exception) when (IsUniqueConstraintViolation(exception))
        {
            throw new ConflictException($"Test with name '{name}' already exists");
        }
    }

    private static async Task<int> ExecuteUpdateTestAsync(IDbConnection connection, IDbTransaction transaction, Guid testId,
        string name, DateTime now, CancellationToken cancellationToken)
    {
        try
        {
            return await connection.ExecuteAsync(new CommandDefinition(
                TestSqlQueries.UpdateTest,
                new
                {
                    TestId = testId,
                    Name = name,
                    UpdatedAtUtc = now
                },
                transaction,
                cancellationToken: cancellationToken));
        }
        catch (SqlException exception) when (IsUniqueConstraintViolation(exception))
        {
            throw new ConflictException($"Test with name '{name}' already exists");
        }
    }

    private async Task<IdempotencyResultRow?> TryGetStoredIdempotencyResultAsync(IDbConnection connection,
        IDbTransaction transaction, CancellationToken cancellationToken)
    {
        var context = _idempotencyContextAccessor.Current;
        if (context is null)
        {
            return null;
        }

        var existing = await connection.QuerySingleOrDefaultAsync<IdempotencyResultRow>(new CommandDefinition(
            IdempotencySqlQueries.SelectAnyByKeyAndEndpoint,
            new
            {
                Key = context.Key,
                Endpoint = context.Endpoint
            },
            transaction,
            cancellationToken: cancellationToken));

        if (existing is null)
        {
            return null;
        }

        if (!string.Equals(existing.RequestHash, context.RequestHash, StringComparison.Ordinal))
        {
            _logger.LogWarning(
                "Обнаружен конфликт idempotency ключа {IdempotencyKey} для endpoint {Endpoint}",
                context.Key,
                context.Endpoint);
            throw new ConflictException("Idempotency-Key was already used with another payload");
        }

        if (existing.ResponseStatusCode == PendingIdempotencyStatusCode)
        {
            _logger.LogInformation(
                "Найдена pending запись idempotency ключа {IdempotencyKey} для endpoint {Endpoint}",
                context.Key,
                context.Endpoint);
            return null;
        }

        _logger.LogInformation(
            "Найден сохраненный результат idempotency ключа {IdempotencyKey} для endpoint {Endpoint}",
            context.Key,
            context.Endpoint);
        MarkIdempotencyCompleted();
        return existing;
    }

    private async Task PersistIdempotencyResultIfNeededAsync(
        IDbConnection connection,
        IDbTransaction transaction,
        int responseStatusCode,
        object? responseBody,
        string? responseLocation,
        string? responseContentType,
        CancellationToken cancellationToken)
    {
        var context = _idempotencyContextAccessor.Current;
        if (context is null)
        {
            return;
        }

        var nowUtc = DateTime.UtcNow;
        var responseBodyJson = responseBody is null ? null : JsonSerializer.Serialize(responseBody, JsonOptions);
        var parameters = new
        {
            Key = context.Key,
            Endpoint = context.Endpoint,
            RequestHash = context.RequestHash,
            ResponseStatusCode = responseStatusCode,
            ResponseBody = responseBodyJson,
            ResponseLocation = responseLocation,
            ResponseContentType = responseContentType,
            ExpiresAtUtc = nowUtc.Add(CompletedIdempotencyTtl)
        };

        var updatedRows = await connection.ExecuteAsync(new CommandDefinition(
            IdempotencySqlQueries.Complete,
            parameters,
            transaction,
            cancellationToken: cancellationToken));

        if (updatedRows > 0)
        {
            MarkIdempotencyCompleted();
            return;
        }

        try
        {
            await connection.ExecuteAsync(new CommandDefinition(
                IdempotencySqlQueries.InsertCompleted,
                new
                {
                    Id = Guid.NewGuid(),
                    Key = context.Key,
                    Endpoint = context.Endpoint,
                    RequestHash = context.RequestHash,
                    ResponseStatusCode = responseStatusCode,
                    ResponseBody = responseBodyJson,
                    ResponseLocation = responseLocation,
                    ResponseContentType = responseContentType,
                    CreatedAtUtc = nowUtc,
                    ExpiresAtUtc = nowUtc.Add(CompletedIdempotencyTtl)
                },
                transaction,
                cancellationToken: cancellationToken));
            MarkIdempotencyCompleted();
        }
        catch (SqlException exception) when (IsUniqueConstraintViolation(exception))
        {
            var existing = await connection.QuerySingleOrDefaultAsync<IdempotencyResultRow>(new CommandDefinition(
                IdempotencySqlQueries.SelectAnyByKeyAndEndpoint,
                new
                {
                    Key = context.Key,
                    Endpoint = context.Endpoint
                },
                transaction,
                cancellationToken: cancellationToken));

            if (existing is null)
            {
                return;
            }

            if (!string.Equals(existing.RequestHash, context.RequestHash, StringComparison.Ordinal))
            {
                _logger.LogWarning(
                    "Обнаружен конфликт idempotency ключа {IdempotencyKey} при сохранении результата для endpoint {Endpoint}",
                    context.Key,
                    context.Endpoint);
                throw new ConflictException("Idempotency-Key was already used with another payload");
            }

            if (existing.ResponseStatusCode != PendingIdempotencyStatusCode)
            {
                MarkIdempotencyCompleted();
                return;
            }

            await connection.ExecuteAsync(new CommandDefinition(
                IdempotencySqlQueries.Complete,
                parameters,
                transaction,
                cancellationToken: cancellationToken));
            MarkIdempotencyCompleted();
        }
    }

    private void MarkIdempotencyCompleted()
    {
        var context = _idempotencyContextAccessor.Current;
        if (context is null || context.State.IsCompleted)
        {
            return;
        }

        context.State.MarkCompleted();
    }

    private static TResponse DeserializeResponse<TResponse>(string? responseBody)
    {
        if (string.IsNullOrWhiteSpace(responseBody))
        {
            throw new InvalidOperationException("Stored idempotency response body is empty");
        }

        var payload = JsonSerializer.Deserialize<TResponse>(responseBody, JsonOptions);
        if (payload is null)
        {
            throw new InvalidOperationException("Stored idempotency response body is invalid");
        }

        return payload;
    }

    private string GetCurrentPathBase()
    {
        return _idempotencyContextAccessor.Current?.PathBase ?? string.Empty;
    }

    private static string BuildTestLocation(Guid testId, string pathBase)
    {
        var normalizedPathBase = string.IsNullOrWhiteSpace(pathBase)
            ? string.Empty
            : pathBase.TrimEnd('/');

        return $"{normalizedPathBase}/api/tests/{testId}";
    }

    private static AnswerOptionResponse Map(AnswerOptionRow row)
    {
        return new AnswerOptionResponse
        {
            Id = row.Id,
            Text = row.Text,
            IsCorrect = row.IsCorrect
        };
    }

    private static bool IsUniqueConstraintViolation(SqlException exception)
    {
        return exception.Number is 2601 or 2627;
    }

    private static DateTime EnsureUtc(DateTime value)
    {
        return value.Kind == DateTimeKind.Utc
            ? value
            : DateTime.SpecifyKind(value, DateTimeKind.Utc);
    }

    private static AnswerOptionInsertItem MapInsertAnswerOption(AnswerOptionRow row)
    {
        return new AnswerOptionInsertItem(row.Text, row.IsCorrect);
    }

    private static void SafeRollback(IDbTransaction transaction)
    {
        try
        {
            transaction.Rollback();
        }
        catch
        {
        }
    }

    private sealed class IdempotencyResultRow
    {
        public string RequestHash { get; init; } = string.Empty;

        public int ResponseStatusCode { get; init; }

        public string? ResponseBody { get; init; }
    }

    private sealed class TestRow
    {
        public Guid Id { get; init; }

        public string Name { get; init; } = string.Empty;

        public DateTime CreatedAtUtc { get; init; }

        public DateTime UpdatedAtUtc { get; init; }
    }

    private sealed class ThemeRow
    {
        public Guid Id { get; init; }

        public string Name { get; init; } = string.Empty;
    }

    private sealed class ThemeByTestRow
    {
        public Guid TestId { get; init; }

        public Guid Id { get; init; }

        public string Name { get; init; } = string.Empty;
    }

    private sealed class QuestionRow
    {
        public Guid Id { get; init; }

        public int OrderNumber { get; init; }

        public string Text { get; init; } = string.Empty;
    }

    private sealed class SourceQuestionRow
    {
        public Guid Id { get; init; }

        public string Text { get; init; } = string.Empty;
    }

    private sealed class AnswerOptionRow
    {
        public Guid Id { get; init; }

        public Guid QuestionId { get; init; }

        public string Text { get; init; } = string.Empty;

        public bool IsCorrect { get; init; }
    }

    private readonly record struct AnswerOptionInsertItem(string Text, bool IsCorrect);

    private sealed class TestListItemRow
    {
        public Guid Id { get; init; }

        public string Name { get; init; } = string.Empty;

        public DateTime CreatedAtUtc { get; init; }

        public DateTime UpdatedAtUtc { get; init; }

        public int QuestionsCount { get; init; }
    }
}
