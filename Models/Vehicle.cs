namespace OtoparkApi.Models;

public class Vehicle
{
    public int Id { get; set; }
    public string PlateNumber { get; set; } = string.Empty; // Örn: "34ABC123"
    public string? BrandModel { get; set; }
    public int? OwnerUserId { get; set; }
    public User? OwnerUser { get; set; }
    public bool IsActive { get; set; } = true;

    public ICollection<ParkingSession> Sessions { get; set; } = new List<ParkingSession>();
    public ICollection<Subscription> Subscriptions { get; set; } = new List<Subscription>();
}