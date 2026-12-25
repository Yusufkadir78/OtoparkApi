using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Distributed;
using OtoparkApi.Data;
using OtoparkApi.Dtos;
using OtoparkApi.Models;
using System.Text.Json;

namespace OtoparkApi.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    public class ParkingSpotsController : ControllerBase
    {
        private readonly AppDbContext _context;
        private readonly IDistributedCache _cache;
        private const string CacheKey = "empty_parking_spots";

        public ParkingSpotsController(AppDbContext context, IDistributedCache cache)
        {
            _context = context;
            _cache = cache;
        }

        // REDIS CACHE KULLANAN GET METODU: Anlık boş park yerleri
        [HttpGet("available")]
        public async Task<IActionResult> GetAvailableSpots()
        {
            // 1. Önce Redis'te var mı bak
            var cachedData = await _cache.GetStringAsync(CacheKey);
            if (!string.IsNullOrEmpty(cachedData))
            {
                var fromCache = JsonSerializer.Deserialize<List<ParkingSpotGetDto>>(cachedData);
                return Ok(new { Source = "Redis Cache", Data = fromCache });
            }

            // 2. Redis'te yoksa SQL Server'dan çek (IsActive = true ve IsOccupied = false olanlar)
            var spots = await _context.ParkingSpots
                .Include(s => s.ParkingZone)
                .Where(s => s.IsActive && !s.IsOccupied && s.ParkingZone!.IsActive)
                .Select(s => new ParkingSpotGetDto
                {
                    Id = s.Id,
                    SpotCode = s.SpotCode,
                    IsOccupied = s.IsOccupied,
                    ParkingZoneId = s.ParkingZoneId,
                    ZoneName = s.ParkingZone!.ZoneName
                })
                .ToListAsync();

            // 3. Redis'e 5 dakikalığına kaydet
            var jsonData = JsonSerializer.Serialize(spots);
            await _cache.SetStringAsync(CacheKey, jsonData, new DistributedCacheEntryOptions
            {
                AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(5)
            });

            return Ok(new { Source = "SQL Server", Data = spots });
        }

        // Tüm aktif park yerlerini (dolu + boş) getirme
        [HttpGet]
        public async Task<IActionResult> GetAll()
        {
            var spots = await _context.ParkingSpots
                .Include(s => s.ParkingZone)
                .Where(s => s.IsActive && s.ParkingZone!.IsActive)
                .Select(s => new ParkingSpotGetDto
                {
                    Id = s.Id,
                    SpotCode = s.SpotCode,
                    IsOccupied = s.IsOccupied,
                    ParkingZoneId = s.ParkingZoneId,
                    ZoneName = s.ParkingZone!.ZoneName
                })
                .ToListAsync();

            return Ok(spots);
        }

        [Authorize]
        [HttpPost]
        public async Task<IActionResult> Create(ParkingSpotInsertDto dto)
        {
            var zoneVarMi = await _context.ParkingZones.AnyAsync(z => z.Id == dto.ParkingZoneId && z.IsActive);
            if (!zoneVarMi)
                return BadRequest("Geçerli bir kat/bölge bulunamadı.");

            var spot = new ParkingSpot
            {
                SpotCode = dto.SpotCode,
                ParkingZoneId = dto.ParkingZoneId,
                IsOccupied = false,
                IsActive = true
            };

            _context.ParkingSpots.Add(spot);
            await _context.SaveChangesAsync();

            // Veri değiştiği için Redis önbelleğini temizle (Cache Invalidation)
            await _cache.RemoveAsync(CacheKey);

            return Ok("Park yeri eklendi.");
        }

        [Authorize]
        [HttpPut("{id}")]
        public async Task<IActionResult> Update(int id, ParkingSpotUpdateDto dto)
        {
            var spot = await _context.ParkingSpots.FirstOrDefaultAsync(s => s.Id == id && s.IsActive);
            if (spot == null)
                return NotFound("Park yeri bulunamadı.");

            spot.SpotCode = dto.SpotCode;
            spot.ParkingZoneId = dto.ParkingZoneId;
            await _context.SaveChangesAsync();

            await _cache.RemoveAsync(CacheKey);
            return Ok("Park yeri güncellendi.");
        }

        // ÖZEL İŞLEM (HttpPut): Araç giriş/çıkışında park yerini dolu/boş yapma
        [Authorize]
        [HttpPut("{id}/toggle-occupied")]
        public async Task<IActionResult> ToggleOccupied(int id)
        {
            var spot = await _context.ParkingSpots.FirstOrDefaultAsync(s => s.Id == id && s.IsActive);
            if (spot == null)
                return NotFound("Park yeri bulunamadı.");

            // Doluysa boş yap, boşsa dolu yap
            spot.IsOccupied = !spot.IsOccupied;
            await _context.SaveChangesAsync();

            // Boş park yeri listesi değiştiği için Redis'i temizle
            await _cache.RemoveAsync(CacheKey);

            string durum = spot.IsOccupied ? "Dolu (Araç giriş yaptı)" : "Boş (Araç çıkış yaptı)";
            return Ok(new { spot.Id, spot.SpotCode, Durum = durum });
        }

        [Authorize]
        [HttpDelete("{id}")]
        public async Task<IActionResult> Delete(int id)
        {
            var spot = await _context.ParkingSpots.FirstOrDefaultAsync(s => s.Id == id && s.IsActive);
            if (spot == null)
                return NotFound("Park yeri bulunamadı.");

            // Soft Delete
            spot.IsActive = false;
            await _context.SaveChangesAsync();

            await _cache.RemoveAsync(CacheKey);
            return Ok("Park yeri silindi (Soft Delete).");
        }
    }
}