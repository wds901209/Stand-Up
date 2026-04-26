using StandUp.Core.Interfaces;

namespace StandUp.Core.Services;

public class LockService : ILockService
{
    private bool _isLocked;

    public bool IsLocked => _isLocked;

    public event EventHandler? Locked;
    public event EventHandler? Unlocked;

    public void Lock()
    {
        if (_isLocked) return;
        _isLocked = true;
        Locked?.Invoke(this, EventArgs.Empty);
    }

    public void Unlock()
    {
        if (!_isLocked) return;
        _isLocked = false;
        Unlocked?.Invoke(this, EventArgs.Empty);
    }
}
