using System.ComponentModel.DataAnnotations;

namespace OtoparkApi.Dtos;

public class ParkingZoneInsertDto
{
    [Required] public string ZoneName { get; set; } = string.Empty;
}

public class ParkingZoneUpdateDto
{
    [Required] public string ZoneName { get; set; } = string.Empty;
}

public class ParkingZoneGetDto
{
    public int Id { get; set; }
    public string ZoneName { get; set; } = string.Empty;
}