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
[Authorize]
public class ParkingSessionsController : ControllerBase
{
    private readonly AppDbContext _context;
    private readonly IDistributedCache _cache;

    public ParkingSessionsController(AppDbContext context, IDistributedCache cache)
    {
        _context = context;
        _cache = cache;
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
        ExitTime = s.ExitTime
    };

    // Tüm giriş-çıkış geçmişi (silinmiş araç/yer olsa da görünür)
    [HttpGet]
    public async Task<ActionResult<List<ParkingSessionGetDto>>> GetAll()
    {
        return Ok(await _context.ParkingSessions
            .IgnoreQueryFilters()
            .Where(s => s.IsActive)
            .OrderByDescending(s => s.EntryTime)
            .Select(ToDto)
            .ToListAsync());
    }

    // Şu an içerideki araçlar (Redis)
    [HttpGet("active")]
    public async Task<IActionResult> GetActive()
    {
        var cached = await _cache.GetStringAsync(CacheKeys.ActiveSessions);
        if (cached is not null)
        {
            var cachedList = JsonSerializer.Deserialize<List<ParkingSessionGetDto>>(cached);
            return Ok(new { source = "Redis Cache", data = cachedList });
        }

        var list = await _context.ParkingSessions
            .Where(s => s.ExitTime == null)
            .OrderByDescending(s => s.EntryTime)
            .Select(ToDto)
            .ToListAsync();

        await _cache.SetStringAsync(
            CacheKeys.ActiveSessions,
            JsonSerializer.Serialize(list),
            new DistributedCacheEntryOptions { AbsoluteExpirationRelativeToNow = TimeSpan.FromSeconds(60) });

        return Ok(new { source = "SQL Server", data = list });
    }

    [HttpGet("spot/{spotId:int}/current")]
    public async Task<ActionResult<ParkingSessionGetDto>> GetCurrentInSpot(int spotId)
    {
        var session = await _context.ParkingSessions
            .Where(s => s.ParkingSpotId == spotId && s.ExitTime == null)
            .Select(ToDto)
            .FirstOrDefaultAsync();

        if (session is null)
            return NotFound("Bu park yerinde araç yok.");
        return Ok(session);
    }

    // Araç girişi
    [HttpPost("check-in")]
    public async Task<IActionResult> CheckIn(ParkingSessionInsertDto dto)
    {
        var plate = Plate.Normalize(dto.PlateNumber);
        if (plate.Length == 0)
            return BadRequest("Plaka zorunludur.");

        if (!await _context.ParkingZones.AnyAsync(z => z.Id == dto.ParkingZoneId))
            return BadRequest("Geçerli bir kat/bölge bulunamadı.");

        var spots = _context.ParkingSpots.Where(s => s.ParkingZoneId == dto.ParkingZoneId);
        var spot = dto.ParkingSpotId is null
            ? await spots.Where(s => !s.IsOccupied).OrderBy(s => s.Id).FirstOrDefaultAsync()
            : await spots.FirstOrDefaultAsync(s => s.Id == dto.ParkingSpotId);

        if (spot is null)
            return dto.ParkingSpotId is null
                ? Conflict("Bu bölgede boş park yeri kalmadı.")
                : BadRequest("Seçilen park yeri bu bölgede yok.");

        if (spot.IsOccupied)
            return Conflict("Seçilen park yeri dolu.");

        var vehicle = await _context.Vehicles.IgnoreQueryFilters().FirstOrDefaultAsync(v => v.PlateNumber == plate);
        if (vehicle is null)
        {
            vehicle = new Vehicle { PlateNumber = plate };
            _context.Vehicles.Add(vehicle);
        }
        else if (await _context.ParkingSessions.AnyAsync(s => s.VehicleId == vehicle.Id && s.ExitTime == null))
        {
            return Conflict("Bu araç zaten otoparkta.");
        }

        vehicle.IsActive = true;
        spot.IsOccupied = true;

        var session = new ParkingSession
        {
            Vehicle = vehicle,
            ParkingZoneId = spot.ParkingZoneId,
            ParkingSpotId = spot.Id,
            EntryTime = DateTime.UtcNow
        };
        _context.ParkingSessions.Add(session);

        try
        {
            // Araç, yer ve oturum tek seferde (tek transaction) kaydedilir
            await _context.SaveChangesAsync();
        }
        catch (DbUpdateException)
        {
            return Conflict("Kayıt yapılamadı, park yeri az önce alınmış olabilir. Tekrar deneyin.");
        }

        await ClearCache();
        return Ok(await _context.ParkingSessions.Where(s => s.Id == session.Id).Select(ToDto).FirstAsync());
    }

