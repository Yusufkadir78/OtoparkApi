namespace OtoparkApi.Models;

public class ParkingSession
{
    public int Id { get; set; }

    public int VehicleId { get; set; }
    public Vehicle Vehicle { get; set; } = null!;

    public int ParkingZoneId { get; set; }
    public ParkingZone ParkingZone { get; set; } = null!;

    public int ParkingSpotId { get; set; }
    public ParkingSpot ParkingSpot { get; set; } = null!;

    public DateTime EntryTime { get; set; } = DateTime.UtcNow;
    public DateTime? ExitTime { get; set; }
    public bool IsActive { get; set; } = true;
}