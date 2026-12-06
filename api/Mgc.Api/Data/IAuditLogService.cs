using Microsoft.Data.SqlClient;

namespace Mgc.Api.Data;

public interface IAuditLogService
{
    Task RecordAsync(
        SqlTransaction transaction,
        int? userId,
        string entityName,
        string entityKey,
        string action,
        object? oldValues,
        object? newValues,
        CancellationToken cancellationToken);
}
