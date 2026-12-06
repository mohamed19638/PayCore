using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PayCore.Infrastructure.Data.Migrations;

/// <inheritdoc />
public partial class _20261206213842_AddPaymentAttempts : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "payment_attempts",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                PaymentId = table.Column<Guid>(type: "uuid", nullable: false),
                MerchantId = table.Column<Guid>(type: "uuid", nullable: false),
                ExternalReference = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                Status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                RetryCount = table.Column<int>(type: "integer", nullable: false),
                LeaseToken = table.Column<Guid>(type: "uuid", nullable: true),
                LeaseExpiresAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                FailureReason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                CreatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_payment_attempts", x => x.Id);
                table.ForeignKey(
                    name: "FK_payment_attempts_merchants_MerchantId",
                    column: x => x.MerchantId,
                    principalTable: "merchants",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_payment_attempts_payments_PaymentId",
                    column: x => x.PaymentId,
                    principalTable: "payments",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex(
            name: "IX_payment_attempts_ExternalReference",
            table: "payment_attempts",
            column: "ExternalReference",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_payment_attempts_MerchantId",
            table: "payment_attempts",
            column: "MerchantId");

        migrationBuilder.CreateIndex(
            name: "IX_payment_attempts_PaymentId",
            table: "payment_attempts",
            column: "PaymentId",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_payment_attempts_Status_LeaseExpiresAtUtc_RetryCount",
            table: "payment_attempts",
            columns: new[] { "Status", "LeaseExpiresAtUtc", "RetryCount" });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "payment_attempts");
    }
}
