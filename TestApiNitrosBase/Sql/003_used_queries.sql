/* проверка тем */
SELECT COUNT(1)
FROM dbo.Themes
WHERE Id IN @ThemeIds;

/* создание теста */
INSERT INTO dbo.Tests (Id, Name, CreatedAtUtc, UpdatedAtUtc)
VALUES (@Id, @Name, @CreatedAtUtc, @UpdatedAtUtc);

/* привязка тем к тесту */
INSERT INTO dbo.TestThemes (TestId, ThemeId)
VALUES (@TestId, @ThemeId);

/* добавление вопроса */
INSERT INTO dbo.Questions (Id, TestId, OrderNumber, [Text])
VALUES (@Id, @TestId, @OrderNumber, @Text);

/* добавление варианта ответа */
INSERT INTO dbo.AnswerOptions (Id, QuestionId, [Text], IsCorrect)
VALUES (@Id, @QuestionId, @Text, @IsCorrect);

/* проверка существования теста */
SELECT CASE WHEN EXISTS (
    SELECT 1
    FROM dbo.Tests
    WHERE Id = @TestId
) THEN 1 ELSE 0 END;

/* обновление теста */
UPDATE dbo.Tests
SET Name = @Name,
    UpdatedAtUtc = @UpdatedAtUtc
WHERE Id = @TestId;

/* удаление связей с темами */
DELETE FROM dbo.TestThemes
WHERE TestId = @TestId;

/* удаление вопросов */
DELETE FROM dbo.Questions
WHERE TestId = @TestId;

/* удаление теста */
DELETE FROM dbo.Tests
WHERE Id = @TestId;

/* получение теста по Id */
SELECT Id, Name, CreatedAtUtc, UpdatedAtUtc
FROM dbo.Tests
WHERE Id = @TestId;

SELECT th.Id, th.Name
FROM dbo.TestThemes tt
INNER JOIN dbo.Themes th ON th.Id = tt.ThemeId
WHERE tt.TestId = @TestId
ORDER BY th.Name;

SELECT Id, OrderNumber, [Text]
FROM dbo.Questions
WHERE TestId = @TestId
ORDER BY OrderNumber;

SELECT ao.Id, ao.QuestionId, ao.[Text], ao.IsCorrect
FROM dbo.AnswerOptions ao
INNER JOIN dbo.Questions q ON q.Id = ao.QuestionId
WHERE q.TestId = @TestId
ORDER BY q.OrderNumber, ao.Id;

/* копирование тем между тестами */
INSERT INTO dbo.TestThemes (TestId, ThemeId)
SELECT @DestinationTestId, ThemeId
FROM dbo.TestThemes
WHERE TestId = @SourceTestId;

/* копирование случайных вопросов */
SELECT COUNT(1)
FROM dbo.Questions
WHERE TestId = @TestId;

SELECT TOP (@QuestionsCount) Id, [Text]
FROM dbo.Questions
WHERE TestId = @TestId
ORDER BY NEWID();

SELECT Id, QuestionId, [Text], IsCorrect
FROM dbo.AnswerOptions
WHERE QuestionId IN @QuestionIds
ORDER BY Id;

SELECT ISNULL(MAX(OrderNumber), 0)
FROM dbo.Questions WITH (UPDLOCK, HOLDLOCK)
WHERE TestId = @TestId;

UPDATE dbo.Tests
SET UpdatedAtUtc = @UpdatedAtUtc
WHERE Id = @TestId;

/* получение списка тестов с пагинацией */
SELECT COUNT(1)
FROM dbo.Tests t
{WHERE};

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

SELECT tt.TestId, th.Id, th.Name
FROM dbo.TestThemes tt
INNER JOIN dbo.Themes th ON th.Id = tt.ThemeId
WHERE tt.TestId IN @TestIds
ORDER BY th.Name;

/* idempotency */
INSERT INTO dbo.IdempotencyRequests
(
    Id,
    [Key],
    Endpoint,
    RequestHash,
    ResponseStatusCode,
    ResponseBody,
    ResponseLocation,
    ResponseContentType,
    CreatedAtUtc,
    ExpiresAtUtc
)
VALUES
(
    @Id,
    @Key,
    @Endpoint,
    @RequestHash,
    @ResponseStatusCode,
    NULL,
    NULL,
    NULL,
    @CreatedAtUtc,
    @ExpiresAtUtc
);

INSERT INTO dbo.IdempotencyRequests
(
    Id,
    [Key],
    Endpoint,
    RequestHash,
    ResponseStatusCode,
    ResponseBody,
    ResponseLocation,
    ResponseContentType,
    CreatedAtUtc,
    ExpiresAtUtc
)
VALUES
(
    @Id,
    @Key,
    @Endpoint,
    @RequestHash,
    @ResponseStatusCode,
    @ResponseBody,
    @ResponseLocation,
    @ResponseContentType,
    @CreatedAtUtc,
    @ExpiresAtUtc
);

SELECT [Key], Endpoint, RequestHash, ResponseStatusCode, ResponseBody, ResponseLocation, ResponseContentType, ExpiresAtUtc
FROM dbo.IdempotencyRequests
WHERE [Key] = @Key
  AND Endpoint = @Endpoint
  AND ExpiresAtUtc > @NowUtc;

SELECT [Key], Endpoint, RequestHash, ResponseStatusCode, ResponseBody, ResponseLocation, ResponseContentType, ExpiresAtUtc
FROM dbo.IdempotencyRequests
WHERE [Key] = @Key
  AND Endpoint = @Endpoint;

UPDATE dbo.IdempotencyRequests
SET ResponseStatusCode = @ResponseStatusCode,
    ResponseBody = @ResponseBody,
    ResponseLocation = @ResponseLocation,
    ResponseContentType = @ResponseContentType,
    ExpiresAtUtc = @ExpiresAtUtc
WHERE [Key] = @Key
  AND Endpoint = @Endpoint
  AND RequestHash = @RequestHash;

UPDATE dbo.IdempotencyRequests
SET ResponseLocation = COALESCE(@ResponseLocation, ResponseLocation),
    ResponseContentType = COALESCE(@ResponseContentType, ResponseContentType)
WHERE [Key] = @Key
  AND Endpoint = @Endpoint
  AND RequestHash = @RequestHash
  AND ResponseStatusCode <> @PendingStatusCode;

UPDATE dbo.IdempotencyRequests
SET ExpiresAtUtc = @ExpiresAtUtc
WHERE [Key] = @Key
  AND Endpoint = @Endpoint
  AND RequestHash = @RequestHash
  AND ResponseStatusCode = @PendingStatusCode;

DELETE FROM dbo.IdempotencyRequests
WHERE [Key] = @Key
  AND Endpoint = @Endpoint
  AND ExpiresAtUtc <= @NowUtc;

DELETE FROM dbo.IdempotencyRequests
WHERE [Key] = @Key
  AND Endpoint = @Endpoint
  AND RequestHash = @RequestHash
  AND ResponseStatusCode = @PendingStatusCode;

DELETE FROM dbo.IdempotencyRequests
WHERE ExpiresAtUtc <= @NowUtc;
