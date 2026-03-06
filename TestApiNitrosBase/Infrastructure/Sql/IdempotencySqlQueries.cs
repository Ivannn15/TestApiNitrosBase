namespace TestApiNitrosBase.Infrastructure.Sql;

public static class IdempotencySqlQueries
{
    public const string InsertPending = """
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
                                        """;

    public const string InsertCompleted = """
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
                                          """;

    public const string SelectActiveByKeyAndEndpoint = """
                                                       SELECT [Key], Endpoint, RequestHash, ResponseStatusCode, ResponseBody,
                                                              ResponseLocation, ResponseContentType, ExpiresAtUtc
                                                       FROM dbo.IdempotencyRequests
                                                       WHERE [Key] = @Key
                                                         AND Endpoint = @Endpoint
                                                         AND ExpiresAtUtc > @NowUtc;
                                                       """;

    public const string SelectAnyByKeyAndEndpoint = """
                                                    SELECT [Key], Endpoint, RequestHash, ResponseStatusCode, ResponseBody,
                                                           ResponseLocation, ResponseContentType, ExpiresAtUtc
                                                    FROM dbo.IdempotencyRequests
                                                    WHERE [Key] = @Key
                                                      AND Endpoint = @Endpoint;
                                                    """;

    public const string Complete = """
                                   UPDATE dbo.IdempotencyRequests
                                   SET ResponseStatusCode = @ResponseStatusCode,
                                       ResponseBody = @ResponseBody,
                                       ResponseLocation = @ResponseLocation,
                                       ResponseContentType = @ResponseContentType,
                                       ExpiresAtUtc = @ExpiresAtUtc
                                    WHERE [Key] = @Key
                                      AND Endpoint = @Endpoint
                                      AND RequestHash = @RequestHash;
                                   """;

    public const string UpdateCompletedMetadata = """
                                                  UPDATE dbo.IdempotencyRequests
                                                  SET ResponseLocation = COALESCE(@ResponseLocation, ResponseLocation),
                                                      ResponseContentType = COALESCE(@ResponseContentType, ResponseContentType)
                                                  WHERE [Key] = @Key
                                                    AND Endpoint = @Endpoint
                                                    AND RequestHash = @RequestHash
                                                    AND ResponseStatusCode <> @PendingStatusCode;
                                                  """;

    public const string RenewPendingLease = """
                                            UPDATE dbo.IdempotencyRequests
                                            SET ExpiresAtUtc = @ExpiresAtUtc
                                            WHERE [Key] = @Key
                                              AND Endpoint = @Endpoint
                                              AND RequestHash = @RequestHash
                                              AND ResponseStatusCode = @PendingStatusCode;
                                            """;

    public const string DeleteExpiredByKeyAndEndpoint = """
                                                        DELETE FROM dbo.IdempotencyRequests
                                                        WHERE [Key] = @Key
                                                          AND Endpoint = @Endpoint
                                                          AND ExpiresAtUtc <= @NowUtc;
                                                        """;

    public const string DeletePendingByKeyEndpointAndHash = """
                                                            DELETE FROM dbo.IdempotencyRequests
                                                            WHERE [Key] = @Key
                                                              AND Endpoint = @Endpoint
                                                              AND RequestHash = @RequestHash
                                                              AND ResponseStatusCode = @PendingStatusCode;
                                                            """;

    public const string DeleteAllExpired = """
                                           DELETE FROM dbo.IdempotencyRequests
                                           WHERE ExpiresAtUtc <= @NowUtc;
                                           """;
}
