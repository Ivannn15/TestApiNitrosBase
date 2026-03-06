using Microsoft.Data.SqlClient;

namespace TestApiNitrosBase.Infrastructure.Data;

public sealed class SqlConnectionFactory : ISqlConnectionFactory
{
    private const string ConnectionStringName = "DefaultConnection";
    private readonly string _connectionString;

    public SqlConnectionFactory(IConfiguration configuration)
    {
        _connectionString = configuration.GetConnectionString(ConnectionStringName)
                            ?? throw new InvalidOperationException(
                                $"Connection string '{ConnectionStringName}' is not configured");
    }

    public System.Data.IDbConnection CreateConnection()
    {
        return new SqlConnection(_connectionString);
    }
}
