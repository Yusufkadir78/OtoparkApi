using System.Linq.Expressions;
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
public class VehiclesController : ControllerBase
{
    private readonly AppDbContext _context;
    private readonly IDistributedCache _cache;

    public VehiclesController(AppDbContext context, IDistributedCache cache)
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
        IsCurrentlyParked = v.Sessions.Any(s => s.ExitTime == null),
        ActiveSpotId = v.Sessions.Where(s => s.ExitTime == null).Select(s => (int?)s.ParkingSpotId).FirstOrDefault(),
        ActiveSpotCode = v.Sessions.Where(s => s.ExitTime == null).Select(s => s.ParkingSpot.SpotCode).FirstOrDefault()
    };

    [HttpGet]
    public async Task<ActionResult<List<VehicleGetDto>>> GetAll()
    {
        return Ok(await _context.Vehicles.OrderBy(v => v.Id).Select(ToDto).ToListAsync());
    }

    [HttpGet("by-plate/{plate}")]
    public async Task<ActionResult<VehicleGetDto>> GetByPlate(string plate)
    {
        var normalized = Plate.Normalize(plate);
        var vehicle = await _context.Vehicles
            .Where(v => v.PlateNumber == normalized)
            .Select(ToDto)
            .FirstOrDefaultAsync();

        if (vehicle is null)
            return NotFound("Araç bulunamadı.");
        return Ok(vehicle);
    }

    [HttpPost]
    public async Task<IActionResult> Create(VehicleInsertDto dto)
    {
        var plate = Plate.Normalize(dto.PlateNumber);
        if (plate.Length == 0)
            return BadRequest("Plaka boş olamaz.");

        if (dto.OwnerUserId is not null && !await _context.Users.AnyAsync(u => u.Id == dto.OwnerUserId))
            return BadRequest("Araç sahibi bulunamadı.");

        // Silinmiş araç da aranır: plaka veritabanında benzersiz
        var vehicle = await _context.Vehicles.IgnoreQueryFilters().FirstOrDefaultAsync(v => v.PlateNumber == plate);
        if (vehicle is { IsActive: true })
            return Conflict("Bu plaka zaten kayıtlı.");

        if (vehicle is null)
        {
            vehicle = new Vehicle { PlateNumber = plate };
            _context.Vehicles.Add(vehicle);
        }

        vehicle.BrandModel = dto.BrandModel;
        vehicle.OwnerUserId = dto.OwnerUserId;
        vehicle.IsActive = true;
        await _context.SaveChangesAsync();

        return Ok(await _context.Vehicles.Where(v => v.Id == vehicle.Id).Select(ToDto).FirstAsync());
    }

    [Authorize(Roles = "Admin")]
    [HttpPut("{id:int}")]
    public async Task<IActionResult> Update(int id, VehicleUpdateDto dto)
    {
        var vehicle = await _context.Vehicles.FirstOrDefaultAsync(v => v.Id == id);
        if (vehicle is null)
            return NotFound("Araç bulunamadı.");

        var plate = Plate.Normalize(dto.PlateNumber);
        if (plate.Length == 0)
            return BadRequest("Plaka boş olamaz.");

        if (await _context.Vehicles.IgnoreQueryFilters().AnyAsync(v => v.Id != id && v.PlateNumber == plate))
            return Conflict("Bu plaka başka bir araçta kayıtlı.");

        if (dto.OwnerUserId is not null && !await _context.Users.AnyAsync(u => u.Id == dto.OwnerUserId))
            return BadRequest("Araç sahibi bulunamadı.");

        vehicle.PlateNumber = plate;
        vehicle.BrandModel = dto.BrandModel;
        vehicle.OwnerUserId = dto.OwnerUserId;
        await _context.SaveChangesAsync();
        await _cache.RemoveAsync(CacheKeys.ActiveSessions);
        return Ok("Araç güncellendi.");
    }

    [Authorize(Roles = "Admin")]
    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Delete(int id)
    {
        var vehicle = await _context.Vehicles.FirstOrDefaultAsync(v => v.Id == id);
        if (vehicle is null)
            return NotFound("Araç bulunamadı.");

        if (await _context.ParkingSessions.AnyAsync(s => s.VehicleId == id && s.ExitTime == null))
            return Conflict("Araç içerideyken silinemez.");

        vehicle.IsActive = false; // Soft delete
        await _context.SaveChangesAsync();
        return Ok("Araç silindi.");
    }
}