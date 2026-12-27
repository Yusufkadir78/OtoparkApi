using System.Linq.Expressions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using OtoparkApi.Data;
using OtoparkApi.Dtos;
using OtoparkApi.Models;
using OtoparkApi.Services;

namespace OtoparkApi.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize]
public class ParkingSessionsController : ControllerBase
{
    private readonly AppDbContext _context;
    private readonly ICacheService _cache;
    private readonly IParkingFeeCalculator _feeCalculator;

    public ParkingSessionsController(
        AppDbContext context,
        ICacheService cache,
        IParkingFeeCalculator feeCalculator)
    {
        _context = context;
        _cache = cache;
        _feeCalculator = feeCalculator;
    }

    private static readonly Expression<Func<ParkingSession, ParkingSessionGetDto>> ToDto = s => new ParkingSessionGetDto
    {
        Id = s.Id,
        VehicleId = s.VehicleId,
        PlateNumber = s.Vehicle.PlateNumber,
        ParkingZoneId = s.ParkingZoneId,
        ZoneName = s.ParkingZone.ZoneName,
        ParkingSpotId = s.ParkingSpotId,
        SpotCode = s.ParkingSpot.SpotCode,
        EntryTime = s.EntryTime,
        ExitTime = s.ExitTime,
        HasActiveSubscription = s.Vehicle.Subscriptions.Any(sub => sub.IsActive && sub.EndDate >= DateTime.UtcNow)
    };

    /// <summary>Tüm giriş-çıkış geçmişini süre ve ücret hesaplamasıyla listeler.</summary>
    [HttpGet]
    public async Task<ActionResult<List<ParkingSessionGetDto>>> GetAll(CancellationToken ct)
    {
        var list = await _context.ParkingSessions
            .AsNoTracking()
            .IgnoreQueryFilters()
            .Where(s => s.IsActive)
            .OrderByDescending(s => s.EntryTime)
            .Select(ToDto)
            .ToListAsync(ct);

        _feeCalculator.ApplyFees(list);
        return Ok(list);
    }

    /// <summary>Şu an otoparkta bulunan aktif araçları Redis önbelleğinden listeler.</summary>
    [HttpGet("active")]
    public async Task<IActionResult> GetActive(CancellationToken ct)
    {
        var cachedList = await _cache.GetAsync<List<ParkingSessionGetDto>>(CacheKeys.ActiveSessions, ct);
        if (cachedList is not null)
        {
            _feeCalculator.ApplyFees(cachedList);
            Response.Headers["X-Cache-Source"] = "Redis Cache";
            return Ok(new { source = "Redis Cache", count = cachedList.Count, data = cachedList });
        }

        var list = await _context.ParkingSessions
            .AsNoTracking()
            .Where(s => s.ExitTime == null)
            .OrderByDescending(s => s.EntryTime)
            .Select(ToDto)
            .ToListAsync(ct);

        _feeCalculator.ApplyFees(list);
        await _cache.SetAsync(CacheKeys.ActiveSessions, list, TimeSpan.FromSeconds(60), ct);

        Response.Headers["X-Cache-Source"] = "SQL Server";
        return Ok(new { source = "SQL Server", count = list.Count, data = list });
    }

    /// <summary>Belirtilen park yerinde şu an duran aracın aktif oturumunu getirir.</summary>
    [HttpGet("spot/{spotId:int}/current")]
    public async Task<ActionResult<ParkingSessionGetDto>> GetCurrentInSpot(int spotId, CancellationToken ct)
    {
        if (spotId <= 0)
            return BadRequest("Geçerli bir park yeri ID girin.");

        var session = await _context.ParkingSessions
            .AsNoTracking()
            .Where(s => s.ParkingSpotId == spotId && s.ExitTime == null)
            .Select(ToDto)
            .FirstOrDefaultAsync(ct);

        if (session is null)
            return NotFound("Bu park yerinde araç yok.");

        _feeCalculator.ApplyFee(session);
        return Ok(session);
    }

