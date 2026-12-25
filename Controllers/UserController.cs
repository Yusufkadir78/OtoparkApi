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

    [HttpGet]
    public async Task<ActionResult<List<UserGetDto>>> GetAll()
    {
        var users = await _context.Users
            .OrderBy(u => u.Id)
            .Select(u => new UserGetDto { Id = u.Id, Name = u.Name, Email = u.Email, Role = u.Role })
            .ToListAsync();
        return Ok(users);
    }

    [HttpPut("{id:int}")]
    public async Task<IActionResult> Update(int id, UserUpdateDto dto)
    {
        var user = await _context.Users.FirstOrDefaultAsync(u => u.Id == id);
        if (user is null)
            return NotFound("Kullanıcı bulunamadı.");

        user.Name = dto.Name;
        user.Role = dto.Role;
        await _context.SaveChangesAsync();
        return Ok("Kullanıcı güncellendi.");
    }

    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Delete(int id)
    {
        if (User.FindFirstValue(ClaimTypes.NameIdentifier) == id.ToString())
            return Conflict("Kendi hesabını silemezsin.");

        var user = await _context.Users.FirstOrDefaultAsync(u => u.Id == id);
        if (user is null)
            return NotFound("Kullanıcı bulunamadı.");

        user.IsActive = false; // Soft delete
        await _context.SaveChangesAsync();
        return Ok("Kullanıcı silindi.");
    }
}