    // Araç çıkışı: park yerini boş yapar
    [HttpPut("check-out")]
    public async Task<IActionResult> CheckOut(CheckOutDto dto)
    {
        var plate = Plate.Normalize(dto.PlateNumber);
        var session = await _context.ParkingSessions
            .Include(s => s.ParkingSpot)
            .FirstOrDefaultAsync(s => s.Vehicle.PlateNumber == plate && s.ExitTime == null);

        if (session is null)
            return NotFound("Bu plakaya ait aktif park kaydı yok.");

        session.ExitTime = DateTime.UtcNow;
        session.ParkingSpot.IsOccupied = false;
        await _context.SaveChangesAsync();
        await ClearCache();

        return Ok(await _context.ParkingSessions.Where(s => s.Id == session.Id).Select(ToDto).FirstAsync());
    }

    // İçerideki aracı başka bir park yerine taşıma
    [Authorize(Roles = "Admin")]
    [HttpPut("{id:int}")]
    public async Task<IActionResult> Update(int id, ParkingSessionUpdateDto dto)
    {
        var session = await _context.ParkingSessions
            .Include(s => s.ParkingSpot)
            .FirstOrDefaultAsync(s => s.Id == id && s.ExitTime == null);
        if (session is null)
            return NotFound("Aktif park kaydı bulunamadı.");

        var newSpot = await _context.ParkingSpots.FirstOrDefaultAsync(s => s.Id == dto.ParkingSpotId);
        if (newSpot is null)
            return BadRequest("Park yeri bulunamadı.");
        if (newSpot.IsOccupied)
            return Conflict("Seçilen park yeri dolu.");

        session.ParkingSpot.IsOccupied = false;
        newSpot.IsOccupied = true;
        session.ParkingSpotId = newSpot.Id;
        session.ParkingSpot = newSpot;
        session.ParkingZoneId = newSpot.ParkingZoneId;

        try
        {
            await _context.SaveChangesAsync();
        }
        catch (DbUpdateException)
        {
            return Conflict("Park yeri az önce alınmış. Başka yer seçin.");
        }

        await ClearCache();
        return Ok("Araç yeni park yerine alındı.");
    }

    [Authorize(Roles = "Admin")]
    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Delete(int id)
    {
        var session = await _context.ParkingSessions
            .IgnoreQueryFilters()
            .Include(s => s.ParkingSpot)
            .FirstOrDefaultAsync(s => s.Id == id && s.IsActive);
        if (session is null)
            return NotFound("Park kaydı bulunamadı.");

        // Açık kayıt silinirse yer boşaltılır ve kayıt kapatılır
        if (session.ExitTime is null)
        {
            session.ExitTime = DateTime.UtcNow;
            session.ParkingSpot.IsOccupied = false;
        }

        session.IsActive = false; // Soft delete
        await _context.SaveChangesAsync();
        await ClearCache();
        return Ok("Park kaydı silindi.");
    }

    private async Task ClearCache()
    {
        await _cache.RemoveAsync(CacheKeys.AvailableSpots);
        await _cache.RemoveAsync(CacheKeys.ActiveSessions);
    }
}