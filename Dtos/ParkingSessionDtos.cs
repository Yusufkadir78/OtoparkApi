using System.ComponentModel.DataAnnotations;

namespace OtoparkApi.Dtos;

// Araç girişi
public class ParkingSessionInsertDto
{
    [Required] public string PlateNumber { get; set; } = string.Empty;
    public int ParkingZoneId { get; set; }
    public int? ParkingSpotId { get; set; } // boşsa sistem ilk boş yeri seçer
}

// İçerideki aracı başka yere alma
public class ParkingSessionUpdateDto
{
    public int ParkingSpotId { get; set; }
}

public class CheckOutDto
{
    [Required] public string PlateNumber { get; set; } = string.Empty;
}

public class ParkingSessionGetDto
{
    public int Id { get; set; }
    public int VehicleId { get; set; }
    public string PlateNumber { get; set; } = string.Empty;
    public int ParkingZoneId { get; set; }
    public string ZoneName { get; set; } = string.Empty;
    public int ParkingSpotId { get; set; }
    public string SpotCode { get; set; } = string.Empty;
    public DateTime EntryTime { get; set; }
    public DateTime? ExitTime { get; set; }
}