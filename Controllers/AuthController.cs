using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using OtoparkApi.Data;
using OtoparkApi.Dtos;
using OtoparkApi.Helpers;
using OtoparkApi.Models;
using OtoparkApi.Services;

namespace OtoparkApi.Controllers;

[ApiController]
[Route("api/[controller]")]
public class AuthController : ControllerBase
{
    private readonly AppDbContext _context;
    private readonly IPasswordHasher _passwordHasher;
    private readonly JwtTokenHelper _jwtHelper;
    private readonly ITokenSessionService _tokenSession;

    public AuthController(
        AppDbContext context,
        IPasswordHasher passwordHasher,
        JwtTokenHelper jwtHelper,
        ITokenSessionService tokenSession)
    {
        _context = context;
        _passwordHasher = passwordHasher;
        _jwtHelper = jwtHelper;
        _tokenSession = tokenSession;
    }

    /// <summary>Yeni kullanıcı kaydı oluşturur (PBKDF2-SHA256 hash/salt).</summary>
    [AllowAnonymous]
    [HttpPost("signup")]
    public async Task<IActionResult> SignUp(SignUpDto dto, CancellationToken ct)
    {
        var name = dto.Name.Trim();
        if (name.Length < 2)
            return BadRequest("Ad en az 2 karakter olmalıdır.");

        var email = dto.Email.Trim().ToLowerInvariant();

        // Silinmiş kullanıcının e-postası da tekrar alınamasın
        if (await _context.Users.IgnoreQueryFilters().AnyAsync(u => u.Email.ToLower() == email, ct))
            return Conflict("Bu e-posta zaten kayıtlı.");

        var salt = _passwordHasher.GenerateSalt();
        var user = new User
        {
            Name = name,
            Email = email,
            PasswordSalt = salt,
            PasswordHash = _passwordHasher.Hash(dto.Password, salt),
            Role = "User"
        };

        _context.Users.Add(user);
        try
        {
            await _context.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            return Conflict("Bu e-posta zaten kayıtlı.");
        }

        return Ok(new
        {
            message = "Kayıt başarılı.",
            data = new UserGetDto { Id = user.Id, Name = user.Name, Email = user.Email, Role = user.Role }
        });
    }

    /// <summary>Kullanıcı girişi yapar ve JWT oturum token'ı üretir.</summary>
    [AllowAnonymous]
    [HttpPost("login")]
    public async Task<IActionResult> Login(LoginDto dto, CancellationToken ct)
    {
        var email = dto.Email.Trim().ToLowerInvariant();
        var user = await _context.Users
            .AsNoTracking()
            .FirstOrDefaultAsync(u => u.Email.ToLower() == email, ct);

        if (user is null || !_passwordHasher.Verify(dto.Password, user.PasswordHash, user.PasswordSalt))
            return Unauthorized("E-posta veya şifre hatalı.");

        var (token, _, expiresAtUtc) = _jwtHelper.GenerateToken(user);
        return Ok(new
        {
            Token = token,
            ExpiresAtUtc = expiresAtUtc,
            User = new UserGetDto
            {
                Id = user.Id,
                Name = user.Name,
                Email = user.Email,
                Role = user.Role
            }
        });
    }

    /// <summary>Aktif oturumdaki kullanıcının profil bilgisini döner.</summary>
    [Authorize]
    [HttpGet("me")]
    public async Task<ActionResult<UserGetDto>> Me(CancellationToken ct)
    {
        var idClaim = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (!int.TryParse(idClaim, out var userId))
            return Unauthorized();

        var user = await _context.Users
            .AsNoTracking()
            .Where(u => u.Id == userId)
            .Select(u => new UserGetDto
            {
                Id = u.Id,
                Name = u.Name,
                Email = u.Email,
                Role = u.Role
            })
            .FirstOrDefaultAsync(ct);

        if (user is null)
            return Unauthorized("Kullanıcı aktif değil.");

        return Ok(user);
    }

    /// <summary>Giriş yapmış kullanıcının şifresini PBKDF2-SHA256 ile güvenli şekilde günceller.</summary>
    [Authorize]
    [HttpPut("change-password")]
    public async Task<IActionResult> ChangePassword(ChangePasswordDto dto, CancellationToken ct)
    {
        var idClaim = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (!int.TryParse(idClaim, out var userId))
            return Unauthorized();

        if (dto.CurrentPassword == dto.NewPassword)
            return BadRequest("Yeni şifre mevcut şifreyle aynı olamaz.");

        var user = await _context.Users.FirstOrDefaultAsync(u => u.Id == userId, ct);
        if (user is null)
            return Unauthorized("Kullanıcı aktif değil.");

        if (!_passwordHasher.Verify(dto.CurrentPassword, user.PasswordHash, user.PasswordSalt))
            return BadRequest("Mevcut şifre hatalı.");

        var newSalt = _passwordHasher.GenerateSalt();
        user.PasswordSalt = newSalt;
        user.PasswordHash = _passwordHasher.Hash(dto.NewPassword, newSalt);
        await _context.SaveChangesAsync(ct);

        return Ok(new { message = "Şifre başarıyla güncellendi." });
    }

    /// <summary>Aktif JWT token'ı iptal listesine (Redis + bellek) ekleyerek oturumu sonlandırır.</summary>
    [Authorize]
    [HttpPost("logout")]
    public async Task<IActionResult> Logout(CancellationToken ct)
    {
        var jti = User.FindFirstValue(JwtRegisteredClaimNames.Jti);
        if (string.IsNullOrEmpty(jti))
            return BadRequest("Geçersiz oturum token'ı.");

        var expClaim = User.FindFirstValue(JwtRegisteredClaimNames.Exp);
        var expiresAtUtc = long.TryParse(expClaim, out var unixExp)
            ? DateTimeOffset.FromUnixTimeSeconds(unixExp).UtcDateTime
            : DateTime.UtcNow.AddHours(2);

        await _tokenSession.RevokeAsync(jti, expiresAtUtc, ct);
        return Ok(new { message = "Oturum sonlandırıldı." });
    }
}
