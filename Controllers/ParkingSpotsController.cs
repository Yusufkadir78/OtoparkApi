using System.Linq.Expressions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using OtoparkApi.Data;
using OtoparkApi.Dtos;
using OtoparkApi.Models;
using OtoparkApi.Services;

namespace OtoparkApi.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize(Roles = "Admin")]
public class ParkingSpotsController : ControllerBase
{
    private readonly AppDbContext _context;
    private readonly ICacheService _cache;

    public ParkingSpotsController(AppDbContext context, ICacheService cache)
    {
        _context = context;
        _cache = cache;
    }

    // Entity -> GetDto dönüşümü tek yerde
    private static readonly Expression<Func<ParkingSpot, ParkingSpotGetDto>> ToDto = s => new ParkingSpotGetDto
    {
        Id = s.Id,
        SpotCode = s.SpotCode,
        IsOccupied = s.IsOccupied,
        ParkingZoneId = s.ParkingZoneId,
        ZoneName = s.ParkingZone!.ZoneName
    };

    /// <summary>Tüm aktif park yerlerini (dolu ve boş) listeler.</summary>
    [AllowAnonymous]
    [HttpGet]
    public async Task<ActionResult<List<ParkingSpotGetDto>>> GetAll(CancellationToken ct)
    {
        return Ok(await _context.ParkingSpots
            .AsNoTracking()
            .OrderBy(s => s.Id)
            .Select(ToDto)
            .ToListAsync(ct));
    }

    /// <summary>Katlardaki anlık boş park yerlerini Redis önbelleğinden listeler (?zoneId= ile tek kat filtrelenebilir).</summary>
    [AllowAnonymous]
    [HttpGet("available")]
    public async Task<IActionResult> GetAvailable([FromQuery] int? zoneId, CancellationToken ct)
    {
        if (zoneId is <= 0)
            return BadRequest("Geçerli bir kat/bölge ID girin.");

        var source = "Redis Cache";
        var spots = await _cache.GetAsync<List<ParkingSpotGetDto>>(CacheKeys.AvailableSpots, ct);

        if (spots is null)
        {
            source = "SQL Server";
            spots = await _context.ParkingSpots
                .AsNoTracking()
                .Where(s => !s.IsOccupied && s.ParkingZone!.IsActive)
                .OrderBy(s => s.ParkingZoneId).ThenBy(s => s.Id)
                .Select(ToDto)
                .ToListAsync(ct);

            await _cache.SetAsync(CacheKeys.AvailableSpots, spots, TimeSpan.FromMinutes(5), ct);
        }

        if (zoneId is not null)
            spots = spots.Where(s => s.ParkingZoneId == zoneId).ToList();

        Response.Headers["X-Cache-Source"] = source;
        return Ok(new { source, count = spots.Count, data = spots });
    }

    /// <summary>Belirtilen kat/bölgeye yeni tekil park yeri ekler ve önbelleği temizler.</summary>
    [HttpPost]
    public async Task<ActionResult<ParkingSpotGetDto>> Create(ParkingSpotInsertDto dto, CancellationToken ct)
    {
        var code = dto.SpotCode.Trim().ToUpperInvariant();
        if (code.Length == 0)
            return BadRequest("Park yeri kodu boş olamaz.");

        var zone = await _context.ParkingZones.AsNoTracking().FirstOrDefaultAsync(z => z.Id == dto.ParkingZoneId, ct);
        if (zone is null)
            return BadRequest("Geçerli bir kat/bölge bulunamadı.");

        if (await _context.ParkingSpots.AnyAsync(s => s.ParkingZoneId == zone.Id && s.SpotCode == code, ct))
            return Conflict("Bu bölgede aynı kodlu park yeri var.");

        var spot = new ParkingSpot { SpotCode = code, ParkingZoneId = zone.Id };
        _context.ParkingSpots.Add(spot);
        await _context.SaveChangesAsync(ct);
        await _cache.InvalidateParkingCachesAsync(ct);

        return Ok(new ParkingSpotGetDto
        {
            Id = spot.Id,
            SpotCode = spot.SpotCode,
            IsOccupied = spot.IsOccupied,
            ParkingZoneId = zone.Id,
            ZoneName = zone.ZoneName
        });
    }

