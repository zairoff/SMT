using System;
using Microsoft.EntityFrameworkCore.Migrations;

namespace SMT.Access.Migrations
{
    public partial class AddScanRules : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "ScanRules",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    Name = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    Priority = table.Column<int>(type: "int", nullable: false),
                    IsActive = table.Column<bool>(type: "bit", nullable: false),
                    Type = table.Column<int>(type: "int", nullable: false),
                    Separators = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: true),
                    FieldIndex = table.Column<int>(type: "int", nullable: true),
                    RemoveEmptyFields = table.Column<bool>(type: "bit", nullable: false),
                    Start = table.Column<int>(type: "int", nullable: true),
                    Length = table.Column<int>(type: "int", nullable: true),
                    Pattern = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    MustContain = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    RemoveChars = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: true),
                    Example = table.Column<string>(type: "nvarchar(800)", maxLength: 800, nullable: true),
                    CreatedBy = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedBy = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ScanRules", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "UnmatchedScans",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    Raw = table.Column<string>(type: "nvarchar(800)", maxLength: 800, nullable: false),
                    Source = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: true),
                    Count = table.Column<int>(type: "int", nullable: false),
                    FirstSeenAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    LastSeenAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    ResolvedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ResolvedByRuleId = table.Column<int>(type: "int", nullable: true),
                    IsDismissed = table.Column<bool>(type: "bit", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_UnmatchedScans", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ScanRules_Priority",
                table: "ScanRules",
                column: "Priority");

            migrationBuilder.CreateIndex(
                name: "IX_UnmatchedScans_LastSeenAt",
                table: "UnmatchedScans",
                column: "LastSeenAt");

            migrationBuilder.CreateIndex(
                name: "IX_UnmatchedScans_Raw",
                table: "UnmatchedScans",
                column: "Raw");

            // The label formats PrinterApp's FindCode had hard-coded, in the same order, so PrinterApp
            // can switch to /api/ScanRule/resolve without losing any supplier. Operators edit them from here on.
            var seededAt = new DateTime(2026, 12, 1);
            migrationBuilder.InsertData(
                table: "ScanRules",
                columns: new[] { "Name", "Priority", "IsActive", "Type", "Separators", "FieldIndex", "RemoveEmptyFields", "Start", "Length", "Pattern", "RemoveChars", "Example", "CreatedBy", "CreatedAt" },
                values: new object[,]
                {
                    // Type: 0 = Split, 1 = Position, 2 = Regex. The scanner turns the label's full-width '；' into '»'.
                    { "Semicolon label (；) - field 2", 10, true, 0, "；;»", 2, false, null, null, null, null, "AA01344657A00010017；810154649；RE-贴片玻璃釉膜电阻RC-02W2002FT$0402WGF2002TCE$WR04X2002FTL；2026-10-06；69572；10000；2026-10-06", "PrinterApp", seededAt },
                    { "@ label - field 1", 20, true, 0, "@", 1, false, null, null, null, null, null, "PrinterApp", seededAt },
                    { "@ label - field 2", 30, true, 0, "@", 2, false, null, null, null, null, null, "PrinterApp", seededAt },
                    { "Hikeen (-) - field 2", 40, true, 0, "-", 2, false, null, null, null, null, null, "PrinterApp", seededAt },
                    { "* label - field 1", 50, true, 0, "*", 1, false, null, null, null, null, null, "PrinterApp", seededAt },
                    { "& label - field 2 without _", 60, true, 0, "&", 2, false, null, null, null, "_", null, "PrinterApp", seededAt },
                    { "| label - field 2", 70, true, 0, "|", 2, false, null, null, null, null, null, "PrinterApp", seededAt },
                    { "HKC (spaces) - field 2", 80, true, 0, " ", 2, true, null, null, null, null, null, "PrinterApp", seededAt },
                    { "Samsung - first 11 characters", 90, true, 1, null, null, false, 1, 11, null, null, null, "PrinterApp", seededAt },
                    { "Changhon (31 chars, ---) - 9 chars from 6", 100, true, 2, null, null, false, null, null, "^(?=.{31}$)(?=.*---).{5}(?<code>.{9})", null, null, "PrinterApp", seededAt },
                    { "Changhon (31 chars, -) - 11 chars from 4", 110, true, 2, null, null, false, null, null, "^(?=.{31}$)(?!.*---)(?=.*-).{3}(?<code>.{11})", null, null, "PrinterApp", seededAt },
                });
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ScanRules");

            migrationBuilder.DropTable(
                name: "UnmatchedScans");
        }
    }
}
