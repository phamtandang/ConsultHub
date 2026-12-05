using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ConsultHub.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddRealtimeChatIndexesAndIdempotency : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_ConsultationMessages_SessionId",
                table: "ConsultationMessages");

            migrationBuilder.AddColumn<string>(
                name: "ClientMessageId",
                table: "ConsultationMessages",
                type: "TEXT",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "ReadAt",
                table: "ConsultationMessages",
                type: "TEXT",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_ConsultationMessages_SessionId_ClientMessageId",
                table: "ConsultationMessages",
                columns: new[] { "SessionId", "ClientMessageId" },
                unique: true,
                filter: "[ClientMessageId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_ConsultationMessages_SessionId_SentAt_Id",
                table: "ConsultationMessages",
                columns: new[] { "SessionId", "SentAt", "Id" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_ConsultationMessages_SessionId_ClientMessageId",
                table: "ConsultationMessages");

            migrationBuilder.DropIndex(
                name: "IX_ConsultationMessages_SessionId_SentAt_Id",
                table: "ConsultationMessages");

            migrationBuilder.DropColumn(
                name: "ClientMessageId",
                table: "ConsultationMessages");

            migrationBuilder.DropColumn(
                name: "ReadAt",
                table: "ConsultationMessages");

            migrationBuilder.CreateIndex(
                name: "IX_ConsultationMessages_SessionId",
                table: "ConsultationMessages",
                column: "SessionId");
        }
    }
}
