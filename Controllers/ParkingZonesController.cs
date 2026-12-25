using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using OtoparkApi.Data;
using OtoparkApi.Models;

namespace OtoparkApi.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize]
public class ParkingZonesController : ControllerBase
{
    private readonly AppDbContext _context;

    public ParkingZonesController(AppDbContext context)
    {
        _context = context;
    }

    [HttpGet]
    public async Task<ActionResult<List<ParkingZone>>> GetAll()
    {
        var zones = await _context.ParkingZones.OrderBy(z => z.Id).ToListAsync();
        return Ok(zones);
    }

    [HttpPost]
    [Authorize(Roles = "Admin")]
    public async Task<ActionResult<ParkingZone>> Create(ParkingZone zone)
    {
        zone.IsActive = true;
        _context.ParkingZones.Add(zone);
        await _context.SaveChangesAsync();
        return Ok(zone);
    }

    [HttpDelete("{id:int}")]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> Delete(int id)
    {
        var zone = await _context.ParkingZones.FirstOrDefaultAsync(z => z.Id == id);
        if (zone is null)
            return NotFound("Bölge bulunamadı.");

        zone.IsActive = false;
        await _context.SaveChangesAsync();
        return NoContent();
    }
}