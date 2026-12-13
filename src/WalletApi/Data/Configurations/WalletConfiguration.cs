using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using WalletApi.Domain;

namespace WalletApi.Data.Configurations;

public sealed class WalletConfiguration : IEntityTypeConfiguration<Wallet>
{
    public void Configure(EntityTypeBuilder<Wallet> builder)
    {
        builder.ToTable(table => table.HasCheckConstraint("CK_Wallets_Balance_NotNegative", "[Balance] >= 0"));
        builder.HasIndex(wallet => wallet.PublicId).IsUnique();

        // One wallet per user; the unique index on UserId comes with the one-to-one relationship.
        builder.HasOne(wallet => wallet.User)
            .WithOne()
            .HasForeignKey<Wallet>(wallet => wallet.UserId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
