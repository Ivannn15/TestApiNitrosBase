using System.Data;
using System.Data.Common;

namespace TestApiNitrosBase.Infrastructure.Data;

public static class DbConnectionExtensions
{
    public static async Task OpenAsync(this IDbConnection connection, CancellationToken cancellationToken)
    {
        if (connection is DbConnection dbConnection)
        {
            await dbConnection.OpenAsync(cancellationToken);
            return;
        }

        connection.Open();
    }
}
