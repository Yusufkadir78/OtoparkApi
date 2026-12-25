using System.Linq.Expressions;
using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Distributed;
using OtoparkApi.Data;
using OtoparkApi.Dtos;
using OtoparkApi.Models;

namespace OtoparkApi.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize(Roles = "Admin")]
public class ParkingSpotsController : ControllerBase
{
    private readonly AppDbContext _context;
    private readonly IDistributedCache _cache;

    public ParkingSpotsController(AppDbContext context, IDistributedCache cache)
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

    [AllowAnonymous]
    [HttpGet]
    public async Task<ActionResult<List<ParkingSpotGetDto>>> GetAll()
    {
        return Ok(await _context.ParkingSpots.OrderBy(s => s.Id).Select(ToDto).ToListAsync());
    }

    // Katlardaki anlık boş yerler (Redis). İstenirse ?zoneId=1 ile tek kat
    [AllowAnonymous]
    [HttpGet("available")]
    public async Task<IActionResult> GetAvailable([FromQuery] int? zoneId)
    {
        var source = "Redis Cache";
        List<ParkingSpotGetDto> spots;

        var cached = await _cache.GetStringAsync(CacheKeys.AvailableSpots);
        if (cached is not null)
        {
            spots = JsonSerializer.Deserialize<List<ParkingSpotGetDto>>(cached)!;
        }
        else
        {
            source = "SQL Server";
            spots = await _context.ParkingSpots
                .Where(s => !s.IsOccupied)
                .OrderBy(s => s.ParkingZoneId).ThenBy(s => s.Id)
                .Select(ToDto)
                .ToListAsync();

            await _cache.SetStringAsync(
                CacheKeys.AvailableSpots,
                JsonSerializer.Serialize(spots),
                new DistributedCacheEntryOptions { AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(5) });
        }

        if (zoneId is not null)
            spots = spots.Where(s => s.ParkingZoneId == zoneId).ToList();

        return Ok(new { source, data = spots });
    }

    [HttpPost]
    public async Task<ActionResult<ParkingSpotGetDto>> Create(ParkingSpotInsertDto dto)
    {
        var zone = await _context.ParkingZones.FirstOrDefaultAsync(z => z.Id == dto.ParkingZoneId);
        if (zone is null)
            return BadRequest("Geçerli bir kat/bölge bulunamadı.");

        var code = dto.SpotCode.Trim().ToUpperInvariant();
        if (await _context.ParkingSpots.AnyAsync(s => s.ParkingZoneId == zone.Id && s.SpotCode == code))
            return Conflict("Bu bölgede aynı kodlu park yeri var.");

        var spot = new ParkingSpot { SpotCode = code, ParkingZoneId = zone.Id };
        _context.ParkingSpots.Add(spot);
        await _context.SaveChangesAsync();
        await ClearCache();

        return Ok(new ParkingSpotGetDto
        {
            Id = spot.Id,
            SpotCode = spot.SpotCode,
            IsOccupied = spot.IsOccupied,
            ParkingZoneId = zone.Id,
            ZoneName = zone.ZoneName
        });
    }

    [HttpPut("{id:int}")]
    public async Task<IActionResult> Update(int id, ParkingSpotUpdateDto dto)
    {
        var spot = await _context.ParkingSpots.FirstOrDefaultAsync(s => s.Id == id);
        if (spot is null)
            return NotFound("Park yeri bulunamadı.");

        if (!await _context.ParkingZones.AnyAsync(z => z.Id == dto.ParkingZoneId))
            return BadRequest("Geçerli bir kat/bölge bulunamadı.");

        if (spot.IsOccupied && spot.ParkingZoneId != dto.ParkingZoneId)
            return Conflict("Dolu park yeri başka bölgeye taşınamaz.");

        var code = dto.SpotCode.Trim().ToUpperInvariant();
        if (await _context.ParkingSpots.AnyAsync(s => s.Id != id && s.ParkingZoneId == dto.ParkingZoneId && s.SpotCode == code))
            return Conflict("Bu bölgede aynı kodlu park yeri var.");

        spot.SpotCode = code;
        spot.ParkingZoneId = dto.ParkingZoneId;
        await _context.SaveChangesAsync();
        await ClearCache();
        return Ok("Park yeri güncellendi.");
    }

    // Özel işlem: park yerini dolu/boş yapma
    [HttpPut("{id:int}/toggle-occupied")]
    public async Task<IActionResult> ToggleOccupied(int id)
    {
        var spot = await _context.ParkingSpots.FirstOrDefaultAsync(s => s.Id == id);
        if (spot is null)
            return NotFound("Park yeri bulunamadı.");

        // Kayıtlı araç varken elle boşaltılırsa veriler tutarsız olur
        if (await _context.ParkingSessions.AnyAsync(s => s.ParkingSpotId == id && s.ExitTime == null))
            return Conflict("Bu yerde kayıtlı araç var. Çıkış için check-out kullanın.");

        spot.IsOccupied = !spot.IsOccupied;
        await _context.SaveChangesAsync();
        await ClearCache();
        return Ok(new { spot.Id, spot.SpotCode, spot.IsOccupied });
    }

    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Delete(int id)
    {
        var spot = await _context.ParkingSpots.FirstOrDefaultAsync(s => s.Id == id);
        if (spot is null)
            return NotFound("Park yeri bulunamadı.");

        if (spot.IsOccupied)
            return Conflict("Dolu park yeri silinemez.");

        spot.IsActive = false; // Soft delete
        await _context.SaveChangesAsync();
        await ClearCache();
        return Ok("Park yeri silindi (Soft Delete).");
    }

    private async Task ClearCache()
    {
        await _cache.RemoveAsync(CacheKeys.AvailableSpots);
        await _cache.RemoveAsync(CacheKeys.ActiveSessions);
    }
}