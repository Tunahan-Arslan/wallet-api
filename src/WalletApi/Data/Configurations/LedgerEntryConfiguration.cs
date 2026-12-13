using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using WalletApi.Domain;

namespace WalletApi.Data.Configurations;

public sealed class LedgerEntryConfiguration : IEntityTypeConfiguration<LedgerEntry>
{
    public void Configure(EntityTypeBuilder<LedgerEntry> builder)
    {
        builder.ToTable(table =>
        {
            table.HasCheckConstraint("CK_LedgerEntries_Amount_NotZero", "[Amount] <> 0");
            table.HasCheckConstraint("CK_LedgerEntries_BalanceAfter_NotNegative", "[BalanceAfter] >= 0");
        });

        // History is read per wallet, newest first.
        builder.HasIndex(entry => new { entry.WalletId, entry.Id });

        builder.HasOne(entry => entry.Transaction)
            .WithMany()
            .HasForeignKey(entry => entry.TransactionId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<Wallet>()
            .WithMany()
            .HasForeignKey(entry => entry.WalletId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
