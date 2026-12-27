using System.ComponentModel.DataAnnotations;

namespace OtoparkApi.Dtos;

// Araç girişi
public class ParkingSessionInsertDto
{
    [Required, StringLength(20)] public string PlateNumber { get; set; } = string.Empty;
    [Range(1, int.MaxValue, ErrorMessage = "Geçerli bir kat/bölge ID girin.")]
    public int ParkingZoneId { get; set; }
    [Range(1, int.MaxValue, ErrorMessage = "Geçerli bir park yeri ID girin.")]
    public int? ParkingSpotId { get; set; } // boşsa sistem ilk boş yeri seçer
}

// Özel PUT: İçerideki aracı başka park yerine taşıma
public class ParkingSessionUpdateDto
{
    [Range(1, int.MaxValue, ErrorMessage = "Geçerli bir park yeri ID girin.")]
    public int ParkingSpotId { get; set; }
}

public class CheckOutDto
{
    [Required, StringLength(20)] public string PlateNumber { get; set; } = string.Empty;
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
    public bool HasActiveSubscription { get; set; }
    public int DurationMinutes { get; set; }
    public decimal EstimatedFee { get; set; }
}
