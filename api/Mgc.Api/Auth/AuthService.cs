using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Mgc.Api.Data;
using Microsoft.AspNetCore.Identity;
using Microsoft.Data.SqlClient;
using Microsoft.IdentityModel.Tokens;

namespace Mgc.Api.Auth;

public sealed class AuthService(
    ISqlConnectionFactory connections,
    IConfiguration configuration,
    IPasswordHasher<string> passwordHasher) : IAuthService
{
    private static readonly TimeSpan TokenLifetime = TimeSpan.FromHours(8);

    public async Task<LoginResponse> LoginAsync(LoginRequest request, CancellationToken cancellationToken)
    {
        await using var connection = await connections.OpenConnectionAsync(cancellationToken);
        await using var command = new SqlCommand("""
            SELECT UserId, UserName, PasswordHash
            FROM dbo.UserAccounts
            WHERE UserName = @UserName AND IsEnabled = 1;
            """, connection);
        command.Parameters.AddWithValue("@UserName", request.UserName.Trim());

        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        if (!await reader.ReadAsync(cancellationToken) || reader.IsDBNull(2))
        {
            throw new UnauthorizedAccessException("Invalid username or password.");
        }

        var userId = reader.GetInt32(0);
        var userName = reader.GetString(1);
        var passwordHash = Encoding.UTF8.GetString((byte[])reader[2]);
        if (passwordHasher.VerifyHashedPassword(userName, passwordHash, request.Password)
            == PasswordVerificationResult.Failed)
        {
            throw new UnauthorizedAccessException("Invalid username or password.");
        }

        await reader.DisposeAsync();
        return await CreateTokenAsync(connection, userId, userName, cancellationToken);
    }

    public async Task<LoginResponse> BootstrapAsync(
        BootstrapRequest request,
        string? providedKey,
        CancellationToken cancellationToken)
    {
        var expectedKey = configuration["Bootstrap:Key"];
        if (string.IsNullOrWhiteSpace(expectedKey) || string.IsNullOrWhiteSpace(providedKey)
            || !CryptographicOperations.FixedTimeEquals(
                Encoding.UTF8.GetBytes(expectedKey),
                Encoding.UTF8.GetBytes(providedKey)))
        {
            throw new UnauthorizedAccessException("Initial setup is not enabled or the setup key is invalid.");
        }

        await using var connection = await connections.OpenConnectionAsync(cancellationToken);
        await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync(cancellationToken);

        await using (var count = new SqlCommand("SELECT COUNT_BIG(*) FROM dbo.UserAccounts;", connection, transaction))
        {
            var userCount = (long)(await count.ExecuteScalarAsync(cancellationToken) ?? 0L);
            if (userCount != 0)
            {
                throw new InvalidOperationException("Initial setup has already been completed.");
            }
        }

        var passwordHash = passwordHasher.HashPassword(request.UserName, request.Password);
        int userId;
        await using (var create = new SqlCommand("""
            INSERT INTO dbo.Contacts (FullName, Email)
            VALUES (@FullName, @Email);
            DECLARE @ContactId int = CONVERT(int, SCOPE_IDENTITY());

            INSERT INTO dbo.UserAccounts (ContactId, UserName, PasswordHash)
            VALUES (@ContactId, @UserName, @PasswordHash);
            DECLARE @UserId int = CONVERT(int, SCOPE_IDENTITY());

            INSERT INTO dbo.UserRoles (UserId, RoleId)
            SELECT @UserId, RoleId
            FROM dbo.Roles
            WHERE RoleName = N'AssociationAdministrator';

            SELECT @UserId;
            """, connection, transaction))
        {
            create.Parameters.AddWithValue("@FullName", request.FullName.Trim());
            create.Parameters.AddWithValue("@Email", (object?)request.Email?.Trim() ?? DBNull.Value);
            create.Parameters.AddWithValue("@UserName", request.UserName.Trim());
            create.Parameters.Add("@PasswordHash", System.Data.SqlDbType.VarBinary, 512)
                .Value = Encoding.UTF8.GetBytes(passwordHash);
            userId = Convert.ToInt32(await create.ExecuteScalarAsync(cancellationToken));
        }

        await transaction.CommitAsync(cancellationToken);
        return await CreateTokenAsync(connection, userId, request.UserName.Trim(), cancellationToken);
    }

    public async Task<CurrentUserResponse?> GetCurrentUserAsync(int userId, CancellationToken cancellationToken)
    {
        await using var connection = await connections.OpenConnectionAsync(cancellationToken);
        string? userName;
        var roles = new List<string>();
        var flatIds = new List<int>();

        await using (var command = new SqlCommand("""
            SELECT ua.UserName, r.RoleName
            FROM dbo.UserAccounts AS ua
            INNER JOIN dbo.UserRoles AS ur ON ur.UserId = ua.UserId
            INNER JOIN dbo.Roles AS r ON r.RoleId = ur.RoleId
            WHERE ua.UserId = @UserId AND ua.IsEnabled = 1;
            """, connection))
        {
            command.Parameters.AddWithValue("@UserId", userId);
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            userName = null;
            while (await reader.ReadAsync(cancellationToken))
            {
                userName ??= reader.GetString(0);
                roles.Add(reader.GetString(1));
            }
        }

        if (userName is null)
        {
            return null;
        }

        await using (var command = new SqlCommand("""
            SELECT FlatId FROM dbo.UserFlatAccess WHERE UserId = @UserId ORDER BY FlatId;
            """, connection))
        {
            command.Parameters.AddWithValue("@UserId", userId);
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken))
            {
                flatIds.Add(reader.GetInt32(0));
            }
        }

        return new CurrentUserResponse(userId, userName, roles, flatIds);
    }

    private async Task<LoginResponse> CreateTokenAsync(
        SqlConnection connection,
        int userId,
        string userName,
        CancellationToken cancellationToken)
    {
        var roles = new List<string>();
        var flatIds = new List<int>();

        await using (var command = new SqlCommand("""
            SELECT r.RoleName
            FROM dbo.UserRoles AS ur
            INNER JOIN dbo.Roles AS r ON r.RoleId = ur.RoleId
            WHERE ur.UserId = @UserId;
            """, connection))
        {
            command.Parameters.AddWithValue("@UserId", userId);
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken))
            {
                roles.Add(reader.GetString(0));
            }
        }

        if (roles.Count == 0)
        {
            throw new InvalidOperationException("The account has no assigned role.");
        }

        await using (var command = new SqlCommand("""
            SELECT FlatId FROM dbo.UserFlatAccess WHERE UserId = @UserId;
            """, connection))
        {
            command.Parameters.AddWithValue("@UserId", userId);
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken))
            {
                flatIds.Add(reader.GetInt32(0));
            }
        }

        var now = DateTimeOffset.UtcNow;
        var expiresAt = now.Add(TokenLifetime);
        var claims = new List<Claim>
        {
            new(JwtRegisteredClaimNames.Sub, userId.ToString(System.Globalization.CultureInfo.InvariantCulture)),
            new(ClaimTypes.NameIdentifier, userId.ToString(System.Globalization.CultureInfo.InvariantCulture)),
            new(ClaimTypes.Name, userName)
        };
        claims.AddRange(roles.Select(role => new Claim(ClaimTypes.Role, role)));
        claims.AddRange(flatIds.Select(flatId => new Claim("flat_id", flatId.ToString(System.Globalization.CultureInfo.InvariantCulture))));

        var key = GetSigningKey();
        var token = new JwtSecurityToken(
            issuer: configuration["Jwt:Issuer"] ?? "MGC.Management",
            audience: configuration["Jwt:Audience"] ?? "MGC.Management.Client",
            claims: claims,
            notBefore: now.UtcDateTime,
            expires: expiresAt.UtcDateTime,
            signingCredentials: new SigningCredentials(key, SecurityAlgorithms.HmacSha256));

        return new LoginResponse(
            new JwtSecurityTokenHandler().WriteToken(token),
            userId,
            userName,
            roles,
            flatIds,
            expiresAt);
    }

    public SymmetricSecurityKey GetSigningKey()
    {
        var configuredKey = configuration["Jwt:SigningKey"];
        if (string.IsNullOrWhiteSpace(configuredKey))
        {
            throw new InvalidOperationException("Jwt:SigningKey is not initialized.");
        }

        var keyBytes = Encoding.UTF8.GetBytes(configuredKey);
        if (keyBytes.Length < 32)
        {
            throw new InvalidOperationException("Jwt:SigningKey must be at least 32 bytes.");
        }

        return new SymmetricSecurityKey(keyBytes);
    }
}
