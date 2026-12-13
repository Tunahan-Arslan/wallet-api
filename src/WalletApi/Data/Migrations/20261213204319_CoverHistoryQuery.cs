using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace WalletApi.Data.Migrations
{
    /// <inheritdoc />
    public partial class CoverHistoryQuery : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_LedgerEntries_WalletId_Id",
                table: "LedgerEntries");

            migrationBuilder.CreateIndex(
                name: "IX_LedgerEntries_WalletId_Id",
                table: "LedgerEntries",
                columns: new[] { "WalletId", "Id" })
                .Annotation("SqlServer:Include", new[] { "TransactionId", "Amount", "BalanceAfter" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_LedgerEntries_WalletId_Id",
                table: "LedgerEntries");

            migrationBuilder.CreateIndex(
                name: "IX_LedgerEntries_WalletId_Id",
                table: "LedgerEntries",
                columns: new[] { "WalletId", "Id" });
        }
    }
}
