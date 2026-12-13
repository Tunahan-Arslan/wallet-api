using Microsoft.AspNetCore.Identity;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using WalletApi.Data;
using WalletApi.Domain;

namespace WalletApi.Features.Auth;

public sealed class AuthService(
    AppDbContext db, IPasswordHasher<User> hasher, TokenService tokens, TimeProvider time)
{
    // Verified against when there is no usable account, so that every failed login costs the same time.
    private static readonly string DummyHash =
        new PasswordHasher<User>().HashPassword(null!, Guid.NewGuid().ToString());

    /// <summary>Creates the user and the wallet. Returns null when the e-mail is already registered.</summary>
    public async Task<RegisterResponse?> RegisterAsync(RegisterRequest request, CancellationToken cancellationToken)
    {
        var user = new User(User.NormalizeEmail(request.Email), time.GetUtcNow().UtcDateTime);
        user.PasswordHash = hasher.HashPassword(user, request.Password);
        var wallet = new Wallet(user);

        // One SaveChanges is one transaction: there is never a user without a wallet.
        db.Wallets.Add(wallet);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (IsDuplicateKey(exception))
        {
            // The unique index decides, so two parallel registrations cannot both succeed.
            return null;
        }

        return new RegisterResponse(wallet.PublicId);
    }

    /// <summary>Returns null for every kind of failure, so callers cannot tell them apart.</summary>
    public async Task<LoginResponse?> LoginAsync(LoginRequest request, CancellationToken cancellationToken)
    {
        // The user row stays locked until commit. Parallel guesses are therefore checked one after
        // another, and none of them can slip past the failed-attempt counter.
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

        var user = await db.LockUserByEmailAsync(User.NormalizeEmail(request.Email), cancellationToken);
        var now = time.GetUtcNow().UtcDateTime;

        if (user is null || user.IsLockedOut(now))
        {
            hasher.VerifyHashedPassword(null!, DummyHash, request.Password);
            return null;
        }

        var verification = hasher.VerifyHashedPassword(user, user.PasswordHash, request.Password);
        if (verification == PasswordVerificationResult.Failed)
        {
            user.RegisterFailedLogin(now);
        }
        else
        {
            user.ResetFailedLogins();
            if (verification == PasswordVerificationResult.SuccessRehashNeeded)
            {
                user.PasswordHash = hasher.HashPassword(user, request.Password);
            }
        }

        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return verification == PasswordVerificationResult.Failed ? null : tokens.CreateToken(user);
    }

    private static bool IsDuplicateKey(DbUpdateException exception) =>
        exception.InnerException is SqlException { Number: 2601 or 2627 };
}
