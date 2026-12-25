using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using OtoparkApi.Data;
using OtoparkApi.Dtos;
using OtoparkApi.Models;

namespace OtoparkApi.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    public class ParkingZonesController : ControllerBase
    {
        private readonly AppDbContext _context;

        public ParkingZonesController(AppDbContext context)
        {
            _context = context;
        }

        [HttpGet]
        public async Task<IActionResult> GetAll()
        {
            // Sadece aktif (silinmemiş) katları getir
            var list = await _context.ParkingZones
                .Where(z => z.IsActive)
                .Select(z => new ParkingZoneGetDto
                {
                    Id = z.Id,
                    ZoneName = z.ZoneName
                })
                .ToListAsync();

            return Ok(list);
        }

        [Authorize]
        [HttpPost]
        public async Task<IActionResult> Create(ParkingZoneInsertDto dto)
        {
            var zone = new ParkingZone
            {
                ZoneName = dto.ZoneName,
                IsActive = true
            };

            _context.ParkingZones.Add(zone);
            await _context.SaveChangesAsync();

            return Ok(new ParkingZoneGetDto { Id = zone.Id, ZoneName = zone.ZoneName });
        }

        [Authorize]
        [HttpPut("{id}")]
        public async Task<IActionResult> Update(int id, ParkingZoneUpdateDto dto)
        {
            var zone = await _context.ParkingZones.FirstOrDefaultAsync(z => z.Id == id && z.IsActive);
            if (zone == null)
                return NotFound("Kat/Bölge bulunamadı.");

            zone.ZoneName = dto.ZoneName;
            await _context.SaveChangesAsync();

            return Ok("Güncellendi.");
        }

        [Authorize]
        [HttpDelete("{id}")]
        public async Task<IActionResult> Delete(int id)
        {
            var zone = await _context.ParkingZones.FirstOrDefaultAsync(z => z.Id == id && z.IsActive);
            if (zone == null)
                return NotFound("Kat/Bölge bulunamadı.");

            // Fiziksel silme (Remove) yerine Soft Delete
            zone.IsActive = false;
            await _context.SaveChangesAsync();

            return Ok("Silindi (Soft Delete).");
        }
    }
}