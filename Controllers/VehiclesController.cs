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
[Authorize]
public class VehiclesController : ControllerBase
{
    private readonly AppDbContext _context;
    private readonly ICacheService _cache;

    public VehiclesController(AppDbContext context, ICacheService cache)
    {
        _context = context;
        _cache = cache;
    }

    private static readonly Expression<Func<Vehicle, VehicleGetDto>> ToDto = v => new VehicleGetDto
    {
        Id = v.Id,
        PlateNumber = v.PlateNumber,
        BrandModel = v.BrandModel,
        OwnerUserId = v.OwnerUserId,
        OwnerUserName = v.OwnerUser != null ? v.OwnerUser.Name : null,
        HasActiveSubscription = v.Subscriptions.Any(sub => sub.IsActive && sub.EndDate >= DateTime.UtcNow),
        IsCurrentlyParked = v.Sessions.Any(s => s.ExitTime == null),
        ActiveSpotId = v.Sessions.Where(s => s.ExitTime == null).Select(s => (int?)s.ParkingSpotId).FirstOrDefault(),
        ActiveSpotCode = v.Sessions.Where(s => s.ExitTime == null).Select(s => s.ParkingSpot.SpotCode).FirstOrDefault()
    };

    /// <summary>Tüm aktif araçları sahiplik, abonelik ve anlık park durumlarıyla listeler.</summary>
    [HttpGet]
    public async Task<ActionResult<List<VehicleGetDto>>> GetAll(CancellationToken ct)
    {
        return Ok(await _context.Vehicles
            .AsNoTracking()
            .OrderBy(v => v.Id)
            .Select(ToDto)
            .ToListAsync(ct));
    }

    /// <summary>Normalize edilmiş plaka ile tekil araç bilgisini getirir.</summary>
    [HttpGet("by-plate/{plate}")]
    public async Task<ActionResult<VehicleGetDto>> GetByPlate(string plate, CancellationToken ct)
    {
        var normalized = Plate.Normalize(plate);
        if (normalized.Length == 0)
            return BadRequest("Plaka boş olamaz.");

        var vehicle = await _context.Vehicles
            .AsNoTracking()
            .Where(v => v.PlateNumber == normalized)
            .Select(ToDto)
            .FirstOrDefaultAsync(ct);

        if (vehicle is null)
            return NotFound("Araç bulunamadı.");
        return Ok(vehicle);
    }

    /// <summary>Yeni araç kaydeder (önceden soft-delete edilmiş plaka varsa tekrar aktif eder).</summary>
    [HttpPost]
    public async Task<IActionResult> Create(VehicleInsertDto dto, CancellationToken ct)
    {
        var plate = Plate.Normalize(dto.PlateNumber);
        if (plate.Length == 0)
            return BadRequest("Plaka boş olamaz.");

        if (dto.OwnerUserId is not null && !await _context.Users.AnyAsync(u => u.Id == dto.OwnerUserId, ct))
            return BadRequest("Araç sahibi bulunamadı.");

        // Silinmiş araç da aranır: plaka veritabanında benzersiz
        var vehicle = await _context.Vehicles.IgnoreQueryFilters().FirstOrDefaultAsync(v => v.PlateNumber == plate, ct);
        if (vehicle is { IsActive: true })
            return Conflict("Bu plaka zaten kayıtlı.");

        if (vehicle is null)
        {
            vehicle = new Vehicle { PlateNumber = plate };
            _context.Vehicles.Add(vehicle);
        }

        vehicle.BrandModel = string.IsNullOrWhiteSpace(dto.BrandModel) ? null : dto.BrandModel.Trim();
        vehicle.OwnerUserId = dto.OwnerUserId;
        vehicle.IsActive = true;

        try
        {
            await _context.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            return Conflict("Bu plaka zaten kayıtlı.");
        }

        return Ok(await _context.Vehicles.AsNoTracking().Where(v => v.Id == vehicle.Id).Select(ToDto).FirstAsync(ct));
    }

    /// <summary>Araç plakasını, marka/modelini ve sahibini günceller; ilgili önbellekleri temizler.</summary>
    [Authorize(Roles = "Admin")]
    [HttpPut("{id:int}")]
    public async Task<IActionResult> Update(int id, VehicleUpdateDto dto, CancellationToken ct)
    {
        var vehicle = await _context.Vehicles.FirstOrDefaultAsync(v => v.Id == id, ct);
        if (vehicle is null)
            return NotFound("Araç bulunamadı.");

        var plate = Plate.Normalize(dto.PlateNumber);
        if (plate.Length == 0)
            return BadRequest("Plaka boş olamaz.");

        if (await _context.Vehicles.IgnoreQueryFilters().AnyAsync(v => v.Id != id && v.PlateNumber == plate, ct))
            return Conflict("Bu plaka başka bir araçta kayıtlı.");

        if (dto.OwnerUserId is not null && !await _context.Users.AnyAsync(u => u.Id == dto.OwnerUserId, ct))
            return BadRequest("Araç sahibi bulunamadı.");

        vehicle.PlateNumber = plate;
        vehicle.BrandModel = string.IsNullOrWhiteSpace(dto.BrandModel) ? null : dto.BrandModel.Trim();
        vehicle.OwnerUserId = dto.OwnerUserId;

        try
        {
            await _context.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            return Conflict("Bu plaka başka bir araçta kayıtlı.");
        }

        await _cache.InvalidateParkingCachesAsync(ct);

        var updated = await _context.Vehicles
            .AsNoTracking()
            .Where(v => v.Id == id)
            .Select(ToDto)
            .FirstAsync(ct);

        return Ok(new { message = "Araç güncellendi.", data = updated });
    }

    /// <summary>Özel PUT: Aracın sahibini (OwnerUserId) atar, değiştirir veya kaldırır.</summary>
    [Authorize(Roles = "Admin")]
    [HttpPut("{id:int}/owner")]
    public async Task<IActionResult> ChangeOwner(int id, VehicleOwnerUpdateDto dto, CancellationToken ct)
    {
        var vehicle = await _context.Vehicles.FirstOrDefaultAsync(v => v.Id == id, ct);
        if (vehicle is null)
            return NotFound("Araç bulunamadı.");

        if (dto.OwnerUserId is not null && !await _context.Users.AnyAsync(u => u.Id == dto.OwnerUserId, ct))
            return BadRequest("Araç sahibi bulunamadı.");

        var previousOwnerId = vehicle.OwnerUserId;
        vehicle.OwnerUserId = dto.OwnerUserId;
        await _context.SaveChangesAsync(ct);

        var updated = await _context.Vehicles
            .AsNoTracking()
            .Where(v => v.Id == id)
            .Select(ToDto)
            .FirstAsync(ct);

        return Ok(new
        {
            message = dto.OwnerUserId is null ? "Araç sahibi kaldırıldı." : "Araç sahibi güncellendi.",
            previousOwnerId,
            data = updated
        });
    }

    /// <summary>Otoparkta olmayan aracı Soft Delete ile pasifleştirir.</summary>
    [Authorize(Roles = "Admin")]
    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Delete(int id, CancellationToken ct)
    {
        var vehicle = await _context.Vehicles.FirstOrDefaultAsync(v => v.Id == id, ct);
        if (vehicle is null)
            return NotFound("Araç bulunamadı.");

        if (await _context.ParkingSessions.AnyAsync(s => s.VehicleId == id && s.ExitTime == null, ct))
            return Conflict("Araç içerideyken silinemez.");

        vehicle.IsActive = false; // Soft delete
        await _context.SaveChangesAsync(ct);
        return Ok(new { message = "Araç silindi (Soft Delete)." });
    }
}
