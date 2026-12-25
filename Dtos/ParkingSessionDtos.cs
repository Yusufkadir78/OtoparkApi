namespace OtoparkApi.DTOs;

public record CheckInRequestDto(
    string PlateNumber,
    int ParkingZoneId,
    int? ParkingSpotId // Boş bırakılırsa bölgedeki ilk boş aktif spot seçilebilir
);

public record CheckOutRequestDto(string PlateNumber);

public record ActiveVehicleSessionDto(
    int SessionId,
    int VehicleId,
    string PlateNumber,
    int ParkingZoneId,
    string ZoneName,
    int ParkingSpotId,
    string SpotCode,
    DateTime EntryTime
);