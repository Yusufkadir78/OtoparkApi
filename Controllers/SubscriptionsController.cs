using System.Linq.Expressions;
using System.Security.Claims;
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
public class SubscriptionsController : ControllerBase
{
    private readonly AppDbContext _context;
    private readonly ICacheService _cache;

    public SubscriptionsController(AppDbContext context, ICacheService cache)
    {
        _context = context;
        _cache = cache;
    }

    private static readonly Expression<Func<Subscription, SubscriptionGetDto>> ToDto = s => new SubscriptionGetDto
    {
        Id = s.Id,
        UserId = s.UserId,
        UserName = s.User.Name,
        VehicleId = s.VehicleId,
        PlateNumber = s.Vehicle.PlateNumber,
        PlanName = s.PlanName,
        MonthlyFee = s.MonthlyFee,
        StartDate = s.StartDate,
        EndDate = s.EndDate,
        IsCurrentlyValid = s.EndDate >= DateTime.UtcNow,
        RemainingDays = s.EndDate > DateTime.UtcNow
            ? EF.Functions.DateDiffDay(DateTime.UtcNow, s.EndDate)
            : 0
    };

    /// <summary>Tüm abonelikleri listeler (yalnızca Admin).</summary>
    [Authorize(Roles = "Admin")]
    [HttpGet]
    public async Task<ActionResult<List<SubscriptionGetDto>>> GetAll(CancellationToken ct)
    {
        return Ok(await _context.Subscriptions
            .AsNoTracking()
            .OrderByDescending(s => s.EndDate)
            .Select(ToDto)
            .ToListAsync(ct));
    }

    /// <summary>Giriş yapan kullanıcının kendi aboneliklerini listeler.</summary>
    [HttpGet("my")]
    public async Task<ActionResult<List<SubscriptionGetDto>>> GetMine(CancellationToken ct)
    {
        var idClaim = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (!int.TryParse(idClaim, out var userId))
            return Unauthorized();

        return Ok(await _context.Subscriptions
            .AsNoTracking()
            .Where(s => s.UserId == userId)
            .OrderByDescending(s => s.EndDate)
            .Select(ToDto)
            .ToListAsync(ct));
    }

    /// <summary>Süresi devam eden aktif abonelikleri Redis önbelleğinden listeler.</summary>
    [HttpGet("active")]
    public async Task<IActionResult> GetActive(CancellationToken ct)
    {
        var cached = await _cache.GetAsync<List<SubscriptionGetDto>>(CacheKeys.ActiveSubscriptions, ct);
        if (cached is not null)
        {
            Response.Headers["X-Cache-Source"] = "Redis Cache";
            return Ok(new { source = "Redis Cache", count = cached.Count, data = cached });
        }

        var now = DateTime.UtcNow;
        var list = await _context.Subscriptions
            .AsNoTracking()
            .Where(s => s.EndDate >= now)
            .OrderByDescending(s => s.EndDate)
            .Select(ToDto)
            .ToListAsync(ct);

        await _cache.SetAsync(CacheKeys.ActiveSubscriptions, list, TimeSpan.FromMinutes(2), ct);
        Response.Headers["X-Cache-Source"] = "SQL Server";
        return Ok(new { source = "SQL Server", count = list.Count, data = list });
    }

    /// <summary>Belirtilen kullanıcı ve araç için yeni abonelik oluşturur.</summary>
    [Authorize(Roles = "Admin")]
    [HttpPost]
    public async Task<ActionResult<SubscriptionGetDto>> Create(SubscriptionInsertDto dto, CancellationToken ct)
    {
        var plan = dto.PlanName.Trim();
        if (plan.Length == 0)
            return BadRequest("Plan adı boş olamaz.");

        if (!await _context.Users.AsNoTracking().AnyAsync(u => u.Id == dto.UserId, ct))
            return BadRequest("Geçerli bir kullanıcı bulunamadı.");

        if (!await _context.Vehicles.AsNoTracking().AnyAsync(v => v.Id == dto.VehicleId, ct))
            return BadRequest("Geçerli bir araç bulunamadı.");

        var now = DateTime.UtcNow;
        if (await _context.Subscriptions.AnyAsync(s => s.VehicleId == dto.VehicleId && s.EndDate >= now, ct))
            return Conflict("Bu aracın zaten devam eden bir aboneliği var.");

        var subscription = new Subscription
        {
            UserId = dto.UserId,
            VehicleId = dto.VehicleId,
            PlanName = plan,
            MonthlyFee = dto.MonthlyFee,
            StartDate = now,
            EndDate = now.AddMonths(dto.DurationMonths)
        };

        _context.Subscriptions.Add(subscription);
        await _context.SaveChangesAsync(ct);
        await _cache.InvalidateParkingCachesAsync(ct);

        return Ok(await _context.Subscriptions
            .AsNoTracking()
            .Where(s => s.Id == subscription.Id)
            .Select(ToDto)
            .FirstAsync(ct));
    }

