namespace StandUp.Core.Interfaces;

public interface ILockService
{
    bool IsLocked { get; }

    event EventHandler? Locked;
    event EventHandler? Unlocked;

    void Lock();
    void Unlock();
}
