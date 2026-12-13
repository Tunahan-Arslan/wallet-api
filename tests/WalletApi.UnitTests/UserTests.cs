using WalletApi.Domain;

namespace WalletApi.UnitTests;

public class UserTests
{
    private static readonly DateTime Now = new(2026, 1, 1, 12, 0, 0, DateTimeKind.Utc);

    private static User NewUser() => new("someone@example.com", Now);

    private static User LockedUser()
    {
        var user = NewUser();
        for (var i = 0; i < User.MaxFailedLogins; i++)
        {
            user.RegisterFailedLogin(Now);
        }

        return user;
    }

    [Fact]
    public void Stays_open_below_the_limit()
    {
        var user = NewUser();
        for (var i = 0; i < User.MaxFailedLogins - 1; i++)
        {
            user.RegisterFailedLogin(Now);
        }

        Assert.False(user.IsLockedOut(Now));
    }

    [Fact]
    public void Locks_at_the_limit_for_the_lockout_duration()
    {
        var user = LockedUser();

        Assert.True(user.IsLockedOut(Now + User.LockoutDuration - TimeSpan.FromSeconds(1)));
        Assert.False(user.IsLockedOut(Now + User.LockoutDuration));
    }

    [Fact]
    public void Attempts_during_a_lockout_do_not_extend_it()
    {
        var user = LockedUser();

        user.RegisterFailedLogin(Now + TimeSpan.FromMinutes(10));

        Assert.False(user.IsLockedOut(Now + User.LockoutDuration));
    }

    [Fact]
    public void Counting_starts_again_after_a_lockout_expires()
    {
        var user = LockedUser();

        user.RegisterFailedLogin(Now + User.LockoutDuration);

        Assert.Equal(1, user.FailedLoginCount);
        Assert.False(user.IsLockedOut(Now + User.LockoutDuration));
    }

    [Fact]
    public void Reset_clears_the_counter_and_the_lockout()
    {
        var user = LockedUser();

        user.ResetFailedLogins();

        Assert.Equal(0, user.FailedLoginCount);
        Assert.False(user.IsLockedOut(Now));
    }

    [Theory]
    [InlineData("  Someone@Example.COM ", "someone@example.com")]
    [InlineData("INFO@EXAMPLE.COM", "info@example.com")]
    public void Emails_are_trimmed_and_lowercased_independent_of_culture(string input, string expected)
    {
        var previous = Thread.CurrentThread.CurrentCulture;
        try
        {
            // Turkish casing would turn I into a dotless i.
            Thread.CurrentThread.CurrentCulture = new System.Globalization.CultureInfo("tr-TR");

            Assert.Equal(expected, User.NormalizeEmail(input));
        }
        finally
        {
            Thread.CurrentThread.CurrentCulture = previous;
        }
    }
}
