namespace OtoparkApi.DTOs;

public record VehicleCreateDto(string PlateNumber, string? BrandModel, int? OwnerUserId);
public record VehicleResponseDto(int Id, string PlateNumber, string? BrandModel, bool IsCurrentlyParked, int? ActiveSpotId, string? ActiveSpotCode);