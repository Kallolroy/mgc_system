namespace Mgc.Api.Auth;

public interface IAuthService
{
    Task<LoginResponse> LoginAsync(LoginRequest request, CancellationToken cancellationToken);
    Task<LoginResponse> BootstrapAsync(
        BootstrapRequest request,
        string? providedKey,
        CancellationToken cancellationToken);
    Task<CurrentUserResponse?> GetCurrentUserAsync(int userId, CancellationToken cancellationToken);
}
