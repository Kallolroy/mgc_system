using System.Security.Claims;
using Microsoft.AspNetCore.Http.HttpResults;

namespace Mgc.Api.Auth;

public static class AuthEndpoints
{
    public static void MapAuthEndpoints(this WebApplication app)
    {
        var group = app.MapGroup("/api/auth").WithTags("Authentication");

        group.MapPost("/login", async Task<Ok<LoginResponse>> (
            LoginRequest request,
            IAuthService auth,
            CancellationToken cancellationToken) =>
        {
            var response = await auth.LoginAsync(request, cancellationToken);
            return TypedResults.Ok(response);
        })
        .AllowAnonymous()
        .WithName("Login")
        .WithSummary("Authenticate an account and issue a bearer token.");

        group.MapPost("/bootstrap", async Task<Ok<LoginResponse>> (
            BootstrapRequest request,
            HttpRequest httpRequest,
            IAuthService auth,
            CancellationToken cancellationToken) =>
        {
            var response = await auth.BootstrapAsync(
                request,
                httpRequest.Headers["X-MGC-Setup-Key"].FirstOrDefault(),
                cancellationToken);
            return TypedResults.Ok(response);
        })
        .AllowAnonymous()
        .WithName("BootstrapAdministrator")
        .WithSummary("Create the initial administrator when no account exists.");

        group.MapGet("/me", async Task<Results<Ok<CurrentUserResponse>, NotFound>> (
            ClaimsPrincipal user,
            IAuthService auth,
            CancellationToken cancellationToken) =>
        {
            var id = int.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!,
                System.Globalization.CultureInfo.InvariantCulture);
            var response = await auth.GetCurrentUserAsync(id, cancellationToken);
            return response is null
                ? TypedResults.NotFound()
                : TypedResults.Ok(response);
        })
        .RequireAuthorization()
        .WithName("GetCurrentUser")
        .WithSummary("Get the current account and its authorized flat scope.");
    }
}
