using Microsoft.EntityFrameworkCore.Migrations;

namespace SMT.Access.Migrations
{
    public partial class UniqueReturnedProductScanBarcode : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Boards scanned more than once before duplicates were rejected: keep the first
            // scan of each barcode so it is counted once, and trim stray whitespace.
            migrationBuilder.Sql("UPDATE ReturnedProductScans SET Barcode = LTRIM(RTRIM(Barcode)) WHERE Barcode IS NOT NULL;");
            migrationBuilder.Sql(@"
DELETE s FROM ReturnedProductScans s
WHERE s.Barcode IS NOT NULL
  AND EXISTS (SELECT 1 FROM ReturnedProductScans f WHERE f.Barcode = s.Barcode AND f.Id < s.Id);");

            migrationBuilder.AlterColumn<string>(
                name: "Barcode",
                table: "ReturnedProductScans",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "nvarchar(max)",
                oldNullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_ReturnedProductScans_Barcode",
                table: "ReturnedProductScans",
                column: "Barcode",
                unique: true,
                filter: "[Barcode] IS NOT NULL");
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_ReturnedProductScans_Barcode",
                table: "ReturnedProductScans");

            migrationBuilder.AlterColumn<string>(
                name: "Barcode",
                table: "ReturnedProductScans",
                type: "nvarchar(max)",
                nullable: true,
                oldClrType: typeof(string),
                oldType: "nvarchar(100)",
                oldMaxLength: 100,
                oldNullable: true);
        }
    }
}
