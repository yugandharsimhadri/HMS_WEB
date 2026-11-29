using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SivayaanHMS.Data.Migrations
{
    /// <inheritdoc />
    public partial class ClinicWhatsAppSwitch : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "WhatsAppEnabled",
                table: "Tenants",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            // Clinics that exist already keep the WhatsApp messages they get today
            // (welcome, password-reset codes); only clinics registered from now on start
            // off until platform support turns them on.
            migrationBuilder.Sql("UPDATE \"Tenants\" SET \"WhatsAppEnabled\" = true;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "WhatsAppEnabled",
                table: "Tenants");
        }
    }
}
