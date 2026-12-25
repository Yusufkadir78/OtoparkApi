using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Distributed;
using OtoparkApi.Data;
using OtoparkApi.Dtos;
using OtoparkApi.DTOs;
using OtoparkApi.Models;
using System.Text.Json;

namespace OtoparkApi.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize]
public class ParkingSpotsController : ControllerBase
{
    private const string CacheKey = "parking:available_spots";
    private const string ActiveSessionsCacheKey = "parking:active_sessions";

    private readonly AppDbContext _context;
    private readonly IDistributedCache _cache;

    public ParkingSpotsController(AppDbContext context, IDistributedCache cache)
    {
        _context = context;
        _cache = cache;
    }

    [HttpGet]
    public async Task<ActionResult<List<ParkingSpotGetDto>>> GetAll()
    {
        var spots = await _context.ParkingSpots
            .Include(s => s.ParkingZone)
            .OrderBy(s => s.Id)
            .Select(s => new ParkingSpotGetDto(
                s.Id,
                s.SpotCode,
                s.IsOccupied,
                s.ParkingZoneId,
                s.ParkingZone.ZoneName
            ))
            .ToListAsync();

        return Ok(spots);
    }

    [HttpGet("available")]
    public async Task<IActionResult> GetAvailable()
    {
        var cached = await _cache.GetStringAsync(CacheKey);
        if (cached is not null)
        {
            var cachedList = JsonSerializer.Deserialize<List<ParkingSpotGetDto>>(cached);
            return Ok(new { source = "Redis Cache", data = cachedList });
        }

        var available = await _context.ParkingSpots
            .Include(s => s.ParkingZone)
            .Where(s => !s.IsOccupied)
            .OrderBy(s => s.Id)
            .Select(s => new ParkingSpotGetDto(
                s.Id,
                s.SpotCode,
                s.IsOccupied,
                s.ParkingZoneId,
                s.ParkingZone.ZoneName
            ))
            .ToListAsync();

        await _cache.SetStringAsync(
            CacheKey,
            JsonSerializer.Serialize(available),
            new DistributedCacheEntryOptions { AbsoluteExpirationRelativeToNow = TimeSpan.FromSeconds(60) }
        );

        return Ok(new { source = "SQL Server", data = available });
    }

    [HttpPost]
    [Authorize(Roles = "Admin")]
    public async Task<ActionResult<ParkingSpotGetDto>> Create(ParkingSpotInsertDto dto)
    {
        var zone = await _context.ParkingZones.FirstOrDefaultAsync(z => z.Id == dto.ParkingZoneId);
        if (zone is null)
            return BadRequest("Geçerli bir otopark bölgesi bulunamadı.");

        var spot = new ParkingSpot
        {
            SpotCode = dto.SpotCode.Trim().ToUpperInvariant(),
            ParkingZoneId = dto.ParkingZoneId,
            IsOccupied = false,
            IsActive = true
        };

        _context.ParkingSpots.Add(spot);
        await _context.SaveChangesAsync();

        await _cache.RemoveAsync(CacheKey);
        await _cache.RemoveAsync(ActiveSessionsCacheKey);

        return Ok(new ParkingSpotGetDto(spot.Id, spot.SpotCode, spot.IsOccupied, zone.Id, zone.ZoneName));
    }

    [HttpPut("{id:int}/toggle-occupied")]
    [Authorize(Roles = "Admin")]
    public async Task<ActionResult<ParkingSpotGetDto>> ToggleOccupied(int id)
    {
        var spot = await _context.ParkingSpots
            .Include(s => s.ParkingZone)
            .FirstOrDefaultAsync(s => s.Id == id);

        if (spot is null)
            return NotFound("Park yeri bulunamadı.");

        spot.IsOccupied = !spot.IsOccupied;
        await _context.SaveChangesAsync();

        await _cache.RemoveAsync(CacheKey);
        await _cache.RemoveAsync(ActiveSessionsCacheKey);

        return Ok(new ParkingSpotGetDto(
            spot.Id,
            spot.SpotCode,
            spot.IsOccupied,
            spot.ParkingZoneId,
            spot.ParkingZone.ZoneName
        ));
    }

    [HttpDelete("{id:int}")]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> Delete(int id)
    {
        var spot = await _context.ParkingSpots.FirstOrDefaultAsync(s => s.Id == id);
        if (spot is null)
            return NotFound("Park yeri bulunamadı.");

        if (spot.IsOccupied)
            return Conflict("Dolu park yeri silinemez.");

        spot.IsActive = false;
        await _context.SaveChangesAsync();

        await _cache.RemoveAsync(CacheKey);
        await _cache.RemoveAsync(ActiveSessionsCacheKey);

        return NoContent();
    }
}

public class ParkingSpotGetDto
{
    public ParkingSpotGetDto(int id, string spotCode, bool isOccupied, int parkingZoneId, string zoneName)
    {
        Id = id;
        SpotCode = spotCode;
        IsOccupied = isOccupied;
        ParkingZoneId = parkingZoneId;
        ZoneName = zoneName;
    }

    public int Id { get; set; }
    public string SpotCode { get; set; } = string.Empty;
    public bool IsOccupied { get; set; }
    public int ParkingZoneId { get; set; }
    public string ZoneName { get; set; } = string.Empty;
}