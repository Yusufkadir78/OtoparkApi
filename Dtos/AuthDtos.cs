using System.ComponentModel.DataAnnotations;

namespace OtoparkApi.Dtos;

// User tablosunun "Insert" DTO'su
public class SignUpDto
{
    [Required, StringLength(100, MinimumLength = 2)] public string Name { get; set; } = string.Empty;
    [Required, EmailAddress, StringLength(256)] public string Email { get; set; } = string.Empty;
    [Required, StringLength(128, MinimumLength = 6)] public string Password { get; set; } = string.Empty;
}

public class LoginDto
{
    [Required, EmailAddress, StringLength(256)] public string Email { get; set; } = string.Empty;
    [Required, StringLength(128)] public string Password { get; set; } = string.Empty;
}

// Giriş yapmış kullanıcının şifre değiştirme DTO'su (PUT)
public class ChangePasswordDto
{
    [Required, StringLength(128)] public string CurrentPassword { get; set; } = string.Empty;
    [Required, StringLength(128, MinimumLength = 6)] public string NewPassword { get; set; } = string.Empty;
}
