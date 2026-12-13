using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using WalletApi.Common;
using WalletApi.Domain;

namespace WalletApi.Data.Configurations;

public sealed class TransactionConfiguration : IEntityTypeConfiguration<Transaction>
{
    public void Configure(EntityTypeBuilder<Transaction> builder)
    {
        builder.ToTable(table =>
        {
            table.HasCheckConstraint("CK_Transactions_Amount_Positive", "[Amount] > 0");
            // Rejects UPDATE and DELETE (created in a migration). Declaring it also makes EF Core insert
            // without an OUTPUT clause, which SQL Server does not allow on a table with triggers.
            table.HasTrigger("TR_Transactions_AppendOnly");
        });
        builder.HasIndex(transaction => transaction.PublicId).IsUnique();
        builder.Property(transaction => transaction.Type).HasConversion<string>().HasMaxLength(20);

        // Binary collation: keys that differ only in letter case are different keys.
        builder.Property(transaction => transaction.IdempotencyKey)
            .HasMaxLength(IdempotencyKey.MaxLength)
            .IsUnicode(false)
            .UseCollation("Latin1_General_100_BIN2");
        builder.HasIndex(transaction => new { transaction.InitiatorUserId, transaction.IdempotencyKey }).IsUnique();

        builder.Property(transaction => transaction.RequestHash).HasMaxLength(32).IsFixedLength();

        // Read back as UTC, so that a replayed response is identical to the first one.
        builder.Property(transaction => transaction.CreatedAtUtc)
            .HasConversion(value => value, value => DateTime.SpecifyKind(value, DateTimeKind.Utc));

        builder.HasOne<User>()
            .WithMany()
            .HasForeignKey(transaction => transaction.InitiatorUserId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
