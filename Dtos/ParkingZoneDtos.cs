using System.ComponentModel.DataAnnotations;

namespace OtoparkApi.Dtos;

public class ParkingZoneInsertDto
{
    [Required, StringLength(100)] public string ZoneName { get; set; } = string.Empty;
}

public class ParkingZoneUpdateDto
{
    [Required, StringLength(100)] public string ZoneName { get; set; } = string.Empty;
}

public class ParkingZoneGetDto
{
    public int Id { get; set; }
    public string ZoneName { get; set; } = string.Empty;
    public int TotalSpots { get; set; }
    public int OccupiedSpots { get; set; }
    public int AvailableSpots { get; set; }
}
