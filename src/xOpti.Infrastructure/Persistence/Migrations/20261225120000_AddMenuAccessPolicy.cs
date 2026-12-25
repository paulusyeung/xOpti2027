using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace xOpti.Infrastructure.Persistence.Migrations;

/// <inheritdoc />
public partial class AddMenuAccessPolicy : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "menu_access_policy",
            schema: "platform",
            columns: table => new
            {
                subject_type = table.Column<string>(
                    type: "character varying(16)", maxLength: 16, nullable: false),
                subject_key = table.Column<string>(
                    type: "character varying(4)", maxLength: 4, nullable: false),
                values_json = table.Column<string>(type: "jsonb", nullable: false),
                updated_at = table.Column<DateTimeOffset>(
                    type: "timestamp with time zone", nullable: false),
                updated_by = table.Column<string>(
                    type: "character varying(64)", maxLength: 64, nullable: true),
            },
            constraints: table =>
            {
                table.PrimaryKey(
                    "pk_menu_access_policy", x => new { x.subject_type, x.subject_key });
                table.CheckConstraint(
                    "ck_menu_access_policy_subject_type",
                    "subject_type IN ('staff', 'job-title')");
            });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "menu_access_policy",
            schema: "platform");
    }
}
