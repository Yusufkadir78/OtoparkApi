using System.ComponentModel.DataAnnotations;

namespace OtoparkApi.Dtos;

public class VehicleInsertDto
{
    [Required, StringLength(20)] public string PlateNumber { get; set; } = string.Empty;
    [StringLength(100)] public string? BrandModel { get; set; }
    [Range(1, int.MaxValue, ErrorMessage = "Geçerli bir kullanıcı ID girin.")]
    public int? OwnerUserId { get; set; }
}

public class VehicleUpdateDto
{
    [Required, StringLength(20)] public string PlateNumber { get; set; } = string.Empty;
    [StringLength(100)] public string? BrandModel { get; set; }
    [Range(1, int.MaxValue, ErrorMessage = "Geçerli bir kullanıcı ID girin.")]
    public int? OwnerUserId { get; set; }
}

// Özel PUT: Araç sahibini atama/değiştirme/kaldırma
public class VehicleOwnerUpdateDto
{
    [Range(1, int.MaxValue, ErrorMessage = "Geçerli bir kullanıcı ID girin.")]
    public int? OwnerUserId { get; set; }
}

public class VehicleGetDto
{
    public int Id { get; set; }
    public string PlateNumber { get; set; } = string.Empty;
    public string? BrandModel { get; set; }
    public int? OwnerUserId { get; set; }
    public string? OwnerUserName { get; set; }
    public bool HasActiveSubscription { get; set; }
    public bool IsCurrentlyParked { get; set; }
    public int? ActiveSpotId { get; set; }
    public string? ActiveSpotCode { get; set; }
}
