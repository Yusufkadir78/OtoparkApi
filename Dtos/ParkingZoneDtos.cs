namespace OtoparkApi.Dtos
{
    public class ParkingZoneInsertDto
    {
        public string ZoneName { get; set; } = string.Empty;
    }

    public class ParkingZoneUpdateDto
    {
        public string ZoneName { get; set; } = string.Empty;
    }

    public class ParkingZoneGetDto
    {
        public int Id { get; set; }
        public string ZoneName { get; set; } = string.Empty;
    }
}