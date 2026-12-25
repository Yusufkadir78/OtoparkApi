using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OtoparkApi.Migrations
{
    /// <inheritdoc />
    public partial class UniqueOpenSession : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_ParkingSessions_ParkingSpotId",
                table: "ParkingSessions");

            migrationBuilder.CreateIndex(
                name: "IX_ParkingSessions_ParkingSpotId",
                table: "ParkingSessions",
                column: "ParkingSpotId",
                unique: true,
                filter: "[ExitTime] IS NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_ParkingSessions_ParkingSpotId",
                table: "ParkingSessions");

            migrationBuilder.CreateIndex(
                name: "IX_ParkingSessions_ParkingSpotId",
                table: "ParkingSessions",
                column: "ParkingSpotId");
        }
    }
}
