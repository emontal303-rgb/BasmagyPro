using System.Security.Cryptography;
using System.Text;
using BasmagyPro.Domain.Entities;
using BasmagyPro.Domain.Enums;
using BasmagyPro.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace BasmagyPro.Desktop.Services;

public class AuthService
{
    private const string Pbkdf2Prefix = "PBKDF2$";
    private const int Pbkdf2Iterations = 100_000;
    private const int SaltSize = 16;
    private const int HashSize = 32;

    private readonly IDbContextFactory<BasmagyDbContext> _dbFactory;

    public AppUser? CurrentUser { get; private set; }
    public bool IsLoggedIn => CurrentUser != null;
    public bool IsAdmin => CurrentUser?.Role == UserRole.Admin;
    public string CurrentUsername => CurrentUser?.Username ?? "غير مسجل";
    public string CurrentRoleDisplay => CurrentUser?.Role == UserRole.Admin ? "مدير النظام" : "مستخدم";

    public event Action? AuthStateChanged;

    public AuthService(IDbContextFactory<BasmagyDbContext> dbFactory)
    {
        _dbFactory = dbFactory;
    }

    public static string HashPassword(string password)
    {
        byte[] salt = RandomNumberGenerator.GetBytes(SaltSize);
        byte[] hash = Rfc2898DeriveBytes.Pbkdf2(
            Encoding.UTF8.GetBytes(password),
            salt,
            Pbkdf2Iterations,
            HashAlgorithmName.SHA256,
            HashSize);
        return $"{Pbkdf2Prefix}{Pbkdf2Iterations}${Convert.ToBase64String(salt)}${Convert.ToBase64String(hash)}";
    }

    public static bool VerifyPassword(string password, string storedHash, out bool needsUpgrade)
    {
        needsUpgrade = false;
        if (string.IsNullOrEmpty(storedHash))
            return false;

        if (storedHash.StartsWith(Pbkdf2Prefix, StringComparison.Ordinal))
        {
            var parts = storedHash.Split('$');
            if (parts.Length != 4 || !int.TryParse(parts[1], out int iterations) || iterations < 10_000)
                return false;

            try
            {
                byte[] salt = Convert.FromBase64String(parts[2]);
                byte[] expected = Convert.FromBase64String(parts[3]);
                byte[] actual = Rfc2898DeriveBytes.Pbkdf2(
                    Encoding.UTF8.GetBytes(password),
                    salt,
                    iterations,
                    HashAlgorithmName.SHA256,
                    expected.Length);
                return CryptographicOperations.FixedTimeEquals(actual, expected);
            }
            catch
            {
                return false;
            }
        }

        // دعم التوافق الخلفي مع الهاش القديم (SHA256 بدون Salt) وترقيته تلقائياً عند تسجيل الدخول
        byte[] legacyActual = SHA256.HashData(Encoding.UTF8.GetBytes(password));
        byte[] legacyExpected;
        try
        {
            legacyExpected = Convert.FromHexString(storedHash);
        }
        catch
        {
            return false;
        }

        if (CryptographicOperations.FixedTimeEquals(legacyActual, legacyExpected))
        {
            needsUpgrade = true;
            return true;
        }

        return false;
    }

    public bool Login(string username, string password)
    {
        var normalized = username.Trim().ToLower();
        using var db = _dbFactory.CreateDbContext();
        var user = db.AppUsers.FirstOrDefault(u => u.Username.ToLower() == normalized);
        if (user == null || !VerifyPassword(password, user.PasswordHash, out bool needsUpgrade))
            return false;

        if (needsUpgrade)
        {
            user.PasswordHash = HashPassword(password);
            db.SaveChanges();
        }

        CurrentUser = new AppUser
        {
            Id = user.Id,
            Username = user.Username,
            PasswordHash = user.PasswordHash,
            Role = user.Role
        };
        AuthStateChanged?.Invoke();
        return true;
    }

    public void Logout()
    {
        CurrentUser = null;
        AuthStateChanged?.Invoke();
    }

    public void RefreshCurrentUser(AppUser updated)
    {
        if (CurrentUser != null && CurrentUser.Id == updated.Id)
        {
            CurrentUser = new AppUser
            {
                Id = updated.Id,
                Username = updated.Username,
                PasswordHash = updated.PasswordHash,
                Role = updated.Role
            };
            AuthStateChanged?.Invoke();
        }
    }
}
