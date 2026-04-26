namespace StandUp.Core.Interfaces;

public interface IPinService
{
    bool HasPin { get; }
    bool IsLockedOut { get; }
    DateTime? LockoutUntil { get; }

    void SetPin(string pin);
    bool VerifyPin(string pin);
    void ResetFailedAttempts();
}
