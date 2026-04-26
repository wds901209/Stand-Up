using System.Security.Cryptography;
using System.Text;
using StandUp.Core.Interfaces;

namespace StandUp.Core.Services;

public class PinService : IPinService
{
    private string? _pinHash;
    private int _failedAttempts = 0;
    private DateTime? _lockoutUntil;

    private const int MaxFailedAttempts = 3;
    private const int LockoutMinutes = 10;

    public bool HasPin => !string.IsNullOrEmpty(_pinHash);
    public bool IsLockedOut => _lockoutUntil.HasValue && DateTime.UtcNow < _lockoutUntil.Value;
    public DateTime? LockoutUntil => _lockoutUntil;

    public void SetPin(string pin)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pin);
        _pinHash = HashPin(pin);
        _failedAttempts = 0;
        _lockoutUntil = null;
    }

    public bool VerifyPin(string pin)
    {
        if (IsLockedOut) return false;
        if (!HasPin) return true;

        var hash = HashPin(pin);
        if (hash == _pinHash)
        {
            ResetFailedAttempts();
            return true;
        }

        _failedAttempts++;
        if (_failedAttempts >= MaxFailedAttempts)
            _lockoutUntil = DateTime.UtcNow.AddMinutes(LockoutMinutes);

        return false;
    }

    public void ResetFailedAttempts()
    {
        _failedAttempts = 0;
        _lockoutUntil = null;
    }

    public void LoadHash(string? hash) => _pinHash = hash;

    public string? GetHash() => _pinHash;

    private static string HashPin(string pin)
    {
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(pin));
        return Convert.ToHexString(bytes);
    }
}
