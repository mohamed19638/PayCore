using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PayCore.Infrastructure.Data.Migrations;

/// <inheritdoc />
public partial class InitialMerchantAccess : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "merchants",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                Name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                IsActive = table.Column<bool>(type: "boolean", nullable: false),
                CreatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_merchants", x => x.Id);
            });

        migrationBuilder.CreateTable(
            name: "api_keys",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                MerchantId = table.Column<Guid>(type: "uuid", nullable: false),
                KeyId = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                SecretHash = table.Column<byte[]>(type: "bytea", maxLength: 32, nullable: false),
                IsRevoked = table.Column<bool>(type: "boolean", nullable: false),
                ExpiresAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                CreatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                RevokedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_api_keys", x => x.Id);
                table.ForeignKey(
                    name: "FK_api_keys_merchants_MerchantId",
                    column: x => x.MerchantId,
                    principalTable: "merchants",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex(
            name: "IX_api_keys_KeyId",
            table: "api_keys",
            column: "KeyId",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_api_keys_MerchantId",
            table: "api_keys",
            column: "MerchantId");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "api_keys");

        migrationBuilder.DropTable(
            name: "merchants");
    }
}
