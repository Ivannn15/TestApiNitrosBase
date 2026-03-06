IF OBJECT_ID('dbo.IdempotencyRequests', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.IdempotencyRequests
    (
        Id                 UNIQUEIDENTIFIER NOT NULL CONSTRAINT PK_IdempotencyRequests PRIMARY KEY,
        [Key]              NVARCHAR(100)    NOT NULL,
        Endpoint           NVARCHAR(700)    NOT NULL,
        RequestHash        NVARCHAR(64)     NOT NULL,
        ResponseStatusCode INT              NOT NULL,
        ResponseBody       NVARCHAR(MAX)    NULL,
        ResponseLocation   NVARCHAR(2048)   NULL,
        ResponseContentType NVARCHAR(200)   NULL,
        CreatedAtUtc       DATETIME2        NOT NULL,
        ExpiresAtUtc       DATETIME2        NOT NULL
    );
END
GO

IF COL_LENGTH('dbo.IdempotencyRequests', 'Id') IS NULL
BEGIN
    ALTER TABLE dbo.IdempotencyRequests
        ADD Id UNIQUEIDENTIFIER NOT NULL
            CONSTRAINT DF_IdempotencyRequests_Id DEFAULT NEWID();
END
GO

IF COL_LENGTH('dbo.IdempotencyRequests', 'Key') IS NULL
BEGIN
    ALTER TABLE dbo.IdempotencyRequests
        ADD [Key] NVARCHAR(100) NOT NULL
            CONSTRAINT DF_IdempotencyRequests_Key DEFAULT N'';
END
GO

IF COL_LENGTH('dbo.IdempotencyRequests', 'Endpoint') IS NULL
BEGIN
    ALTER TABLE dbo.IdempotencyRequests
        ADD Endpoint NVARCHAR(700) NOT NULL
            CONSTRAINT DF_IdempotencyRequests_Endpoint DEFAULT N'';
END
GO

IF COL_LENGTH('dbo.IdempotencyRequests', 'RequestHash') IS NULL
BEGIN
    ALTER TABLE dbo.IdempotencyRequests
        ADD RequestHash NVARCHAR(64) NOT NULL
            CONSTRAINT DF_IdempotencyRequests_RequestHash DEFAULT N'';
END
GO

IF COL_LENGTH('dbo.IdempotencyRequests', 'ResponseStatusCode') IS NULL
BEGIN
    ALTER TABLE dbo.IdempotencyRequests
        ADD ResponseStatusCode INT NOT NULL
            CONSTRAINT DF_IdempotencyRequests_ResponseStatusCode DEFAULT(-1);
END
GO

IF COL_LENGTH('dbo.IdempotencyRequests', 'ResponseBody') IS NULL
BEGIN
    ALTER TABLE dbo.IdempotencyRequests
        ADD ResponseBody NVARCHAR(MAX) NULL;
END
GO

IF COL_LENGTH('dbo.IdempotencyRequests', 'ResponseLocation') IS NULL
BEGIN
    ALTER TABLE dbo.IdempotencyRequests
        ADD ResponseLocation NVARCHAR(2048) NULL;
END
GO

IF COL_LENGTH('dbo.IdempotencyRequests', 'ResponseContentType') IS NULL
BEGIN
    ALTER TABLE dbo.IdempotencyRequests
        ADD ResponseContentType NVARCHAR(200) NULL;
END
GO

IF COL_LENGTH('dbo.IdempotencyRequests', 'CreatedAtUtc') IS NULL
BEGIN
    ALTER TABLE dbo.IdempotencyRequests
        ADD CreatedAtUtc DATETIME2 NOT NULL
            CONSTRAINT DF_IdempotencyRequests_CreatedAtUtc DEFAULT SYSUTCDATETIME();
END
GO

IF COL_LENGTH('dbo.IdempotencyRequests', 'ExpiresAtUtc') IS NULL
BEGIN
    ALTER TABLE dbo.IdempotencyRequests
        ADD ExpiresAtUtc DATETIME2 NOT NULL
            CONSTRAINT DF_IdempotencyRequests_ExpiresAtUtc DEFAULT DATEADD(HOUR, 24, SYSUTCDATETIME());
END
GO

IF NOT EXISTS (
    SELECT 1
    FROM sys.key_constraints
    WHERE [type] = 'PK'
      AND parent_object_id = OBJECT_ID('dbo.IdempotencyRequests')
)
BEGIN
    ALTER TABLE dbo.IdempotencyRequests
        ADD CONSTRAINT PK_IdempotencyRequests PRIMARY KEY (Id);
END
GO

IF NOT EXISTS (
    SELECT 1
    FROM sys.indexes i
    INNER JOIN sys.index_columns icKey
        ON i.object_id = icKey.object_id
       AND i.index_id = icKey.index_id
       AND icKey.key_ordinal = 1
    INNER JOIN sys.columns cKey
        ON icKey.object_id = cKey.object_id
       AND icKey.column_id = cKey.column_id
    INNER JOIN sys.index_columns icEndpoint
        ON i.object_id = icEndpoint.object_id
       AND i.index_id = icEndpoint.index_id
       AND icEndpoint.key_ordinal = 2
    INNER JOIN sys.columns cEndpoint
        ON icEndpoint.object_id = cEndpoint.object_id
       AND icEndpoint.column_id = cEndpoint.column_id
    WHERE i.object_id = OBJECT_ID('dbo.IdempotencyRequests')
      AND i.is_unique = 1
      AND i.is_hypothetical = 0
      AND cKey.name = 'Key'
      AND cEndpoint.name = 'Endpoint'
)
BEGIN
    ALTER TABLE dbo.IdempotencyRequests
        ADD CONSTRAINT UQ_IdempotencyRequests_Key_Endpoint UNIQUE ([Key], Endpoint);
END
GO

IF NOT EXISTS (
    SELECT 1
    FROM sys.indexes
    WHERE object_id = OBJECT_ID('dbo.IdempotencyRequests')
      AND name = 'IX_IdempotencyRequests_ExpiresAtUtc'
)
BEGIN
    CREATE INDEX IX_IdempotencyRequests_ExpiresAtUtc ON dbo.IdempotencyRequests (ExpiresAtUtc);
END
GO
