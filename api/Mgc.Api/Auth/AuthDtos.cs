using System.ComponentModel.DataAnnotations;

namespace Mgc.Api.Auth;

/// <summary>Credentials submitted to sign in.</summary>
public sealed record LoginRequest
{
    [Required, MaxLength(100)]
    public required string UserName { get; init; }

    [Required, MaxLength(256)]
    public required string Password { get; init; }
}

/// <summary>One-time initial administrator setup request.</summary>
public sealed record BootstrapRequest
{
    [Required, MaxLength(100)]
    public required string UserName { get; init; }

    [Required, MinLength(12), MaxLength(256)]
    public required string Password { get; init; }

    [Required, MaxLength(200)]
    public required string FullName { get; init; }

    [EmailAddress, MaxLength(254)]
    public string? Email { get; init; }
}

/// <summary>Authenticated user and bearer token.</summary>
public sealed record LoginResponse(
    string AccessToken,
    int UserId,
    string UserName,
    IReadOnlyList<string> Roles,
    IReadOnlyList<int> FlatIds,
    DateTimeOffset ExpiresAt);

/// <summary>Current user's public profile and access scope.</summary>
public sealed record CurrentUserResponse(
    int UserId,
    string UserName,
    IReadOnlyList<string> Roles,
    IReadOnlyList<int> FlatIds);