    /// <summary>Araç girişi yapar; SQL Transaction ve atomik kilit ile seçili veya ilk boş park yerini atar.</summary>
    [HttpPost("check-in")]
    public async Task<IActionResult> CheckIn(ParkingSessionInsertDto dto, CancellationToken ct)
    {
        var plate = Plate.Normalize(dto.PlateNumber);
        if (plate.Length == 0)
            return BadRequest("Plaka zorunludur.");

        if (!await _context.ParkingZones.AsNoTracking().AnyAsync(z => z.Id == dto.ParkingZoneId, ct))
            return BadRequest("Geçerli bir kat/bölge bulunamadı.");

        int sessionId;

        await using (var tx = await _context.Database.BeginTransactionAsync(ct))
        {
            var existingVehicleId = await _context.Vehicles
                .AsNoTracking()
                .IgnoreQueryFilters()
                .Where(v => v.PlateNumber == plate)
                .Select(v => (int?)v.Id)
                .FirstOrDefaultAsync(ct);

            int vehicleId;
            if (existingVehicleId is null)
            {
                var newVehicle = new Vehicle { PlateNumber = plate, IsActive = true };
                _context.Vehicles.Add(newVehicle);
                try
                {
                    await _context.SaveChangesAsync(ct);
                }
                catch (DbUpdateException)
                {
                    return Conflict("Bu araç için eşzamanlı bir işlem yapılıyor. Tekrar deneyin.");
                }

                vehicleId = newVehicle.Id;
            }
            else
            {
                vehicleId = existingVehicleId.Value;

                // Aynı araç için eşzamanlı check-in isteklerini satır kilidiyle sıraya al
                await _context.Vehicles
                    .IgnoreQueryFilters()
                    .Where(v => v.Id == vehicleId)
                    .ExecuteUpdateAsync(v => v.SetProperty(x => x.IsActive, true), ct);

                if (await _context.ParkingSessions.AnyAsync(s => s.VehicleId == vehicleId && s.ExitTime == null, ct))
                    return Conflict("Bu araç zaten otoparkta.");
            }

            var spotsQuery = _context.ParkingSpots
                .AsNoTracking()
                .Where(s => s.ParkingZoneId == dto.ParkingZoneId);

            var spot = dto.ParkingSpotId is null
                ? await spotsQuery
                    .Where(s => !s.IsOccupied)
                    .OrderBy(s => s.Id)
                    .Select(s => new { s.Id, s.ParkingZoneId, s.IsOccupied })
                    .FirstOrDefaultAsync(ct)
                : await spotsQuery
                    .Where(s => s.Id == dto.ParkingSpotId)
                    .Select(s => new { s.Id, s.ParkingZoneId, s.IsOccupied })
                    .FirstOrDefaultAsync(ct);

            if (spot is null)
                return dto.ParkingSpotId is null
                    ? Conflict("Bu bölgede boş park yeri kalmadı.")
                    : BadRequest("Seçilen park yeri bu bölgede yok.");

            if (spot.IsOccupied)
                return Conflict("Seçilen park yeri dolu.");

            // Atomik olarak park yerini dolu işaretle
            var claimed = await _context.ParkingSpots
                .Where(s => s.Id == spot.Id && !s.IsOccupied)
                .ExecuteUpdateAsync(s => s.SetProperty(x => x.IsOccupied, true), ct);

            if (claimed == 0)
                return Conflict("Park yeri az önce alındı. Tekrar deneyin.");

            var session = new ParkingSession
            {
                VehicleId = vehicleId,
                ParkingZoneId = spot.ParkingZoneId,
                ParkingSpotId = spot.Id,
                EntryTime = DateTime.UtcNow
            };
            _context.ParkingSessions.Add(session);

            try
            {
                await _context.SaveChangesAsync(ct);
            }
            catch (DbUpdateException)
            {
                return Conflict("Kayıt yapılamadı, park yeri az önce alınmış olabilir. Tekrar deneyin.");
            }

            await tx.CommitAsync(ct);
            sessionId = session.Id;
        }

        await _cache.InvalidateParkingCachesAsync(ct);
        var result = await _context.ParkingSessions
            .AsNoTracking()
            .IgnoreQueryFilters()
            .Where(s => s.Id == sessionId)
            .Select(ToDto)
            .FirstAsync(ct);

        _feeCalculator.ApplyFee(result);
        return Ok(result);
    }

