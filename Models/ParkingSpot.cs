namespace OtoparkApi.Models
{
    public class ParkingSpot
    {
        public int Id { get; set; }
        public string SpotCode { get; set; } = string.Empty; // Örn: "A-101"
        public bool IsOccupied { get; set; } = false;        // Dolu mu? (Özel PUT işlemi bunu değiştirecek)
        public bool IsActive { get; set; } = true;           // Soft Delete için

        // Foreign Key (Yabancı Anahtar)
        public int ParkingZoneId { get; set; }
        public ParkingZone? ParkingZone { get; set; }
    }
}