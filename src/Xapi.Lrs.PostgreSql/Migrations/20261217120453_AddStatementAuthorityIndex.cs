using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Xapi.Lrs.PostgreSql.Migrations
{
    /// <inheritdoc />
    internal partial class AddStatementAuthorityIndex : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateIndex(
                name: "ix_xapi_statement_authority_key_pk",
                table: "xapi_statement",
                columns: new[] { "authority_key", "pk" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_xapi_statement_authority_key_pk",
                table: "xapi_statement");
        }
    }
}
