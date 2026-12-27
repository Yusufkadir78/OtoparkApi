using System.ComponentModel.DataAnnotations;

namespace OtoparkApi.Dtos;

public class SubscriptionInsertDto
{
    [Range(1, int.MaxValue, ErrorMessage = "Geçerli bir kullanıcı ID girin.")]
    public int UserId { get; set; }

    [Range(1, int.MaxValue, ErrorMessage = "Geçerli bir araç ID girin.")]
    public int VehicleId { get; set; }

    [Required, StringLength(50)]
    public string PlanName { get; set; } = "Aylık";

    [Range(0.01, 1000000, ErrorMessage = "Aylık ücret 0'dan büyük olmalıdır.")]
    public decimal MonthlyFee { get; set; }

    [Range(1, 36, ErrorMessage = "Abonelik süresi 1 ile 36 ay arasında olmalıdır.")]
    public int DurationMonths { get; set; } = 1;
}

public class SubscriptionUpdateDto
{
    [Required, StringLength(50)]
    public string PlanName { get; set; } = "Aylık";

    [Range(0.01, 1000000, ErrorMessage = "Aylık ücret 0'dan büyük olmalıdır.")]
    public decimal MonthlyFee { get; set; }

    public DateTime EndDate { get; set; }
}

public class SubscriptionRenewDto
{
    [Range(1, 36, ErrorMessage = "Uzatma süresi 1 ile 36 ay arasında olmalıdır.")]
    public int AdditionalMonths { get; set; } = 1;
}

public class SubscriptionGetDto
{
    public int Id { get; set; }
    public int UserId { get; set; }
    public string UserName { get; set; } = string.Empty;
    public int VehicleId { get; set; }
    public string PlateNumber { get; set; } = string.Empty;
    public string PlanName { get; set; } = string.Empty;
    public decimal MonthlyFee { get; set; }
    public DateTime StartDate { get; set; }
    public DateTime EndDate { get; set; }
    public bool IsCurrentlyValid { get; set; }
    public int RemainingDays { get; set; }
}
