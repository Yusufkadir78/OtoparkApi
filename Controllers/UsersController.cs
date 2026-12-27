using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using OtoparkApi.Data;
using OtoparkApi.Dtos;

namespace OtoparkApi.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize(Roles = "Admin")]
public class UsersController : ControllerBase
{
    private readonly AppDbContext _context;

    public UsersController(AppDbContext context)
    {
        _context = context;
    }

    /// <summary>Tüm aktif kullanıcıları listeler (yalnızca Admin).</summary>
    [HttpGet]
    public async Task<ActionResult<List<UserGetDto>>> GetAll(CancellationToken ct)
    {
        var users = await _context.Users
            .AsNoTracking()
            .OrderBy(u => u.Id)
            .Select(u => new UserGetDto { Id = u.Id, Name = u.Name, Email = u.Email, Role = u.Role })
            .ToListAsync(ct);
        return Ok(users);
    }

    /// <summary>Kullanıcının adını ve rolünü günceller; son Admin yetkisinin düşürülmesini engeller.</summary>
    [HttpPut("{id:int}")]
    public async Task<IActionResult> Update(int id, UserUpdateDto dto, CancellationToken ct)
    {
        var name = dto.Name.Trim();
        if (name.Length < 2)
            return BadRequest("Ad en az 2 karakter olmalıdır.");

        var user = await _context.Users.FirstOrDefaultAsync(u => u.Id == id, ct);
        if (user is null)
            return NotFound("Kullanıcı bulunamadı.");

        var roleGuardError = await ValidateRoleChangeAsync(id, user.Role, dto.Role, ct);
        if (roleGuardError is not null)
            return Conflict(roleGuardError);

        user.Name = name;
        user.Role = dto.Role;
        await _context.SaveChangesAsync(ct);

        return Ok(new
        {
            message = "Kullanıcı güncellendi.",
            data = new UserGetDto { Id = user.Id, Name = user.Name, Email = user.Email, Role = user.Role }
        });
    }

    /// <summary>Özel PUT: Kullanıcının yalnızca rolünü (Admin / User) değiştirir.</summary>
    [HttpPut("{id:int}/role")]
    public async Task<IActionResult> ChangeRole(int id, UserRoleUpdateDto dto, CancellationToken ct)
    {
        var user = await _context.Users.FirstOrDefaultAsync(u => u.Id == id, ct);
        if (user is null)
            return NotFound("Kullanıcı bulunamadı.");

        if (user.Role == dto.Role)
            return Ok(new
            {
                message = "Kullanıcı zaten bu rolde.",
                previousRole = user.Role,
                data = new UserGetDto { Id = user.Id, Name = user.Name, Email = user.Email, Role = user.Role }
            });

        var roleGuardError = await ValidateRoleChangeAsync(id, user.Role, dto.Role, ct);
        if (roleGuardError is not null)
            return Conflict(roleGuardError);

        var previousRole = user.Role;
        user.Role = dto.Role;
        await _context.SaveChangesAsync(ct);

        return Ok(new
        {
            message = $"Kullanıcı rolü '{previousRole}' -> '{user.Role}' olarak güncellendi.",
            previousRole,
            data = new UserGetDto { Id = user.Id, Name = user.Name, Email = user.Email, Role = user.Role }
        });
    }

    /// <summary>Kullanıcıyı Soft Delete ile pasif hale getirir; kendi hesabını veya son Admin'i silmeyi engeller.</summary>
    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Delete(int id, CancellationToken ct)
    {
        if (User.FindFirstValue(ClaimTypes.NameIdentifier) == id.ToString())
            return Conflict("Kendi hesabını silemezsin.");

        var user = await _context.Users.FirstOrDefaultAsync(u => u.Id == id, ct);
        if (user is null)
            return NotFound("Kullanıcı bulunamadı.");

        if (user.Role == "Admin" && await _context.Users.CountAsync(u => u.Role == "Admin", ct) <= 1)
            return Conflict("Sistemdeki son yönetici silinemez.");

        user.IsActive = false; // Soft delete
        await _context.SaveChangesAsync(ct);
        return Ok(new { message = "Kullanıcı silindi (Soft Delete)." });
    }

    private async Task<string?> ValidateRoleChangeAsync(int targetUserId, string currentRole, string newRole, CancellationToken ct)
    {
        if (User.FindFirstValue(ClaimTypes.NameIdentifier) == targetUserId.ToString() && newRole != "Admin")
            return "Kendi yönetici yetkini kaldıramazsın.";

        if (currentRole == "Admin" && newRole != "Admin" &&
            await _context.Users.CountAsync(u => u.Role == "Admin", ct) <= 1)
            return "Sistemdeki son yöneticinin yetkisi kaldırılamaz.";

        return null;
    }
}
