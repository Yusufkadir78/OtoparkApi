using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using OtoparkApi.Data;
using OtoparkApi.DTOs;
using OtoparkApi.Models;

namespace OtoparkApi.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize]
public class VehiclesController : ControllerBase
{
    private readonly AppDbContext _context;

    public VehiclesController(AppDbContext context)
    {
        _context = context;
    }

    private static string NormalizePlate(string plate) =>
        new string(plate.Where(c => !char.IsWhiteSpace(c)).ToArray()).ToUpperInvariant();

    [HttpPost]
    public async Task<ActionResult<VehicleResponseDto>> Create(VehicleCreateDto dto)
    {
        var plate = NormalizePlate(dto.PlateNumber);
        if (string.IsNullOrWhiteSpace(plate))
            return BadRequest("Plaka boş olamaz.");

        var exists = await _context.Vehicles.AnyAsync(v => v.PlateNumber == plate);
        if (exists)
            return Conflict("Bu plaka zaten kayıtlı.");

        var vehicle = new Vehicle
        {
            PlateNumber = plate,
            BrandModel = dto.BrandModel,
            OwnerUserId = dto.OwnerUserId,
            IsActive = true
        };

        _context.Vehicles.Add(vehicle);
        await _context.SaveChangesAsync();

        return Ok(new VehicleResponseDto(
            vehicle.Id,
            vehicle.PlateNumber,
            vehicle.BrandModel,
            false,
            null,
            null
        ));
    }

    [HttpGet]
    public async Task<ActionResult<List<VehicleResponseDto>>> GetAll()
    {
        var activeSessions = await _context.ParkingSessions
            .Include(s => s.ParkingSpot)
            .Where(s => s.ExitTime == null)
            .ToListAsync();

        var sessionByVehicleId = activeSessions.ToDictionary(s => s.VehicleId, s => s);

        var vehicles = await _context.Vehicles.ToListAsync();

        var result = vehicles.Select(v =>
        {
            sessionByVehicleId.TryGetValue(v.Id, out var active);
            return new VehicleResponseDto(
                v.Id,
                v.PlateNumber,
                v.BrandModel,
                active is not null,
                active?.ParkingSpotId,
                active?.ParkingSpot.SpotCode
            );
        }).ToList();

        return Ok(result);
    }

    [HttpGet("by-plate/{plate}")]
    public async Task<ActionResult<VehicleResponseDto>> GetByPlate(string plate)
    {
        var normalized = NormalizePlate(plate);
        var vehicle = await _context.Vehicles.FirstOrDefaultAsync(v => v.PlateNumber == normalized);
        if (vehicle is null)
            return NotFound("Araç bulunamadı.");

        var active = await _context.ParkingSessions
            .Include(s => s.ParkingSpot)
            .FirstOrDefaultAsync(s => s.VehicleId == vehicle.Id && s.ExitTime == null);

        return Ok(new VehicleResponseDto(
            vehicle.Id,
            vehicle.PlateNumber,
            vehicle.BrandModel,
            active is not null,
            active?.ParkingSpotId,
            active?.ParkingSpot.SpotCode
        ));
    }
}