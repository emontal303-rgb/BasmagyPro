using System.Security.Cryptography;
using System.Text;
using BasmagyPro.Domain.Entities;
using BasmagyPro.Domain.Enums;
using BasmagyPro.Infrastructure.Persistence;

namespace BasmagyPro.Desktop.Services;

public class AuthService
{
    private readonly BasmagyDbContext _db;

    public AppUser? CurrentUser { get; private set; }
    public bool IsLoggedIn => CurrentUser != null;
    public bool IsAdmin => CurrentUser?.Role == UserRole.Admin;
    public string CurrentUsername => CurrentUser?.Username ?? "غير مسجل";
    public string CurrentRoleDisplay => CurrentUser?.Role == UserRole.Admin ? "مدير النظام" : "مستخدم";

    public event Action? AuthStateChanged;

    public AuthService(BasmagyDbContext db)
    {
        _db = db;
    }

    public static string HashPassword(string password)
    {
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(password));
        return Convert.ToHexString(bytes);
    }

    public bool Login(string username, string password)
    {
        var hash = HashPassword(password);
        var user = _db.AppUsers.FirstOrDefault(u =>
            u.Username.ToLower() == username.Trim().ToLower() && u.PasswordHash == hash);

        if (user == null)
            return false;

        CurrentUser = user;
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
            CurrentUser = updated;
            AuthStateChanged?.Invoke();
        }
    }
}
