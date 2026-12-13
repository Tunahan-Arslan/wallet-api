using System.ComponentModel.DataAnnotations;
using WalletApi.Data.Configurations;

namespace WalletApi.Features.Auth;

public sealed record RegisterRequest(
    [Required, EmailAddress, StringLength(UserConfiguration.EmailMaxLength)] string Email,
    [Required, StringLength(128, MinimumLength = 8)] string Password);

public sealed record RegisterResponse(Guid WalletId);

// No format rules beyond the size limits: a wrong value is simply a failed login.
public sealed record LoginRequest(
    [Required, StringLength(UserConfiguration.EmailMaxLength)] string Email,
    [Required, StringLength(128)] string Password);

public sealed record LoginResponse(string AccessToken, DateTime ExpiresAtUtc);
