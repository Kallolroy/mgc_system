using System.Data;
using Microsoft.Data.SqlClient;

namespace Mgc.Api.Data;

public sealed class SqlDataAccess(ISqlConnectionFactory connections)
{
    public async Task<IReadOnlyList<Dictionary<string, object?>>> QueryAsync(
        string sql,
        CancellationToken cancellationToken,
        SqlTransaction? transaction = null,
        params SqlParameter[] parameters)
    {
        var connection = transaction?.Connection
            ?? await connections.OpenConnectionAsync(cancellationToken);
        var ownsConnection = transaction is null;

        try
        {
            await using var command = new SqlCommand(sql, connection, transaction);
            command.Parameters.AddRange(parameters);
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            var rows = new List<Dictionary<string, object?>>();
            while (await reader.ReadAsync(cancellationToken))
            {
                var row = new Dictionary<string, object?>(reader.FieldCount, StringComparer.OrdinalIgnoreCase);
                for (var index = 0; index < reader.FieldCount; index++)
                {
                    row[reader.GetName(index)] = await reader.IsDBNullAsync(index, cancellationToken)
                        ? null
                        : reader.GetValue(index);
                }

                rows.Add(row);
            }

            return rows;
        }
        finally
        {
            if (ownsConnection)
            {
                await connection.DisposeAsync();
            }
        }
    }

    public async Task<int> ExecuteAsync(
        string sql,
        CancellationToken cancellationToken,
        SqlTransaction? transaction = null,
        params SqlParameter[] parameters)
    {
        var connection = transaction?.Connection
            ?? await connections.OpenConnectionAsync(cancellationToken);
        var ownsConnection = transaction is null;

        try
        {
            await using var command = new SqlCommand(sql, connection, transaction);
            command.Parameters.AddRange(parameters);
            return await command.ExecuteNonQueryAsync(cancellationToken);
        }
        finally
        {
            if (ownsConnection)
            {
                await connection.DisposeAsync();
            }
        }
    }

    public async Task<T?> ScalarAsync<T>(
        string sql,
        CancellationToken cancellationToken,
        SqlTransaction? transaction = null,
        params SqlParameter[] parameters)
    {
        var connection = transaction?.Connection
            ?? await connections.OpenConnectionAsync(cancellationToken);
        var ownsConnection = transaction is null;

        try
        {
            await using var command = new SqlCommand(sql, connection, transaction);
            command.Parameters.AddRange(parameters);
            var value = await command.ExecuteScalarAsync(cancellationToken);
            if (value is null or DBNull)
            {
                return default;
            }

            return (T)Convert.ChangeType(value, Nullable.GetUnderlyingType(typeof(T)) ?? typeof(T));
        }
        finally
        {
            if (ownsConnection)
            {
                await connection.DisposeAsync();
            }
        }
    }

    public static SqlParameter P(string name, object? value) =>
        new(name, value ?? DBNull.Value);

    public static SqlParameter Text(string name, string? value, int size) =>
        new(name, SqlDbType.NVarChar, size) { Value = (object?)value ?? DBNull.Value };

    public static SqlParameter Decimal(string name, decimal value, byte precision = 19, byte scale = 4) =>
        new(name, SqlDbType.Decimal)
        {
            Precision = precision,
            Scale = scale,
            Value = value
        };
}