    /// <summary>Özel PUT: Plaka ile araç çıkışı yapar, park yerini atomik boşaltır, süre ve ücreti hesaplar.</summary>
    [HttpPut("check-out")]
    public async Task<IActionResult> CheckOutByPlate(CheckOutDto dto, CancellationToken ct)
    {
        var plate = Plate.Normalize(dto.PlateNumber);
        if (plate.Length == 0)
            return BadRequest("Plaka zorunludur.");

        var session = await _context.ParkingSessions
            .AsNoTracking()
            .Where(s => s.Vehicle.PlateNumber == plate && s.ExitTime == null)
            .Select(s => new { s.Id, s.ParkingSpotId })
            .FirstOrDefaultAsync(ct);

        if (session is null)
            return NotFound("Bu plakaya ait aktif park kaydı yok.");

        return await CompleteCheckOutAsync(session.Id, session.ParkingSpotId, ct);
    }

    /// <summary>Özel PUT: Oturum ID ile araç çıkışı yapar, park yerini atomik boşaltır, süre ve ücreti hesaplar.</summary>
    [HttpPut("{id:int}/check-out")]
    public async Task<IActionResult> CheckOutById(int id, CancellationToken ct)
    {
        var session = await _context.ParkingSessions
            .AsNoTracking()
            .Where(s => s.Id == id && s.ExitTime == null)
            .Select(s => new { s.Id, s.ParkingSpotId })
            .FirstOrDefaultAsync(ct);

        if (session is null)
            return NotFound("Aktif park kaydı bulunamadı.");

        return await CompleteCheckOutAsync(session.Id, session.ParkingSpotId, ct);
    }

    /// <summary>Özel PUT: İçerideki aracı atomik olarak başka bir boş park yerine taşır.</summary>
    [Authorize(Roles = "Admin")]
    [HttpPut("{id:int}")]
    public async Task<IActionResult> MoveVehicle(int id, ParkingSessionUpdateDto dto, CancellationToken ct)
    {
        int previousSpotId;
        string previousSpotCode;

        await using (var tx = await _context.Database.BeginTransactionAsync(ct))
        {
            var session = await _context.ParkingSessions
                .AsNoTracking()
                .Where(s => s.Id == id && s.ExitTime == null)
                .Select(s => new { s.Id, s.ParkingSpotId, SpotCode = s.ParkingSpot.SpotCode })
                .FirstOrDefaultAsync(ct);

            if (session is null)
                return NotFound("Aktif park kaydı bulunamadı.");

            if (session.ParkingSpotId == dto.ParkingSpotId)
                return BadRequest("Araç zaten bu park yerinde.");

            var newSpot = await _context.ParkingSpots
                .AsNoTracking()
                .Where(s => s.Id == dto.ParkingSpotId && s.ParkingZone!.IsActive)
                .Select(s => new { s.Id, s.ParkingZoneId, s.IsOccupied })
                .FirstOrDefaultAsync(ct);

            if (newSpot is null)
                return BadRequest("Park yeri bulunamadı.");
            if (newSpot.IsOccupied)
                return Conflict("Seçilen park yeri dolu.");

            var claimed = await _context.ParkingSpots
                .Where(p => p.Id == newSpot.Id && !p.IsOccupied)
                .ExecuteUpdateAsync(p => p.SetProperty(x => x.IsOccupied, true), ct);

            if (claimed == 0)
                return Conflict("Park yeri az önce alınmış. Başka yer seçin.");

            try
            {
                var moved = await _context.ParkingSessions
                    .Where(s => s.Id == session.Id && s.ExitTime == null && s.ParkingSpotId == session.ParkingSpotId)
                    .ExecuteUpdateAsync(s => s
                        .SetProperty(x => x.ParkingSpotId, newSpot.Id)
                        .SetProperty(x => x.ParkingZoneId, newSpot.ParkingZoneId), ct);

                if (moved == 0)
                    return Conflict("Aktif park kaydı değişmiş veya kapatılmış. Tekrar deneyin.");
            }
            catch (SqlException ex) when (ex.Number is 2601 or 2627)
            {
                return Conflict("Park yeri az önce alınmış. Başka yer seçin.");
            }

            await _context.ParkingSpots
                .IgnoreQueryFilters()
                .Where(p => p.Id == session.ParkingSpotId)
                .ExecuteUpdateAsync(p => p.SetProperty(x => x.IsOccupied, false), ct);

            await tx.CommitAsync(ct);
            previousSpotId = session.ParkingSpotId;
            previousSpotCode = session.SpotCode;
        }

        await _cache.InvalidateParkingCachesAsync(ct);
        var updated = await _context.ParkingSessions
            .AsNoTracking()
            .IgnoreQueryFilters()
            .Where(s => s.Id == id)
            .Select(ToDto)
            .FirstAsync(ct);

        _feeCalculator.ApplyFee(updated);
        return Ok(new
        {
            message = $"Araç '{previousSpotCode}' -> '{updated.SpotCode}' park yerine taşındı.",
            previousSpotId,
            previousSpotCode,
            data = updated
        });
    }

