using System.Data;

namespace TestApiNitrosBase.Infrastructure.Data;

public interface ISqlConnectionFactory
{
    IDbConnection CreateConnection();
}
