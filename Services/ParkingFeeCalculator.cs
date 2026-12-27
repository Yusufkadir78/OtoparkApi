using OtoparkApi.Dtos;

namespace OtoparkApi.Services;

public interface IParkingFeeCalculator
{
    void ApplyFee(ParkingSessionGetDto dto);
    void ApplyFees(IEnumerable<ParkingSessionGetDto> list);
}

// O(1) sabit zamanlı süre ve ücret hesaplayıcı (abonelikli araçlar ücretsizdir)
public sealed class ParkingFeeCalculator : IParkingFeeCalculator
{
    private readonly decimal _hourlyRate;
    private readonly int _freeMinutes;

    public ParkingFeeCalculator(IConfiguration config)
    {
        _hourlyRate = config.GetValue<decimal?>("ParkingTariff:HourlyRate") ?? 50m;
        _freeMinutes = config.GetValue<int?>("ParkingTariff:FreeMinutes") ?? 15;
    }

    public void ApplyFee(ParkingSessionGetDto dto)
    {
        var end = dto.ExitTime ?? DateTime.UtcNow;
        var totalMinutes = Math.Max(0, (int)Math.Ceiling((end - dto.EntryTime).TotalMinutes));
        dto.DurationMinutes = totalMinutes;

        if (dto.HasActiveSubscription || totalMinutes <= _freeMinutes)
        {
            dto.EstimatedFee = 0m;
            return;
        }

        var billableHours = (int)Math.Ceiling(totalMinutes / 60.0);
        dto.EstimatedFee = billableHours * _hourlyRate;
    }

    public void ApplyFees(IEnumerable<ParkingSessionGetDto> list)
    {
        foreach (var item in list)
            ApplyFee(item);
    }
}
