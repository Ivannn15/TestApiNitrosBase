namespace TestApiNitrosBase.Infrastructure.Sql;

public static class TestSqlQueries
{
    public const string CountExistingThemesByIds = """
                                                   SELECT COUNT(1)
                                                   FROM dbo.Themes
                                                   WHERE Id IN @ThemeIds;
                                                   """;

    public const string InsertTest = """
                                     INSERT INTO dbo.Tests (Id, Name, CreatedAtUtc, UpdatedAtUtc)
                                     VALUES (@Id, @Name, @CreatedAtUtc, @UpdatedAtUtc);
                                     """;

    public const string InsertTestTheme = """
                                          INSERT INTO dbo.TestThemes (TestId, ThemeId)
                                          VALUES (@TestId, @ThemeId);
                                          """;

    public const string InsertQuestion = """
                                         INSERT INTO dbo.Questions (Id, TestId, OrderNumber, [Text])
                                         VALUES (@Id, @TestId, @OrderNumber, @Text);
                                         """;

    public const string InsertAnswerOption = """
                                             INSERT INTO dbo.AnswerOptions (Id, QuestionId, [Text], IsCorrect)
                                             VALUES (@Id, @QuestionId, @Text, @IsCorrect);
                                             """;

    public const string SelectTestExistsById = """
                                               SELECT CASE WHEN EXISTS (
                                                   SELECT 1
                                                   FROM dbo.Tests
                                                   WHERE Id = @TestId
                                               ) THEN 1 ELSE 0 END;
                                               """;

    public const string UpdateTest = """
                                     UPDATE dbo.Tests
                                     SET Name = @Name,
                                         UpdatedAtUtc = @UpdatedAtUtc
                                     WHERE Id = @TestId;
                                     """;

    public const string DeleteTestThemesByTestId = """
                                                   DELETE FROM dbo.TestThemes
                                                   WHERE TestId = @TestId;
                                                   """;

    public const string DeleteQuestionsByTestId = """
                                                  DELETE FROM dbo.Questions
                                                  WHERE TestId = @TestId;
                                                  """;

    public const string DeleteTestById = """
                                         DELETE FROM dbo.Tests
                                         WHERE Id = @TestId;
                                         """;

    public const string SelectTestHeaderById = """
                                                SELECT Id, Name, CreatedAtUtc, UpdatedAtUtc
                                                FROM dbo.Tests
                                                WHERE Id = @TestId;
                                                """;

    public const string SelectThemesByTestId = """
                                               SELECT th.Id, th.Name
                                               FROM dbo.TestThemes tt
                                               INNER JOIN dbo.Themes th ON th.Id = tt.ThemeId
                                               WHERE tt.TestId = @TestId
                                               ORDER BY th.Name;
                                               """;

    public const string SelectQuestionsByTestId = """
                                                  SELECT Id, OrderNumber, [Text]
                                                  FROM dbo.Questions
                                                  WHERE TestId = @TestId
                                                  ORDER BY OrderNumber;
                                                  """;

    public const string SelectAnswerOptionsByTestId = """
                                                      SELECT ao.Id, ao.QuestionId, ao.[Text], ao.IsCorrect
                                                      FROM dbo.AnswerOptions ao
                                                      INNER JOIN dbo.Questions q ON q.Id = ao.QuestionId
                                                      WHERE q.TestId = @TestId
                                                      ORDER BY q.OrderNumber, ao.Id;
                                                      """;

    public const string SelectAnswerOptionsByQuestionIds = """
                                                           SELECT Id, QuestionId, [Text], IsCorrect
                                                           FROM dbo.AnswerOptions
                                                           WHERE QuestionId IN @QuestionIds
                                                           ORDER BY Id;
                                                           """;

    public const string SelectQuestionCountByTestId = """
                                                      SELECT COUNT(1)
                                                      FROM dbo.Questions
                                                      WHERE TestId = @TestId;
                                                      """;

    public const string SelectRandomQuestionsByTestId = """
                                                        SELECT TOP (@QuestionsCount) Id, [Text]
                                                        FROM dbo.Questions
                                                        WHERE TestId = @TestId
                                                        ORDER BY NEWID();
                                                        """;

    public const string SelectMaxOrderNumberByTestId = """
                                                       SELECT ISNULL(MAX(OrderNumber), 0)
                                                       FROM dbo.Questions WITH (UPDLOCK, HOLDLOCK)
                                                       WHERE TestId = @TestId;
                                                       """;

    public const string UpdateTestUpdatedAt = """
                                              UPDATE dbo.Tests
                                              SET UpdatedAtUtc = @UpdatedAtUtc
                                              WHERE Id = @TestId;
                                              """;

    public const string CopyThemesToTargetTest = """
                                                 INSERT INTO dbo.TestThemes (TestId, ThemeId)
                                                 SELECT @DestinationTestId, ThemeId
                                                 FROM dbo.TestThemes
                                                 WHERE TestId = @SourceTestId;
                                                 """;

    public const string SelectTestsPageCountTemplate = """
                                                        SELECT COUNT(1)
                                                        FROM dbo.Tests t
                                                        {WHERE}
                                                        """;

    public const string SelectTestsPageTemplate = """
                                                   SELECT
                                                       t.Id,
                                                       t.Name,
                                                       t.CreatedAtUtc,
                                                       t.UpdatedAtUtc,
                                                       COUNT(q.Id) AS QuestionsCount
                                                   FROM dbo.Tests t
                                                   LEFT JOIN dbo.Questions q ON q.TestId = t.Id
                                                   {WHERE}
                                                   GROUP BY t.Id, t.Name, t.CreatedAtUtc, t.UpdatedAtUtc
                                                   ORDER BY t.CreatedAtUtc DESC, t.Id DESC
                                                   OFFSET @Offset ROWS FETCH NEXT @PageSize ROWS ONLY;
                                                   """;

    public const string SelectThemesByTestIds = """
                                                SELECT tt.TestId, th.Id, th.Name
                                                FROM dbo.TestThemes tt
                                                INNER JOIN dbo.Themes th ON th.Id = tt.ThemeId
                                                WHERE tt.TestId IN @TestIds
                                                ORDER BY th.Name;
                                                """;
}
