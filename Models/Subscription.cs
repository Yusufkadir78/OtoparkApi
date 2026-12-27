namespace OtoparkApi.Models;

public class Subscription
{
    public int Id { get; set; }

    public int UserId { get; set; }
    public User User { get; set; } = null!;

    public int VehicleId { get; set; }
    public Vehicle Vehicle { get; set; } = null!;

    public string PlanName { get; set; } = "Aylık"; // Aylık, 3 Aylık, Yıllık, VIP
    public decimal MonthlyFee { get; set; }
    public DateTime StartDate { get; set; } = DateTime.UtcNow;
    public DateTime EndDate { get; set; }
    public bool IsActive { get; set; } = true; // Soft Delete için
}
