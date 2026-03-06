IF OBJECT_ID('dbo.Themes', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.Themes
    (
        Id   UNIQUEIDENTIFIER NOT NULL CONSTRAINT PK_Themes PRIMARY KEY,
        Name NVARCHAR(150)    NOT NULL,
        CONSTRAINT UQ_Themes_Name UNIQUE (Name)
    );
END
GO

IF OBJECT_ID('dbo.Tests', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.Tests
    (
        Id           UNIQUEIDENTIFIER NOT NULL CONSTRAINT PK_Tests PRIMARY KEY,
        Name         NVARCHAR(200)    NOT NULL,
        CreatedAtUtc DATETIME2        NOT NULL,
        UpdatedAtUtc DATETIME2        NOT NULL,
        CONSTRAINT UQ_Tests_Name UNIQUE (Name)
    );
END
GO

IF OBJECT_ID('dbo.TestThemes', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.TestThemes
    (
        TestId  UNIQUEIDENTIFIER NOT NULL,
        ThemeId UNIQUEIDENTIFIER NOT NULL,
        CONSTRAINT PK_TestThemes PRIMARY KEY (TestId, ThemeId),
        CONSTRAINT FK_TestThemes_Tests FOREIGN KEY (TestId) REFERENCES dbo.Tests (Id) ON DELETE CASCADE,
        CONSTRAINT FK_TestThemes_Themes FOREIGN KEY (ThemeId) REFERENCES dbo.Themes (Id)
    );
END
GO

IF OBJECT_ID('dbo.Questions', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.Questions
    (
        Id          UNIQUEIDENTIFIER NOT NULL CONSTRAINT PK_Questions PRIMARY KEY,
        TestId      UNIQUEIDENTIFIER NOT NULL,
        OrderNumber INT              NOT NULL,
        [Text]      NVARCHAR(2000)   NOT NULL,
        CONSTRAINT FK_Questions_Tests FOREIGN KEY (TestId) REFERENCES dbo.Tests (Id) ON DELETE CASCADE,
        CONSTRAINT UQ_Questions_Test_Order UNIQUE (TestId, OrderNumber)
    );
END
GO

IF OBJECT_ID('dbo.AnswerOptions', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.AnswerOptions
    (
        Id         UNIQUEIDENTIFIER NOT NULL CONSTRAINT PK_AnswerOptions PRIMARY KEY,
        QuestionId UNIQUEIDENTIFIER NOT NULL,
        [Text]     NVARCHAR(2000)   NOT NULL,
        IsCorrect  BIT              NOT NULL,
        CONSTRAINT FK_AnswerOptions_Questions FOREIGN KEY (QuestionId) REFERENCES dbo.Questions (Id) ON DELETE CASCADE
    );
END
GO

IF NOT EXISTS (
    SELECT 1
    FROM sys.indexes
    WHERE object_id = OBJECT_ID('dbo.TestThemes')
      AND name = 'IX_TestThemes_ThemeId'
)
BEGIN
    CREATE INDEX IX_TestThemes_ThemeId ON dbo.TestThemes (ThemeId);
END
GO

IF NOT EXISTS (
    SELECT 1
    FROM sys.indexes
    WHERE object_id = OBJECT_ID('dbo.Questions')
      AND name = 'IX_Questions_TestId'
)
BEGIN
    CREATE INDEX IX_Questions_TestId ON dbo.Questions (TestId);
END
GO

IF NOT EXISTS (
    SELECT 1
    FROM sys.indexes
    WHERE object_id = OBJECT_ID('dbo.AnswerOptions')
      AND name = 'IX_AnswerOptions_QuestionId'
)
BEGIN
    CREATE INDEX IX_AnswerOptions_QuestionId ON dbo.AnswerOptions (QuestionId);
END
GO