    /// <summary>Park kaydını Soft Delete ile pasifleştirir; kayıt açıksa park yerini de atomik olarak boşaltır.</summary>
    [Authorize(Roles = "Admin")]
    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Delete(int id, CancellationToken ct)
    {
        await using (var tx = await _context.Database.BeginTransactionAsync(ct))
        {
            var session = await _context.ParkingSessions
                .AsNoTracking()
                .IgnoreQueryFilters()
                .Where(s => s.Id == id && s.IsActive)
                .Select(s => new { s.Id, s.ParkingSpotId, s.ExitTime })
                .FirstOrDefaultAsync(ct);

            if (session is null)
                return NotFound("Park kaydı bulunamadı.");

            // Açık kayıt silinirse atomik olarak kapatılır ve park yeri boşaltılır
            var exitTime = DateTime.UtcNow;
            var closedOpen = await _context.ParkingSessions
                .IgnoreQueryFilters()
                .Where(s => s.Id == id && s.IsActive && s.ExitTime == null)
                .ExecuteUpdateAsync(s => s
                    .SetProperty(x => x.ExitTime, exitTime)
                    .SetProperty(x => x.IsActive, false), ct);

            if (closedOpen > 0)
            {
                await _context.ParkingSpots
                    .IgnoreQueryFilters()
                    .Where(p => p.Id == session.ParkingSpotId)
                    .ExecuteUpdateAsync(p => p.SetProperty(x => x.IsOccupied, false), ct);
            }
            else
            {
                var deleted = await _context.ParkingSessions
                    .IgnoreQueryFilters()
                    .Where(s => s.Id == id && s.IsActive)
                    .ExecuteUpdateAsync(s => s.SetProperty(x => x.IsActive, false), ct);

                if (deleted == 0)
                    return NotFound("Park kaydı bulunamadı.");
            }

            await tx.CommitAsync(ct);
        }

        await _cache.InvalidateParkingCachesAsync(ct);
        return Ok(new { message = "Park kaydı silindi (Soft Delete)." });
    }

    private async Task<IActionResult> CompleteCheckOutAsync(int sessionId, int parkingSpotId, CancellationToken ct)
    {
        await using (var tx = await _context.Database.BeginTransactionAsync(ct))
        {
            var exitTime = DateTime.UtcNow;
            var closed = await _context.ParkingSessions
                .Where(s => s.Id == sessionId && s.ExitTime == null)
                .ExecuteUpdateAsync(s => s.SetProperty(x => x.ExitTime, exitTime), ct);

            if (closed == 0)
                return Conflict("Bu aracın çıkışı zaten yapılmış.");

            await _context.ParkingSpots
                .IgnoreQueryFilters()
                .Where(p => p.Id == parkingSpotId)
                .ExecuteUpdateAsync(p => p.SetProperty(x => x.IsOccupied, false), ct);

            await tx.CommitAsync(ct);
        }

        await _cache.InvalidateParkingCachesAsync(ct);
        var closedDto = await _context.ParkingSessions
            .AsNoTracking()
            .IgnoreQueryFilters()
            .Where(s => s.Id == sessionId)
            .Select(ToDto)
            .FirstAsync(ct);

        _feeCalculator.ApplyFee(closedDto);
        return Ok(new
        {
            message = closedDto.HasActiveSubscription
                ? "Araç çıkışı tamamlandı (Aktif abonelik: ücretsiz)."
                : $"Araç çıkışı tamamlandı (Tahmini ücret: {closedDto.EstimatedFee:0.##} TL).",
            data = closedDto
        });
    }
}
