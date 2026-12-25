using System.ComponentModel.DataAnnotations;

namespace OtoparkApi.Dtos;

public class ParkingSpotInsertDto
{
    [Required] public string SpotCode { get; set; } = string.Empty;
    public int ParkingZoneId { get; set; }
}

public class ParkingSpotUpdateDto
{
    [Required] public string SpotCode { get; set; } = string.Empty;
    public int ParkingZoneId { get; set; }
}

public class ParkingSpotGetDto
{
    public int Id { get; set; }
    public string SpotCode { get; set; } = string.Empty;
    public bool IsOccupied { get; set; }
    public int ParkingZoneId { get; set; }
    public string ZoneName { get; set; } = string.Empty;
}