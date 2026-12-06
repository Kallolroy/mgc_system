using System.Security.Claims;
using System.Text;
using Mgc.Api.Auth;
using Mgc.Api.Data;
using Microsoft.AspNetCore.Identity;
using Microsoft.Data.SqlClient;

namespace Mgc.Api;

public static class UserEndpoints
{
    public static void MapUserEndpoints(this WebApplication app)
    {
        var users = app.MapGroup("/api/users")
            .RequireAuthorization("Administrator")
            .WithTags("Users");

        users.MapGet("", async (SqlDataAccess db, CancellationToken ct) =>
            await db.QueryAsync("""
                SELECT u.UserId AS id, u.UserName AS userName, c.FullName AS fullName,
                    c.Email AS email, u.IsEnabled AS isEnabled, r.RoleName AS roleName,
                    STRING_AGG(CONVERT(varchar(12), a.FlatId), ',') AS flatIds
                FROM dbo.UserAccounts AS u
                LEFT JOIN dbo.Contacts AS c ON c.ContactId=u.ContactId
                LEFT JOIN dbo.UserRoles AS ur ON ur.UserId=u.UserId
                LEFT JOIN dbo.Roles AS r ON r.RoleId=ur.RoleId
                LEFT JOIN dbo.UserFlatAccess AS a ON a.UserId=u.UserId
                GROUP BY u.UserId, u.UserName, c.FullName, c.Email, u.IsEnabled, r.RoleName
                ORDER BY u.UserName;
                """, ct))
            .WithName("ListUsers")
            .WithSummary("List accounts, roles, and assigned flat-owner access.");

        users.MapGet("/roles", async (SqlDataAccess db, CancellationToken ct) =>
            await db.QueryAsync("""
                SELECT RoleId AS id, RoleName AS name, Description AS description
                FROM dbo.Roles ORDER BY RoleName;
                """, ct))
            .WithName("ListRoles")
            .WithSummary("List available user roles.");

        users.MapPost("", async Task<IResult> (
            CreateUserRequest request,
            ClaimsPrincipal user,
            ISqlConnectionFactory connections,
            IAuditLogService audit,
            IPasswordHasher<string> passwordHasher,
            CancellationToken ct) =>
        {
            ValidateRoleScope(request.RoleName, request.FlatIds);
            await using var connection = await connections.OpenConnectionAsync(ct);
            await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync(
                System.Data.IsolationLevel.Serializable, ct);
            var roleId = await FindRoleIdAsync(connection, transaction, request.RoleName, ct);
            await ValidateFlatIdsAsync(connection, transaction, request.FlatIds, ct);

            var contactId = await InsertContactAsync(connection, transaction, request.FullName, request.Email, ct);
            var passwordHash = passwordHasher.HashPassword(request.UserName, request.Password);
            await using var create = new SqlCommand("""
                INSERT INTO dbo.UserAccounts (ContactId, UserName, PasswordHash, IsEnabled)
                OUTPUT INSERTED.UserId
                VALUES (@ContactId, @UserName, @PasswordHash, 1);
                """, connection, transaction);
            create.Parameters.AddRange([
                SqlDataAccess.P("@ContactId", contactId),
                SqlDataAccess.Text("@UserName", request.UserName.Trim(), 100),
                new SqlParameter("@PasswordHash", System.Data.SqlDbType.VarBinary, 512)
                    { Value = Encoding.UTF8.GetBytes(passwordHash) }
            ]);
            var userId = Convert.ToInt32(await create.ExecuteScalarAsync(ct));
            await CoreEndpoints.ExecuteAsync(connection, transaction,
                "INSERT INTO dbo.UserRoles (UserId, RoleId) VALUES (@UserId, @RoleId);",
                ct, SqlDataAccess.P("@UserId", userId), SqlDataAccess.P("@RoleId", roleId));
            await AssignFlatsAsync(connection, transaction, userId, request.FlatIds, ct);
            await audit.RecordAsync(transaction, CoreEndpoints.UserId(user), "UserAccounts", userId.ToString(),
                "INSERT", null, new { request.UserName, request.FullName, request.Email, request.RoleName, request.FlatIds }, ct);
            await transaction.CommitAsync(ct);
            return TypedResults.Created($"/api/users/{userId}", new
            {
                id = userId,
                userName = request.UserName,
                roleName = request.RoleName,
                request.FlatIds
            });
        })
        .WithName("CreateUser")
        .WithSummary("Create an account and assign a role and flat-owner scope.");

        users.MapPut("/{id:int}", async Task<IResult> (
            int id,
            UpdateUserRequest request,
            ClaimsPrincipal user,
            ISqlConnectionFactory connections,
            IAuditLogService audit,
            IPasswordHasher<string> passwordHasher,
            CancellationToken ct) =>
        {
            ValidateRoleScope(request.RoleName, request.FlatIds);
            if (id == CoreEndpoints.UserId(user) && !request.IsEnabled)
                throw new InvalidOperationException("You cannot disable your own account.");

            await using var connection = await connections.OpenConnectionAsync(ct);
            await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync(
                System.Data.IsolationLevel.Serializable, ct);
            var old = await FindUserAsync(connection, transaction, id, ct);
            if (old is null) return TypedResults.NotFound();
            var roleId = await FindRoleIdAsync(connection, transaction, request.RoleName, ct);
            await ValidateFlatIdsAsync(connection, transaction, request.FlatIds, ct);

            await CoreEndpoints.ExecuteAsync(connection, transaction, """
                UPDATE dbo.UserAccounts SET IsEnabled=@Enabled
                WHERE UserId=@UserId;
                DELETE FROM dbo.UserRoles WHERE UserId=@UserId;
                INSERT INTO dbo.UserRoles (UserId, RoleId) VALUES (@UserId, @RoleId);
                DELETE FROM dbo.UserFlatAccess WHERE UserId=@UserId;
                """, ct,
                SqlDataAccess.P("@UserId", id),
                SqlDataAccess.P("@Enabled", request.IsEnabled),
                SqlDataAccess.P("@RoleId", roleId));
            await AssignFlatsAsync(connection, transaction, id, request.FlatIds, ct);
            if (!string.IsNullOrWhiteSpace(request.NewPassword))
            {
                var hash = passwordHasher.HashPassword(old["userName"]!.ToString()!, request.NewPassword);
                await CoreEndpoints.ExecuteAsync(connection, transaction, """
                    UPDATE dbo.UserAccounts SET PasswordHash=@PasswordHash WHERE UserId=@UserId;
                    """, ct,
                    new SqlParameter("@PasswordHash", System.Data.SqlDbType.VarBinary, 512)
                        { Value = Encoding.UTF8.GetBytes(hash) },
                    SqlDataAccess.P("@UserId", id));
            }

            await audit.RecordAsync(transaction, CoreEndpoints.UserId(user), "UserAccounts", id.ToString(),
                "UPDATE", old, new { request.IsEnabled, request.RoleName, request.FlatIds, PasswordChanged = !string.IsNullOrWhiteSpace(request.NewPassword) }, ct);
            await transaction.CommitAsync(ct);
            return TypedResults.Ok(new { id });
        })
        .WithName("UpdateUser")
        .WithSummary("Update a user's enabled status, role, owner scope, or password.");

        users.MapDelete("/{id:int}", async Task<IResult> (
            int id,
            ClaimsPrincipal user,
            ISqlConnectionFactory connections,
            SqlDataAccess db,
            IAuditLogService audit,
            CancellationToken ct) =>
        {
            if (id == CoreEndpoints.UserId(user))
                throw new InvalidOperationException("You cannot disable your own account.");
            var old = await CoreEndpoints.FindAsync(db,
                "SELECT UserId AS id, UserName AS userName, IsEnabled AS isEnabled FROM dbo.UserAccounts WHERE UserId=@Id;",
                ct, SqlDataAccess.P("@Id", id));
            if (old is null) return TypedResults.NotFound();
            await using var connection = await connections.OpenConnectionAsync(ct);
            await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync(ct);
            await CoreEndpoints.ExecuteAsync(connection, transaction,
                "UPDATE dbo.UserAccounts SET IsEnabled=0 WHERE UserId=@Id;",
                ct, SqlDataAccess.P("@Id", id));
            await audit.RecordAsync(transaction, CoreEndpoints.UserId(user), "UserAccounts", id.ToString(),
                "UPDATE", old, new { isEnabled = false }, ct);
            await transaction.CommitAsync(ct);
            return TypedResults.NoContent();
        })
        .WithName("DisableUser")
        .WithSummary("Disable an account without deleting its audit history.");
    }

