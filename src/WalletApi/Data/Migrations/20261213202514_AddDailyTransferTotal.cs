using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace WalletApi.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddDailyTransferTotal : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateOnly>(
                name: "OutgoingTransferDay",
                table: "Wallets",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "OutgoingTransferTotal",
                table: "Wallets",
                type: "bigint",
                nullable: false,
                defaultValue: 0L);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "OutgoingTransferDay",
                table: "Wallets");

            migrationBuilder.DropColumn(
                name: "OutgoingTransferTotal",
                table: "Wallets");
        }
    }
}
