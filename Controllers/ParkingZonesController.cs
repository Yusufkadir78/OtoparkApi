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
public class ParkingZonesController : ControllerBase
{
    private readonly AppDbContext _context;
    private readonly IDistributedCache _cache;

    public ParkingZonesController(AppDbContext context, IDistributedCache cache)
    {
        _context = context;
        _cache = cache;
    }

    [AllowAnonymous]
    [HttpGet]
    public async Task<ActionResult<List<ParkingZoneGetDto>>> GetAll()
    {
        var zones = await _context.ParkingZones
            .OrderBy(z => z.Id)
            .Select(z => new ParkingZoneGetDto { Id = z.Id, ZoneName = z.ZoneName })
            .ToListAsync();
        return Ok(zones);
    }

    [HttpPost]
    public async Task<ActionResult<ParkingZoneGetDto>> Create(ParkingZoneInsertDto dto)
    {
        var zone = new ParkingZone { ZoneName = dto.ZoneName };
        _context.ParkingZones.Add(zone);
        await _context.SaveChangesAsync();
        await ClearCache();
        return Ok(new ParkingZoneGetDto { Id = zone.Id, ZoneName = zone.ZoneName });
    }

    [HttpPut("{id:int}")]
    public async Task<IActionResult> Update(int id, ParkingZoneUpdateDto dto)
    {
        var zone = await _context.ParkingZones.FirstOrDefaultAsync(z => z.Id == id);
        if (zone is null)
            return NotFound("Kat/Bölge bulunamadı.");

        zone.ZoneName = dto.ZoneName;
        await _context.SaveChangesAsync();
        await ClearCache();
        return Ok("Güncellendi.");
    }

    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Delete(int id)
    {
        var zone = await _context.ParkingZones
            .Include(z => z.ParkingSpots)
            .FirstOrDefaultAsync(z => z.Id == id);
        if (zone is null)
            return NotFound("Kat/Bölge bulunamadı.");

        if (zone.ParkingSpots.Any(s => s.IsOccupied))
            return Conflict("İçinde dolu park yeri olan bölge silinemez.");

        zone.IsActive = false; // Soft delete
        foreach (var spot in zone.ParkingSpots)
            spot.IsActive = false;

        await _context.SaveChangesAsync();
        await ClearCache();
        return Ok("Silindi (Soft Delete).");
    }

    private async Task ClearCache()
    {
        await _cache.RemoveAsync(CacheKeys.AvailableSpots);
        await _cache.RemoveAsync(CacheKeys.ActiveSessions);
    }
}