    /// <summary>Park yerinin kodunu ve bağlı olduğu katı günceller; dolu yeri başka kata taşımayı engeller.</summary>
    [HttpPut("{id:int}")]
    public async Task<IActionResult> Update(int id, ParkingSpotUpdateDto dto, CancellationToken ct)
    {
        var code = dto.SpotCode.Trim().ToUpperInvariant();
        if (code.Length == 0)
            return BadRequest("Park yeri kodu boş olamaz.");

        var spot = await _context.ParkingSpots.FirstOrDefaultAsync(s => s.Id == id, ct);
        if (spot is null)
            return NotFound("Park yeri bulunamadı.");

        if (!await _context.ParkingZones.AnyAsync(z => z.Id == dto.ParkingZoneId, ct))
            return BadRequest("Geçerli bir kat/bölge bulunamadı.");

        if (spot.ParkingZoneId != dto.ParkingZoneId &&
            (spot.IsOccupied || await _context.ParkingSessions.AnyAsync(s => s.ParkingSpotId == id && s.ExitTime == null, ct)))
            return Conflict("Dolu park yeri başka bölgeye taşınamaz.");

        if (await _context.ParkingSpots.AnyAsync(s => s.Id != id && s.ParkingZoneId == dto.ParkingZoneId && s.SpotCode == code, ct))
            return Conflict("Bu bölgede aynı kodlu park yeri var.");

        spot.SpotCode = code;
        spot.ParkingZoneId = dto.ParkingZoneId;
        await _context.SaveChangesAsync(ct);
        await _cache.InvalidateParkingCachesAsync(ct);

        var updated = await _context.ParkingSpots
            .AsNoTracking()
            .Where(s => s.Id == id)
            .Select(ToDto)
            .FirstAsync(ct);

        return Ok(new { message = "Park yeri güncellendi.", data = updated });
    }

    /// <summary>Özel PUT (Idempotent): Park yerini açıkça dolu (true) veya boş (false) olarak işaretler.</summary>
    [HttpPut("{id:int}/status")]
    public async Task<IActionResult> SetOccupiedStatus(int id, ParkingSpotStatusUpdateDto dto, CancellationToken ct)
    {
        var spot = await _context.ParkingSpots.FirstOrDefaultAsync(s => s.Id == id, ct);
        if (spot is null)
            return NotFound("Park yeri bulunamadı.");

        if (await _context.ParkingSessions.AnyAsync(s => s.ParkingSpotId == id && s.ExitTime == null, ct))
            return Conflict("Bu yerde kayıtlı araç var. Durumu değiştirmek için check-out kullanın.");

        var previous = spot.IsOccupied;
        if (previous != dto.IsOccupied)
        {
            spot.IsOccupied = dto.IsOccupied;
            await _context.SaveChangesAsync(ct);
            await _cache.InvalidateParkingCachesAsync(ct);
        }

        var updated = await _context.ParkingSpots
            .AsNoTracking()
            .Where(s => s.Id == id)
            .Select(ToDto)
            .FirstAsync(ct);

        return Ok(new
        {
            message = updated.IsOccupied ? "Park yeri dolu olarak işaretlendi." : "Park yeri boş olarak işaretlendi.",
            previousIsOccupied = previous,
            data = updated
        });
    }

    /// <summary>Özel PUT: Park yerinin dolu/boş durumunu tersine çevirir (aktif araç varsa engellenir).</summary>
    [HttpPut("{id:int}/toggle-occupied")]
    public async Task<IActionResult> ToggleOccupied(int id, CancellationToken ct)
    {
        var spot = await _context.ParkingSpots.FirstOrDefaultAsync(s => s.Id == id, ct);
        if (spot is null)
            return NotFound("Park yeri bulunamadı.");

        // Kayıtlı araç varken elle boşaltılırsa veriler tutarsız olur
        if (await _context.ParkingSessions.AnyAsync(s => s.ParkingSpotId == id && s.ExitTime == null, ct))
            return Conflict("Bu yerde kayıtlı araç var. Çıkış için check-out kullanın.");

        var previous = spot.IsOccupied;
        spot.IsOccupied = !spot.IsOccupied;
        await _context.SaveChangesAsync(ct);
        await _cache.InvalidateParkingCachesAsync(ct);

        var updated = await _context.ParkingSpots
            .AsNoTracking()
            .Where(s => s.Id == id)
            .Select(ToDto)
            .FirstAsync(ct);

        return Ok(new
        {
            message = updated.IsOccupied ? "Park yeri dolu yapıldı." : "Park yeri boş yapıldı.",
            previousIsOccupied = previous,
            data = updated
        });
    }

    /// <summary>Boş park yerini Soft Delete ile pasifleştirir ve önbelleği temizler.</summary>
    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Delete(int id, CancellationToken ct)
    {
        var spot = await _context.ParkingSpots.FirstOrDefaultAsync(s => s.Id == id, ct);
        if (spot is null)
            return NotFound("Park yeri bulunamadı.");

        if (spot.IsOccupied || await _context.ParkingSessions.AnyAsync(s => s.ParkingSpotId == id && s.ExitTime == null, ct))
            return Conflict("Dolu park yeri silinemez.");

        spot.IsActive = false; // Soft delete
        await _context.SaveChangesAsync(ct);
        await _cache.InvalidateParkingCachesAsync(ct);
        return Ok(new { message = "Park yeri silindi (Soft Delete)." });
    }
}
