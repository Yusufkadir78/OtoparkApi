namespace OtoparkApi.Dtos
{
    public class ParkingSpotInsertDto
    {
        public string SpotCode { get; set; } = string.Empty;
        public int ParkingZoneId { get; set; }
    }

    public class ParkingSpotUpdateDto
    {
        public string SpotCode { get; set; } = string.Empty;
        public int ParkingZoneId { get; set; }
    }

    public class ParkingSpotGetDto
    {
        public ParkingSpotGetDto(int id, string spotCode, bool isOccupied, int parkingZoneId, string zoneName)
        {
            Id = id;
            SpotCode = spotCode;
            IsOccupied = isOccupied;
            ParkingZoneId = parkingZoneId;
            ZoneName = zoneName;
        }

        public int Id { get; set; }
        public string SpotCode { get; set; } = string.Empty;
        public bool IsOccupied { get; set; }
        public int ParkingZoneId { get; set; }
        public string ZoneName { get; set; } = string.Empty;
    }
}