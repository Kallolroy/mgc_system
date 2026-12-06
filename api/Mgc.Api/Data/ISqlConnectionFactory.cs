using Microsoft.Data.SqlClient;

namespace Mgc.Api.Data;

public interface ISqlConnectionFactory
{
    Task<SqlConnection> OpenConnectionAsync(CancellationToken cancellationToken);
}
