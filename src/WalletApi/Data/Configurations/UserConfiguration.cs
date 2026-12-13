using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using WalletApi.Domain;

namespace WalletApi.Data.Configurations;

public sealed class UserConfiguration : IEntityTypeConfiguration<User>
{
    public const int EmailMaxLength = 254;

    public void Configure(EntityTypeBuilder<User> builder)
    {
        // A fixed collation, so e-mail comparison does not depend on the server's default.
        builder.Property(user => user.Email)
            .HasMaxLength(EmailMaxLength)
            .UseCollation("Latin1_General_100_CI_AS");
        builder.HasIndex(user => user.Email).IsUnique();
        builder.Property(user => user.PasswordHash).HasMaxLength(200);
    }
}
