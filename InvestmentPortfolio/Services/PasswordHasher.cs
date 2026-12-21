// Назначение: Хеширует и проверяет пароли пользователей.
using System.Security.Cryptography;

namespace InvestmentPortfolio.Services;

public static class PasswordHasher
{
    private const int Iterations = 100_000;
    private const int SaltSize = 16;
    private const int HashSize = 32;

    public static (string Hash, string Salt) HashPassword(string password)
    {
        // Уникальная соль не позволяет одинаковым паролям иметь одинаковые хеши.
        var salt = RandomNumberGenerator.GetBytes(SaltSize);
        var hash = Rfc2898DeriveBytes.Pbkdf2(password, salt, Iterations, HashAlgorithmName.SHA256, HashSize);
        return (Convert.ToBase64String(hash), Convert.ToBase64String(salt));
    }

    public static bool Verify(string password, string hash, string salt)
    {
        try
        {
            var expectedHash = Convert.FromBase64String(hash);
            var saltBytes = Convert.FromBase64String(salt);
            if (expectedHash.Length != HashSize || saltBytes.Length != SaltSize)
            {
                return false;
            }

            var actualHash = Rfc2898DeriveBytes.Pbkdf2(
                password, saltBytes, Iterations, HashAlgorithmName.SHA256, HashSize);
            // Сравнение за постоянное время не раскрывает совпадение по длительности проверки.
            return CryptographicOperations.FixedTimeEquals(actualHash, expectedHash);
        }
        catch (FormatException)
        {
            return false;
        }
    }
}
