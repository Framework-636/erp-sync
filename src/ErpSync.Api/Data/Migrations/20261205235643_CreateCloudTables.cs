using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ErpSync.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class CreateCloudTables : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Item",
                columns: table => new
                {
                    ItemCode = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Description = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    ProductLine = table.Column<string>(type: "nvarchar(10)", maxLength: 10, nullable: false),
                    Category = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Brand = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: true),
                    UnitOfMeasure = table.Column<string>(type: "nvarchar(10)", maxLength: 10, nullable: false),
                    CasePack = table.Column<int>(type: "int", nullable: false),
                    UpcCode = table.Column<string>(type: "nvarchar(14)", maxLength: 14, nullable: true),
                    Weight = table.Column<decimal>(type: "decimal(10,3)", precision: 10, scale: 3, nullable: true),
                    StandardCost = table.Column<decimal>(type: "decimal(19,4)", precision: 19, scale: 4, nullable: false),
                    ListPrice = table.Column<decimal>(type: "decimal(19,4)", precision: 19, scale: 4, nullable: false),
                    Status = table.Column<string>(type: "char(1)", nullable: false),
                    Taxable = table.Column<bool>(type: "bit", nullable: false),
                    Revision = table.Column<long>(type: "bigint", nullable: false),
                    DeletedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    SyncedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Item", x => x.ItemCode);
                });

            migrationBuilder.CreateTable(
                name: "ItemWarehouse",
                columns: table => new
                {
                    ItemCode = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    WarehouseCode = table.Column<string>(type: "nvarchar(4)", maxLength: 4, nullable: false),
                    QuantityOnHand = table.Column<decimal>(type: "decimal(16,3)", precision: 16, scale: 3, nullable: false),
                    QuantityOnSalesOrder = table.Column<decimal>(type: "decimal(16,3)", precision: 16, scale: 3, nullable: false),
                    QuantityOnPurchaseOrder = table.Column<decimal>(type: "decimal(16,3)", precision: 16, scale: 3, nullable: false),
                    QuantityBackordered = table.Column<decimal>(type: "decimal(16,3)", precision: 16, scale: 3, nullable: false),
                    ReorderPoint = table.Column<decimal>(type: "decimal(16,3)", precision: 16, scale: 3, nullable: false),
                    Revision = table.Column<long>(type: "bigint", nullable: false),
                    DeletedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    SyncedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ItemWarehouse", x => new { x.ItemCode, x.WarehouseCode });
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Item");

            migrationBuilder.DropTable(
                name: "ItemWarehouse");
        }
    }
}
