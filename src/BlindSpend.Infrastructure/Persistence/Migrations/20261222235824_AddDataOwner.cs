using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BlindSpend.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddDataOwner : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Existing rows have no owner, and guessing one could show them to the wrong person: they are deleted.
            // A sync imports the transactions again. Sign-in accounts are kept.
            migrationBuilder.Sql("""DELETE FROM "Accounts";"""); // cascades to Transactions
            migrationBuilder.Sql("""DELETE FROM "CategoryRules";""");
            migrationBuilder.Sql("""DELETE FROM "AiExchangeLogs";""");

            migrationBuilder.DropIndex(
                name: "IX_Transactions_Provider_ExternalId",
                table: "Transactions");

            migrationBuilder.DropIndex(
                name: "IX_CategoryRules_Pattern",
                table: "CategoryRules");

            migrationBuilder.DropIndex(
                name: "IX_AiExchangeLogs_CreatedAt",
                table: "AiExchangeLogs");

            migrationBuilder.DropIndex(
                name: "IX_Accounts_Provider_ExternalId",
                table: "Accounts");

            migrationBuilder.AddColumn<Guid>(
                name: "UserId",
                table: "CategoryRules",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

            migrationBuilder.AddColumn<Guid>(
                name: "UserId",
                table: "AiExchangeLogs",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

            migrationBuilder.AddColumn<Guid>(
                name: "UserId",
                table: "Accounts",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

            migrationBuilder.CreateIndex(
                name: "IX_Transactions_AccountId_Provider_ExternalId",
                table: "Transactions",
                columns: new[] { "AccountId", "Provider", "ExternalId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_CategoryRules_UserId_Pattern",
                table: "CategoryRules",
                columns: new[] { "UserId", "Pattern" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_AiExchangeLogs_UserId_CreatedAt",
                table: "AiExchangeLogs",
                columns: new[] { "UserId", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_Accounts_UserId_Provider_ExternalId",
                table: "Accounts",
                columns: new[] { "UserId", "Provider", "ExternalId" },
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_Accounts_AspNetUsers_UserId",
                table: "Accounts",
                column: "UserId",
                principalTable: "AspNetUsers",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_AiExchangeLogs_AspNetUsers_UserId",
                table: "AiExchangeLogs",
                column: "UserId",
                principalTable: "AspNetUsers",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_CategoryRules_AspNetUsers_UserId",
                table: "CategoryRules",
                column: "UserId",
                principalTable: "AspNetUsers",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Accounts_AspNetUsers_UserId",
                table: "Accounts");

            migrationBuilder.DropForeignKey(
                name: "FK_AiExchangeLogs_AspNetUsers_UserId",
                table: "AiExchangeLogs");

            migrationBuilder.DropForeignKey(
                name: "FK_CategoryRules_AspNetUsers_UserId",
                table: "CategoryRules");

            migrationBuilder.DropIndex(
                name: "IX_Transactions_AccountId_Provider_ExternalId",
                table: "Transactions");

            migrationBuilder.DropIndex(
                name: "IX_CategoryRules_UserId_Pattern",
                table: "CategoryRules");

            migrationBuilder.DropIndex(
                name: "IX_AiExchangeLogs_UserId_CreatedAt",
                table: "AiExchangeLogs");

            migrationBuilder.DropIndex(
                name: "IX_Accounts_UserId_Provider_ExternalId",
                table: "Accounts");

            migrationBuilder.DropColumn(
                name: "UserId",
                table: "CategoryRules");

            migrationBuilder.DropColumn(
                name: "UserId",
                table: "AiExchangeLogs");

            migrationBuilder.DropColumn(
                name: "UserId",
                table: "Accounts");

            migrationBuilder.CreateIndex(
                name: "IX_Transactions_Provider_ExternalId",
                table: "Transactions",
                columns: new[] { "Provider", "ExternalId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_CategoryRules_Pattern",
                table: "CategoryRules",
                column: "Pattern",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_AiExchangeLogs_CreatedAt",
                table: "AiExchangeLogs",
                column: "CreatedAt");

            migrationBuilder.CreateIndex(
                name: "IX_Accounts_Provider_ExternalId",
                table: "Accounts",
                columns: new[] { "Provider", "ExternalId" },
                unique: true);
        }
    }
}
