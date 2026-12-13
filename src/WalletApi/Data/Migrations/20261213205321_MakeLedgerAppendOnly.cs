using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace WalletApi.Data.Migrations
{
    /// <inheritdoc />
    public partial class MakeLedgerAppendOnly : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // The history of money is append-only: a correction is a new transaction, never a changed row.
            // INSTEAD OF: the statement is replaced by the error, so nothing is changed at all.
            foreach (var table in new[] { "Transactions", "LedgerEntries" })
            {
                migrationBuilder.Sql($"""
                    CREATE TRIGGER TR_{table}_AppendOnly ON {table} INSTEAD OF UPDATE, DELETE
                    AS
                    BEGIN
                        THROW 51000, '{table} is append-only: rows cannot be updated or deleted.', 1;
                    END
                    """);
            }
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP TRIGGER TR_Transactions_AppendOnly");
            migrationBuilder.Sql("DROP TRIGGER TR_LedgerEntries_AppendOnly");
        }
    }
}
