using System.Text.Json;
using Microsoft.Data.SqlClient;

namespace Mgc.Api.Data;

public sealed class AuditLogService : IAuditLogService
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public async Task RecordAsync(
        SqlTransaction transaction,
        int? userId,
        string entityName,
        string entityKey,
        string action,
        object? oldValues,
        object? newValues,
        CancellationToken cancellationToken)
    {
        await using var command = new SqlCommand("""
            INSERT INTO dbo.AuditLog
                (EntityName, EntityKey, ActionName, ChangedByUserId, OldValuesJson, NewValuesJson)
            VALUES
                (@EntityName, @EntityKey, @ActionName, @UserId, @OldValuesJson, @NewValuesJson);
            """, transaction.Connection, transaction);
        command.Parameters.AddWithValue("@EntityName", entityName);
        command.Parameters.AddWithValue("@EntityKey", entityKey);
        command.Parameters.AddWithValue("@ActionName", action);
        command.Parameters.AddWithValue("@UserId", (object?)userId ?? DBNull.Value);
        command.Parameters.AddWithValue("@OldValuesJson", oldValues is null
            ? DBNull.Value
            : JsonSerializer.Serialize(oldValues, JsonOptions));
        command.Parameters.AddWithValue("@NewValuesJson", newValues is null
            ? DBNull.Value
            : JsonSerializer.Serialize(newValues, JsonOptions));
        await command.ExecuteNonQueryAsync(cancellationToken);
    }
}