    /// <summary>Abonelik planını, aylık ücretini ve bitiş tarihini günceller.</summary>
    [Authorize(Roles = "Admin")]
    [HttpPut("{id:int}")]
    public async Task<IActionResult> Update(int id, SubscriptionUpdateDto dto, CancellationToken ct)
    {
        var plan = dto.PlanName.Trim();
        if (plan.Length == 0)
            return BadRequest("Plan adı boş olamaz.");

        var subscription = await _context.Subscriptions.FirstOrDefaultAsync(s => s.Id == id, ct);
        if (subscription is null)
            return NotFound("Abonelik bulunamadı.");

        if (dto.EndDate <= subscription.StartDate)
            return BadRequest("Bitiş tarihi başlangıç tarihinden sonra olmalıdır.");

        subscription.PlanName = plan;
        subscription.MonthlyFee = dto.MonthlyFee;
        subscription.EndDate = dto.EndDate;

        await _context.SaveChangesAsync(ct);
        await _cache.InvalidateParkingCachesAsync(ct);

        var updated = await _context.Subscriptions
            .AsNoTracking()
            .Where(s => s.Id == id)
            .Select(ToDto)
            .FirstAsync(ct);

        return Ok(new { message = "Abonelik güncellendi.", data = updated });
    }

    /// <summary>Özel PUT: Aboneliği belirtilen ay kadar uzatır (yeniler).</summary>
    [Authorize(Roles = "Admin")]
    [HttpPut("{id:int}/renew")]
    public async Task<IActionResult> Renew(int id, SubscriptionRenewDto dto, CancellationToken ct)
    {
        var subscription = await _context.Subscriptions.FirstOrDefaultAsync(s => s.Id == id, ct);
        if (subscription is null)
            return NotFound("Abonelik bulunamadı.");

        var previousEndDate = subscription.EndDate;
        var baseDate = subscription.EndDate > DateTime.UtcNow ? subscription.EndDate : DateTime.UtcNow;
        subscription.EndDate = baseDate.AddMonths(dto.AdditionalMonths);

        await _context.SaveChangesAsync(ct);
        await _cache.InvalidateParkingCachesAsync(ct);

        var updated = await _context.Subscriptions
            .AsNoTracking()
            .Where(s => s.Id == id)
            .Select(ToDto)
            .FirstAsync(ct);

        return Ok(new
        {
            message = $"Abonelik {dto.AdditionalMonths} ay uzatıldı.",
            previousEndDate,
            data = updated
        });
    }

    /// <summary>Özel PUT: Aktif aboneliği geçmiş kaydını silmeden derhal sonlandırır (iptal eder).</summary>
    [Authorize(Roles = "Admin")]
    [HttpPut("{id:int}/cancel")]
    public async Task<IActionResult> Cancel(int id, CancellationToken ct)
    {
        var subscription = await _context.Subscriptions.FirstOrDefaultAsync(s => s.Id == id, ct);
        if (subscription is null)
            return NotFound("Abonelik bulunamadı.");

        var now = DateTime.UtcNow;
        if (subscription.EndDate <= now)
            return Conflict("Bu abonelik zaten sona ermiş.");

        var previousEndDate = subscription.EndDate;
        subscription.EndDate = now;
        await _context.SaveChangesAsync(ct);
        await _cache.InvalidateParkingCachesAsync(ct);

        var updated = await _context.Subscriptions
            .AsNoTracking()
            .Where(s => s.Id == id)
            .Select(ToDto)
            .FirstAsync(ct);

        return Ok(new
        {
            message = "Abonelik sonlandırıldı.",
            previousEndDate,
            data = updated
        });
    }

    /// <summary>Aboneliği Soft Delete ile pasifleştirir ve önbelleği temizler.</summary>
    [Authorize(Roles = "Admin")]
    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Delete(int id, CancellationToken ct)
    {
        var subscription = await _context.Subscriptions.FirstOrDefaultAsync(s => s.Id == id, ct);
        if (subscription is null)
            return NotFound("Abonelik bulunamadı.");

        subscription.IsActive = false; // Soft delete
        await _context.SaveChangesAsync(ct);
        await _cache.InvalidateParkingCachesAsync(ct);
        return Ok(new { message = "Abonelik silindi (Soft Delete)." });
    }
}
