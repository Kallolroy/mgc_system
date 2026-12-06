using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Mgc.Api;
using Mgc.Api.Auth;
using Mgc.Api.Data;
using Mgc.Api.Middleware;
using Mgc.Api.Notifications;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Identity;
using Microsoft.IdentityModel.Tokens;

var builder = WebApplication.CreateBuilder(args);

if (string.IsNullOrWhiteSpace(builder.Configuration["Jwt:SigningKey"]))
{
    if (!builder.Environment.IsDevelopment())
        throw new InvalidOperationException("Set Jwt:SigningKey before starting outside Development.");

    builder.Configuration["Jwt:SigningKey"] = Convert.ToBase64String(RandomNumberGenerator.GetBytes(64));
}

var signingKeyBytes = Encoding.UTF8.GetBytes(builder.Configuration["Jwt:SigningKey"]!);
if (signingKeyBytes.Length < 32)
    throw new InvalidOperationException("Jwt:SigningKey must be at least 32 bytes.");

var issuer = builder.Configuration["Jwt:Issuer"] ?? "MGC.Management";
var audience = builder.Configuration["Jwt:Audience"] ?? "MGC.Management.Client";

builder.Services.AddOpenApi();
builder.Services.AddValidation();
builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<ApiExceptionHandler>();
builder.Services.AddSingleton<ISqlConnectionFactory, SqlConnectionFactory>();
builder.Services.AddSingleton<SqlDataAccess>();
builder.Services.AddSingleton<IAuditLogService, AuditLogService>();
builder.Services.AddScoped<IAuthService, AuthService>();
builder.Services.AddScoped<IPasswordHasher<string>, PasswordHasher<string>>();
builder.Services.AddSingleton<DashboardService>();
builder.Services.AddHttpClient();
builder.Services.AddScoped<INotificationSender, HttpNotificationSender>();
builder.Services.AddCors(options =>
{
    options.AddDefaultPolicy(policy =>
        policy.WithOrigins("http://localhost:5173", "http://127.0.0.1:5173")
            .AllowAnyHeader()
            .AllowAnyMethod());
});
builder.Services
    .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = issuer,
            ValidateAudience = true,
            ValidAudience = audience,
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = new SymmetricSecurityKey(signingKeyBytes),
            ValidateLifetime = true,
            ClockSkew = TimeSpan.FromSeconds(30),
            NameClaimType = ClaimTypes.Name,
            RoleClaimType = ClaimTypes.Role
        };
        options.Events = new JwtBearerEvents
        {
            OnTokenValidated = async context =>
            {
                var identity = context.Principal?.Identity as ClaimsIdentity;
                var userIdValue = identity?.FindFirst(ClaimTypes.NameIdentifier)?.Value;
                if (identity is null || !int.TryParse(userIdValue, out var userId))
                {
                    context.Fail("The account token is invalid.");
                    return;
                }

                var connections = context.HttpContext.RequestServices.GetRequiredService<ISqlConnectionFactory>();
                await using var connection = await connections.OpenConnectionAsync(context.HttpContext.RequestAborted);
                await using var command = new Microsoft.Data.SqlClient.SqlCommand("""
                    SELECT r.RoleName, a.FlatId
                    FROM dbo.UserAccounts AS u
                    LEFT JOIN dbo.UserRoles AS ur ON ur.UserId=u.UserId
                    LEFT JOIN dbo.Roles AS r ON r.RoleId=ur.RoleId
                    LEFT JOIN dbo.UserFlatAccess AS a ON a.UserId=u.UserId
                    WHERE u.UserId=@UserId AND u.IsEnabled=1;
                    """, connection);
                command.Parameters.AddWithValue("@UserId", userId);
                await using var reader = await command.ExecuteReaderAsync(context.HttpContext.RequestAborted);
                var roles = new HashSet<string>(StringComparer.Ordinal);
                var flatIds = new HashSet<string>(StringComparer.Ordinal);
                while (await reader.ReadAsync(context.HttpContext.RequestAborted))
                {
                    if (!reader.IsDBNull(0)) roles.Add(reader.GetString(0));
                    if (!reader.IsDBNull(1))
                        flatIds.Add(reader.GetInt32(1).ToString(System.Globalization.CultureInfo.InvariantCulture));
                }

                if (roles.Count == 0)
                {
                    context.Fail("The account is disabled or has no assigned role.");
                    return;
                }

                foreach (var claim in identity.FindAll(ClaimTypes.Role).ToArray())
                    identity.RemoveClaim(claim);
                foreach (var claim in identity.FindAll("flat_id").ToArray())
                    identity.RemoveClaim(claim);
                foreach (var role in roles)
                    identity.AddClaim(new Claim(ClaimTypes.Role, role));
                foreach (var flatId in flatIds)
                    identity.AddClaim(new Claim("flat_id", flatId));
            }
        };
    });
builder.Services.AddAuthorization(options =>
{
    options.AddPolicy("Administrator", policy => policy.RequireRole("AssociationAdministrator"));
    options.AddPolicy("Staff", policy => policy.RequireRole(
        "AssociationAdministrator", "AccountsStaff", "AssociationManagement"));
    options.AddPolicy("AdministratorOrAccounts", policy => policy.RequireRole(
        "AssociationAdministrator", "AccountsStaff"));
    options.AddPolicy("FlatOwner", policy => policy.RequireRole("FlatOwner"));
});

var app = builder.Build();

if (app.Environment.IsDevelopment())
    app.MapOpenApi();

app.UseExceptionHandler();
app.UseStatusCodePages();
app.UseCors();
app.UseAuthentication();
app.UseAuthorization();

app.MapGet("/api/health", () => TypedResults.Ok(new { status = "ok" }))
    .AllowAnonymous()
    .WithName("GetHealth")
    .WithSummary("Check that the API is running.");

app.MapGet("/api/dashboard", async (
    int? periodId,
    DashboardService dashboardService,
    CancellationToken cancellationToken) =>
    await dashboardService.GetDashboardAsync(periodId, cancellationToken))
    .RequireAuthorization("Staff")
    .WithName("GetDashboard")
    .WithSummary("Get the association overview for a billing period.");

app.MapAuthEndpoints();
app.MapCoreEndpoints();
app.MapFinancialEndpoints();
app.MapGasEndpoints();
app.MapOperationsEndpoints();
app.MapUserEndpoints();
app.MapNotificationEndpoints();
app.MapReportingEndpoints();

app.Run();
