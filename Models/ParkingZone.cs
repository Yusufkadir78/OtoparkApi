namespace OtoparkApi.Models
{
    public class ParkingZone
    {
        public int Id { get; set; }
        public string ZoneName { get; set; } = string.Empty; // Örn: "Kat 1 - A Blok"
        public bool IsActive { get; set; } = true; // Soft Delete için

        // Bire-Çok ilişki: Bir katta birden fazla park yeri olur
        public List<ParkingSpot> ParkingSpots { get; set; } = new();
    }
}