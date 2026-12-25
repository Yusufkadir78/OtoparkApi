using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using OtoparkApi.Data;
using OtoparkApi.Dtos;
using OtoparkApi.Models;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;

namespace OtoparkApi.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    public class AuthController : ControllerBase
    {
        private readonly AppDbContext _context;
        private readonly IConfiguration _config;

        public AuthController(AppDbContext context, IConfiguration config)
        {
            _context = context;
            _config = config;
        }

        [HttpPost("signup")]
        public async Task<IActionResult> SignUp(SignUpDto dto)
        {
            // Aynı email daha önce kayıtlı mı kontrol et
            bool emailVarMi = await _context.Users.AnyAsync(u => u.Email == dto.Email);
            if (emailVarMi)
                return BadRequest("Bu e-posta zaten kayıtlı.");

            // Rastgele salt üret ve şifreyi hashle
            using var hmac = new HMACSHA512();
            var user = new User
            {
                Name = dto.Name,
                Email = dto.Email,
                PasswordSalt = hmac.Key,
                PasswordHash = hmac.ComputeHash(Encoding.UTF8.GetBytes(dto.Password)),
                Role = "User"
            };

            _context.Users.Add(user);
            await _context.SaveChangesAsync();

            return Ok("Kayıt başarılı.");
        }

        [HttpPost("login")]
        public async Task<IActionResult> Login(LoginDto dto)
        {
            var user = await _context.Users.FirstOrDefaultAsync(u => u.Email == dto.Email);
            if (user == null)
                return Unauthorized("E-posta veya şifre hatalı.");

            // Kayıtlı salt ile girilen şifreyi tekrar hashle ve karşılaştır
            using var hmac = new HMACSHA512(user.PasswordSalt);
            var hesaplananHash = hmac.ComputeHash(Encoding.UTF8.GetBytes(dto.Password));

            if (!hesaplananHash.SequenceEqual(user.PasswordHash))
                return Unauthorized("E-posta veya şifre hatalı.");

            // Şifre doğruysa JWT Token üret
            string token = TokenUret(user);
            return Ok(new { Token = token });
        }

        private string TokenUret(User user)
        {
            var claims = new List<Claim>
            {
                new Claim(ClaimTypes.NameIdentifier, user.Id.ToString()),
                new Claim(ClaimTypes.Name, user.Name),
                new Claim(ClaimTypes.Email, user.Email),
                new Claim(ClaimTypes.Role, user.Role)
            };

            var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(_config["Jwt:Key"]!));
            var creds = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);

            var token = new JwtSecurityToken(
                issuer: _config["Jwt:Issuer"],
                audience: _config["Jwt:Audience"],
                claims: claims,
                expires: DateTime.Now.AddHours(2),
                signingCredentials: creds
            );

            return new JwtSecurityTokenHandler().WriteToken(token);
        }
    }
}