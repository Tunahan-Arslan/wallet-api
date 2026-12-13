namespace WalletApi.Domain;

/// <summary>
/// A registered person, with the rule that locks the account after repeated failed logins.
/// </summary>
public sealed class User
{
    public const int MaxFailedLogins = 5;
    public static readonly TimeSpan LockoutDuration = TimeSpan.FromMinutes(15);

    private User()
    {
    }

    public User(string email, DateTime createdAtUtc)
    {
        Email = email;
        CreatedAtUtc = createdAtUtc;
    }

    public long Id { get; private set; }

    /// <summary>Always stored normalized, see <see cref="NormalizeEmail"/>.</summary>
    public string Email { get; private set; } = "";

    public string PasswordHash { get; set; } = "";

    public DateTime CreatedAtUtc { get; private set; }

    public int FailedLoginCount { get; private set; }

    public DateTime? LockoutEndsAtUtc { get; private set; }

    public static string NormalizeEmail(string email) => email.Trim().ToLowerInvariant();

    public bool IsLockedOut(DateTime nowUtc) => LockoutEndsAtUtc > nowUtc;

    /// <summary>Attempts made while the account is locked do not extend the lockout.</summary>
    public void RegisterFailedLogin(DateTime nowUtc)
    {
        if (IsLockedOut(nowUtc))
        {
            return;
        }

        // An expired lockout starts a new series of attempts.
        if (LockoutEndsAtUtc is not null)
        {
            ResetFailedLogins();
        }

        FailedLoginCount++;
        if (FailedLoginCount >= MaxFailedLogins)
        {
            LockoutEndsAtUtc = nowUtc + LockoutDuration;
        }
    }

    public void ResetFailedLogins()
    {
        FailedLoginCount = 0;
        LockoutEndsAtUtc = null;
    }
}
