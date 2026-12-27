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
public class ParkingZonesController : ControllerBase
{
    private readonly AppDbContext _context;
    private readonly ICacheService _cache;

    public ParkingZonesController(AppDbContext context, ICacheService cache)
    {
        _context = context;
        _cache = cache;
    }

    private static readonly Expression<Func<ParkingZone, ParkingZoneGetDto>> ToDto = z => new ParkingZoneGetDto
    {
        Id = z.Id,
        ZoneName = z.ZoneName,
        TotalSpots = z.ParkingSpots.Count(),
        OccupiedSpots = z.ParkingSpots.Count(s => s.IsOccupied),
        AvailableSpots = z.ParkingSpots.Count(s => !s.IsOccupied)
    };

    /// <summary>Tüm aktif kat/bölgeleri toplam, dolu ve boş park yeri sayılarıyla listeler (Redis Cache).</summary>
    [AllowAnonymous]
    [HttpGet]
    public async Task<ActionResult<List<ParkingZoneGetDto>>> GetAll(CancellationToken ct)
    {
        var cached = await _cache.GetAsync<List<ParkingZoneGetDto>>(CacheKeys.Zones, ct);
        if (cached is not null)
        {
            Response.Headers["X-Cache-Source"] = "Redis Cache";
            return Ok(cached);
        }

        var zones = await _context.ParkingZones
            .AsNoTracking()
            .OrderBy(z => z.Id)
            .Select(ToDto)
            .ToListAsync(ct);

        await _cache.SetAsync(CacheKeys.Zones, zones, TimeSpan.FromMinutes(5), ct);
        Response.Headers["X-Cache-Source"] = "SQL Server";
        return Ok(zones);
    }

    /// <summary>Yeni otopark katı/bölgesi oluşturur ve önbelleği temizler.</summary>
    [HttpPost]
    public async Task<ActionResult<ParkingZoneGetDto>> Create(ParkingZoneInsertDto dto, CancellationToken ct)
    {
        var name = dto.ZoneName.Trim();
        if (name.Length == 0)
            return BadRequest("Kat/bölge adı boş olamaz.");

        if (await _context.ParkingZones.AnyAsync(z => z.ZoneName == name, ct))
            return Conflict("Bu isimde bir kat/bölge zaten var.");

        var zone = new ParkingZone { ZoneName = name };
        _context.ParkingZones.Add(zone);
        await _context.SaveChangesAsync(ct);
        await _cache.InvalidateParkingCachesAsync(ct);

        return Ok(new ParkingZoneGetDto
        {
            Id = zone.Id,
            ZoneName = zone.ZoneName,
            TotalSpots = 0,
            OccupiedSpots = 0,
            AvailableSpots = 0
        });
    }

    /// <summary>Kat/bölge adını günceller, önbelleği temizler ve güncel doluluk özetini döner.</summary>
    [HttpPut("{id:int}")]
    public async Task<IActionResult> Update(int id, ParkingZoneUpdateDto dto, CancellationToken ct)
    {
        var name = dto.ZoneName.Trim();
        if (name.Length == 0)
            return BadRequest("Kat/bölge adı boş olamaz.");

        var zone = await _context.ParkingZones.FirstOrDefaultAsync(z => z.Id == id, ct);
        if (zone is null)
            return NotFound("Kat/Bölge bulunamadı.");

        if (await _context.ParkingZones.AnyAsync(z => z.Id != id && z.ZoneName == name, ct))
            return Conflict("Bu isimde bir kat/bölge zaten var.");

        var previousName = zone.ZoneName;
        zone.ZoneName = name;
        await _context.SaveChangesAsync(ct);
        await _cache.InvalidateParkingCachesAsync(ct);

        var updated = await _context.ParkingZones
            .AsNoTracking()
            .Where(z => z.Id == id)
            .Select(ToDto)
            .FirstAsync(ct);

        return Ok(new
        {
            message = "Kat/bölge güncellendi.",
            previousName,
            data = updated
        });
    }

    /// <summary>Dolu yeri olmayan kat/bölgeyi ve bağlı park yerlerini Soft Delete ile pasifleştirir.</summary>
    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Delete(int id, CancellationToken ct)
    {
        var zone = await _context.ParkingZones
            .Include(z => z.ParkingSpots)
            .FirstOrDefaultAsync(z => z.Id == id, ct);
        if (zone is null)
            return NotFound("Kat/Bölge bulunamadı.");

        if (zone.ParkingSpots.Any(s => s.IsOccupied) ||
            await _context.ParkingSessions.AnyAsync(s => s.ParkingZoneId == id && s.ExitTime == null, ct))
            return Conflict("İçinde dolu park yeri veya aktif oturum olan bölge silinemez.");

        zone.IsActive = false; // Soft delete
        foreach (var spot in zone.ParkingSpots)
            spot.IsActive = false;

        await _context.SaveChangesAsync(ct);
        await _cache.InvalidateParkingCachesAsync(ct);
        return Ok(new { message = "Kat/bölge silindi (Soft Delete)." });
    }
}
