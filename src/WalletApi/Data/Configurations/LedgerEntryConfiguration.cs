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
            table.HasTrigger("TR_LedgerEntries_AppendOnly");
        });

        // History is read per wallet, newest first. The included columns are everything the query needs
        // from this table: without them SQL Server scans the whole ledger instead of using the index.
        builder.HasIndex(entry => new { entry.WalletId, entry.Id })
            .IncludeProperties(entry => new { entry.TransactionId, entry.Amount, entry.BalanceAfter });

        // Finds the other entry of a transfer (the counterparty in the history) without touching the table.
        builder.HasIndex(entry => entry.TransactionId)
            .IncludeProperties(entry => entry.WalletId);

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
