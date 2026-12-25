using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Distributed;
using OtoparkApi.Data;
using OtoparkApi.DTOs;
using OtoparkApi.Models;

namespace OtoparkApi.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize]
public class ParkingSessionsController : ControllerBase
{
    private const string AvailableSpotsCacheKey = "parking:available_spots";
    private const string ActiveSessionsCacheKey = "parking:active_sessions";

    private readonly AppDbContext _context;
    private readonly IDistributedCache _cache;

    public ParkingSessionsController(AppDbContext context, IDistributedCache cache)
    {
        _context = context;
        _cache = cache;
    }

    private static string NormalizePlate(string plate) =>
        new string(plate.Where(c => !char.IsWhiteSpace(c)).ToArray()).ToUpperInvariant();

    [HttpPost("check-in")]
    public async Task<ActionResult<ActiveVehicleSessionDto>> CheckIn(CheckInRequestDto dto)
    {
        var plate = NormalizePlate(dto.PlateNumber);
        if (string.IsNullOrWhiteSpace(plate))
            return BadRequest("Plaka zorunludur.");

        await using var tx = await _context.Database.BeginTransactionAsync();

        var zoneExists = await _context.ParkingZones.AnyAsync(z => z.Id == dto.ParkingZoneId);
        if (!zoneExists)
            return BadRequest("Geçerli bir otopark bölgesi/kat bulunamadı.");

        var vehicle = await _context.Vehicles.FirstOrDefaultAsync(v => v.PlateNumber == plate);
        if (vehicle is null)
        {
            vehicle = new Vehicle { PlateNumber = plate, IsActive = true };
            _context.Vehicles.Add(vehicle);
            await _context.SaveChangesAsync();
        }

        var alreadyInside = await _context.ParkingSessions
            .AnyAsync(s => s.VehicleId == vehicle.Id && s.ExitTime == null);
        if (alreadyInside)
            return Conflict("Bu araç zaten otoparkta görünüyor.");

        ParkingSpot? spot;
        if (dto.ParkingSpotId.HasValue)
        {
            spot = await _context.ParkingSpots
                .Include(s => s.ParkingZone)
                .FirstOrDefaultAsync(s => s.Id == dto.ParkingSpotId.Value && s.ParkingZoneId == dto.ParkingZoneId);

            if (spot is null)
                return BadRequest("Seçilen spot bu bölgede bulunamadı.");

            if (spot.IsOccupied)
                return Conflict("Seçilen park yeri şu an dolu.");
        }
        else
        {
            spot = await _context.ParkingSpots
                .Include(s => s.ParkingZone)
                .Where(s => s.ParkingZoneId == dto.ParkingZoneId && !s.IsOccupied)
                .OrderBy(s => s.Id)
                .FirstOrDefaultAsync();

            if (spot is null)
                return Conflict("Bu bölgede boş park yeri kalmadı.");
        }

        spot.IsOccupied = true;

        var session = new ParkingSession
        {
            VehicleId = vehicle.Id,
            ParkingZoneId = spot.ParkingZoneId,
            ParkingSpotId = spot.Id,
            EntryTime = DateTime.UtcNow,
            ExitTime = null,
            IsActive = true
        };

        _context.ParkingSessions.Add(session);

        try
        {
            await _context.SaveChangesAsync();
            await tx.CommitAsync();
        }
        catch (DbUpdateException)
        {
            await tx.RollbackAsync();
            return Conflict("Bu park yeri az önce başka bir araç tarafından alındı.");
        }

        await _cache.RemoveAsync(AvailableSpotsCacheKey);
        await _cache.RemoveAsync(ActiveSessionsCacheKey);

        return Ok(new ActiveVehicleSessionDto(
            session.Id,
            vehicle.Id,
            vehicle.PlateNumber,
            spot.ParkingZoneId,
            spot.ParkingZone.ZoneName,
            spot.Id,
            spot.SpotCode,
            session.EntryTime
        ));
    }

    [HttpPost("check-out")]
    public async Task<IActionResult> CheckOut(CheckOutRequestDto dto)
    {
        var plate = NormalizePlate(dto.PlateNumber);
        if (string.IsNullOrWhiteSpace(plate))
            return BadRequest("Plaka zorunludur.");

        await using var tx = await _context.Database.BeginTransactionAsync();

        var session = await _context.ParkingSessions
            .Include(s => s.Vehicle)
            .Include(s => s.ParkingSpot)
            .FirstOrDefaultAsync(s => s.Vehicle.PlateNumber == plate && s.ExitTime == null);

        if (session is null)
            return NotFound("Bu plakaya ait aktif park kaydı bulunamadı.");

        session.ExitTime = DateTime.UtcNow;
        session.ParkingSpot.IsOccupied = false;

        await _context.SaveChangesAsync();
        await tx.CommitAsync();

        await _cache.RemoveAsync(AvailableSpotsCacheKey);
        await _cache.RemoveAsync(ActiveSessionsCacheKey);

        return Ok(new
        {
            message = "Çıkış yapıldı.",
            sessionId = session.Id,
            vehicleId = session.VehicleId,
            plateNumber = session.Vehicle.PlateNumber,
            spotCode = session.ParkingSpot.SpotCode,
            exitTime = session.ExitTime
        });
    }

    [HttpGet("active")]
    public async Task<IActionResult> GetActiveVehicles()
    {
        var cached = await _cache.GetStringAsync(ActiveSessionsCacheKey);
        if (cached is not null)
        {
            var cachedList = JsonSerializer.Deserialize<List<ActiveVehicleSessionDto>>(cached);
            return Ok(new { source = "Redis Cache", data = cachedList });
        }

        var activeList = await _context.ParkingSessions
            .Where(s => s.ExitTime == null)
            .OrderByDescending(s => s.EntryTime)
            .Select(s => new ActiveVehicleSessionDto(
                s.Id,
                s.VehicleId,
                s.Vehicle.PlateNumber,
                s.ParkingZoneId,
                s.ParkingZone.ZoneName,
                s.ParkingSpotId,
                s.ParkingSpot.SpotCode,
                s.EntryTime
            ))
            .ToListAsync();

        await _cache.SetStringAsync(
            ActiveSessionsCacheKey,
            JsonSerializer.Serialize(activeList),
            new DistributedCacheEntryOptions { AbsoluteExpirationRelativeToNow = TimeSpan.FromSeconds(60) }
        );

        return Ok(new { source = "SQL Server", data = activeList });
    }

    [HttpGet("spot/{spotId:int}/current")]
    public async Task<ActionResult<ActiveVehicleSessionDto>> GetCurrentVehicleInSpot(int spotId)
    {
        var session = await _context.ParkingSessions
            .Where(s => s.ParkingSpotId == spotId && s.ExitTime == null)
            .Select(s => new ActiveVehicleSessionDto(
                s.Id,
                s.VehicleId,
                s.Vehicle.PlateNumber,
                s.ParkingZoneId,
                s.ParkingZone.ZoneName,
                s.ParkingSpotId,
                s.ParkingSpot.SpotCode,
                s.EntryTime
            ))
            .FirstOrDefaultAsync();

        if (session is null)
            return NotFound("Bu spotta şu an aktif araç yok.");

        return Ok(session);
    }
}