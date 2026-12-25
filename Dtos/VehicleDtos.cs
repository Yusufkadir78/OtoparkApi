using System.ComponentModel.DataAnnotations;

namespace OtoparkApi.Dtos;

public class VehicleInsertDto
{
    [Required] public string PlateNumber { get; set; } = string.Empty;
    public string? BrandModel { get; set; }
    public int? OwnerUserId { get; set; }
}

public class VehicleUpdateDto
{
    [Required] public string PlateNumber { get; set; } = string.Empty;
    public string? BrandModel { get; set; }
    public int? OwnerUserId { get; set; }
}

public class VehicleGetDto
{
    public int Id { get; set; }
    public string PlateNumber { get; set; } = string.Empty;
    public string? BrandModel { get; set; }
    public int? OwnerUserId { get; set; }
    public bool IsCurrentlyParked { get; set; }
    public int? ActiveSpotId { get; set; }
    public string? ActiveSpotCode { get; set; }
}