    private static void ValidateRoleScope(string roleName, IReadOnlyList<int> flatIds)
    {
        var isOwner = string.Equals(roleName, "FlatOwner", StringComparison.Ordinal);
        if (isOwner && flatIds.Count == 0)
            throw new ArgumentException("Flat-owner accounts must be assigned at least one flat.");
        if (!isOwner && flatIds.Count > 0)
            throw new ArgumentException("Flat access can only be assigned to flat-owner accounts.");
        if (flatIds.Any(id => id <= 0) || flatIds.Distinct().Count() != flatIds.Count)
            throw new ArgumentException("Flat IDs must be positive and unique.");
    }

    private static async Task<int> FindRoleIdAsync(
        SqlConnection connection,
        SqlTransaction transaction,
        string roleName,
        CancellationToken ct)
    {
        await using var command = new SqlCommand(
            "SELECT RoleId FROM dbo.Roles WHERE RoleName=@RoleName;", connection, transaction);
        command.Parameters.AddWithValue("@RoleName", roleName);
        var result = await command.ExecuteScalarAsync(ct);
        if (result is null) throw new ArgumentException("Selected role does not exist.");
        return Convert.ToInt32(result);
    }

    private static async Task ValidateFlatIdsAsync(
        SqlConnection connection,
        SqlTransaction transaction,
        IReadOnlyList<int> flatIds,
        CancellationToken ct)
    {
        if (flatIds.Count == 0) return;
        var parameters = flatIds.Select((_, index) => $"@flat{index}").ToArray();
        await using var command = new SqlCommand(
            $"SELECT COUNT(*) FROM dbo.Flats WHERE IsActive=1 AND FlatId IN ({string.Join(",", parameters)});",
            connection,
            transaction);
        for (var index = 0; index < flatIds.Count; index++)
            command.Parameters.AddWithValue(parameters[index], flatIds[index]);
        if (Convert.ToInt32(await command.ExecuteScalarAsync(ct)) != flatIds.Count)
            throw new ArgumentException("One or more selected flats do not exist or are inactive.");
    }

