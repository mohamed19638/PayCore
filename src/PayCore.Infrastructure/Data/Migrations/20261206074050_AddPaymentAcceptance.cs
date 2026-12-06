using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PayCore.Infrastructure.Data.Migrations;

/// <inheritdoc />
public partial class _20261206074050_AddPaymentAcceptance : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "idempotency_records",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                MerchantId = table.Column<Guid>(type: "uuid", nullable: false),
                OperationScope = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                KeyHash = table.Column<byte[]>(type: "bytea", maxLength: 32, nullable: false),
                RequestHash = table.Column<byte[]>(type: "bytea", maxLength: 32, nullable: false),
                ResourceId = table.Column<Guid>(type: "uuid", nullable: false),
                CreatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_idempotency_records", x => x.Id);
                table.ForeignKey(
                    name: "FK_idempotency_records_merchants_MerchantId",
                    column: x => x.MerchantId,
                    principalTable: "merchants",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "payments",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                MerchantId = table.Column<Guid>(type: "uuid", nullable: false),
                PaymentToken = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                Status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                CreatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                UpdatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                AmountMinor = table.Column<long>(type: "bigint", nullable: false),
                Currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_payments", x => x.Id);
                table.ForeignKey(
                    name: "FK_payments_merchants_MerchantId",
                    column: x => x.MerchantId,
                    principalTable: "merchants",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex(
            name: "IX_idempotency_records_MerchantId_OperationScope_KeyHash",
            table: "idempotency_records",
            columns: new[] { "MerchantId", "OperationScope", "KeyHash" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_payments_MerchantId_CreatedAtUtc_Id",
            table: "payments",
            columns: new[] { "MerchantId", "CreatedAtUtc", "Id" });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "idempotency_records");

        migrationBuilder.DropTable(
            name: "payments");
    }
}
