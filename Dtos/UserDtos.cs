using System.ComponentModel.DataAnnotations;

namespace OtoparkApi.Dtos;

public class UserUpdateDto
{
    [Required] public string Name { get; set; } = string.Empty;
    [Required, RegularExpression("^(Admin|User)$", ErrorMessage = "Rol Admin veya User olmalı.")]
    public string Role { get; set; } = "User";
}

// Şifre hash ve salt bilerek yok: dışarı çıkmamalı.
public class UserGetDto
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string Role { get; set; } = string.Empty;
}