    private static async Task<int> InsertContactAsync(
        SqlConnection connection,
        SqlTransaction transaction,
        string fullName,
        string? email,
        CancellationToken ct)
    {
        await using var command = new SqlCommand("""
            INSERT INTO dbo.Contacts (FullName, Email)
            OUTPUT INSERTED.ContactId
            VALUES (@FullName, @Email);
            """, connection, transaction);
        command.Parameters.AddRange([
            SqlDataAccess.Text("@FullName", fullName.Trim(), 200),
            SqlDataAccess.Text("@Email", email, 254)
        ]);
        return Convert.ToInt32(await command.ExecuteScalarAsync(ct));
    }

    private static async Task AssignFlatsAsync(
        SqlConnection connection,
        SqlTransaction transaction,
        int userId,
        IReadOnlyList<int> flatIds,
        CancellationToken ct)
    {
        foreach (var flatId in flatIds)
        {
            await CoreEndpoints.ExecuteAsync(connection, transaction,
                "INSERT INTO dbo.UserFlatAccess (UserId, FlatId) VALUES (@UserId, @FlatId);",
                ct, SqlDataAccess.P("@UserId", userId), SqlDataAccess.P("@FlatId", flatId));
        }
    }

    private static async Task<Dictionary<string, object?>?> FindUserAsync(
        SqlConnection connection,
        SqlTransaction transaction,
        int id,
        CancellationToken ct)
    {
        await using var command = new SqlCommand("""
            SELECT UserId AS id, UserName AS userName, IsEnabled AS isEnabled
            FROM dbo.UserAccounts WITH (UPDLOCK, HOLDLOCK) WHERE UserId=@Id;
            """, connection, transaction);
        command.Parameters.AddWithValue("@Id", id);
        await using var reader = await command.ExecuteReaderAsync(ct);
        if (!await reader.ReadAsync(ct)) return null;
        var result = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
        for (var index = 0; index < reader.FieldCount; index++)
            result[reader.GetName(index)] = await reader.IsDBNullAsync(index, ct) ? null : reader.GetValue(index);
        return result;
    }
}
