using System.ComponentModel.DataAnnotations;

namespace OtoparkApi.Dtos;

public class ParkingSpotInsertDto
{
    [Required, StringLength(50)] public string SpotCode { get; set; } = string.Empty;
    [Range(1, int.MaxValue, ErrorMessage = "Geçerli bir kat/bölge ID girin.")]
    public int ParkingZoneId { get; set; }
}

public class ParkingSpotUpdateDto
{
    [Required, StringLength(50)] public string SpotCode { get; set; } = string.Empty;
    [Range(1, int.MaxValue, ErrorMessage = "Geçerli bir kat/bölge ID girin.")]
    public int ParkingZoneId { get; set; }
}

// Özel PUT: Park yerinin doluluk durumunu açıkça (idempotent) belirleme
public class ParkingSpotStatusUpdateDto
{
    public bool IsOccupied { get; set; }
}

public class ParkingSpotGetDto
{
    public int Id { get; set; }
    public string SpotCode { get; set; } = string.Empty;
    public bool IsOccupied { get; set; }
    public int ParkingZoneId { get; set; }
    public string ZoneName { get; set; } = string.Empty;
}
