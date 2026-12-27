using System.Security.Cryptography;
using System.Text;

namespace OtoparkApi.Helpers;

public interface IPasswordHasher
{
    byte[] GenerateSalt();
    byte[] Hash(string password, byte[] salt);
    bool Verify(string password, byte[] storedHash, byte[] storedSalt);
}

// BMYO API Dersi altyapısı: PBKDF2-SHA256 + sabit zamanlı karşılaştırma (timing attack koruması)
public sealed class PasswordHasher : IPasswordHasher
{
    private const int SaltSize = 16; // 128 bit
    private const int HashSize = 32; // 256 bit
    private const int Iterations = 100_000;
    private static readonly HashAlgorithmName Algorithm = HashAlgorithmName.SHA256;

    public byte[] GenerateSalt() => RandomNumberGenerator.GetBytes(SaltSize);

    public byte[] Hash(string password, byte[] salt) =>
        Rfc2898DeriveBytes.Pbkdf2(password, salt, Iterations, Algorithm, HashSize);

    public bool Verify(string password, byte[] storedHash, byte[] storedSalt)
    {
        if (storedHash.Length == 0 || storedSalt.Length == 0)
            return false;

        // Yeni kayıtlar: PBKDF2-SHA256 (32 byte hash, 16 byte salt)
        if (storedHash.Length == HashSize && storedSalt.Length == SaltSize)
        {
            var computed = Hash(password, storedSalt);
            return CryptographicOperations.FixedTimeEquals(computed, storedHash);
        }

        // Geriye dönük uyumluluk: Eski HMACSHA512 kayıtları (64 byte hash)
        using var hmac = new HMACSHA512(storedSalt);
        var legacyComputed = hmac.ComputeHash(Encoding.UTF8.GetBytes(password));
        return CryptographicOperations.FixedTimeEquals(legacyComputed, storedHash);
    }
}
