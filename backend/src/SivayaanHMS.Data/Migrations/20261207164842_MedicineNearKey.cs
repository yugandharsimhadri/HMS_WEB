using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SivayaanHMS.Data.Migrations
{
    /// <inheritdoc />
    public partial class MedicineNearKey : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "NearKey",
                table: "Products",
                type: "text",
                nullable: false,
                defaultValue: "");

            // Filled in for what is already there, or the check at save time
            // would be blind to every medicine entered before today - which is
            // exactly the stock this was written for.
            //
            // The same four parts as Product.NearKeyFor, squashed the same way.
            // [:alnum:] rather than [a-zA-Z0-9], so an accented letter survives
            // here as it does under char.IsLetterOrDigit. Any later save of a
            // row recomputes this in C# anyway, so a disagreement over some
            // exotic character corrects itself rather than persisting.
            migrationBuilder.Sql(@"
                UPDATE ""Products"" SET ""NearKey"" =
                    lower(regexp_replace(coalesce(""Name"", ''), '[^[:alnum:]]', '', 'g')) || '|' ||
                    lower(regexp_replace(coalesce(""Manufacturer"", ''), '[^[:alnum:]]', '', 'g')) || '|' ||
                    lower(regexp_replace(coalesce(""PackSize"", ''), '[^[:alnum:]]', '', 'g')) || '|' ||
                    lower(regexp_replace(coalesce(""Strength"", ''), '[^[:alnum:]]', '', 'g'));");

            migrationBuilder.CreateIndex(
                name: "IX_Products_TenantId_NearKey",
                table: "Products",
                columns: new[] { "TenantId", "NearKey" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Products_TenantId_NearKey",
                table: "Products");

            migrationBuilder.DropColumn(
                name: "NearKey",
                table: "Products");
        }
    }
}
