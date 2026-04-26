using StandUp.Core.Interfaces;
using Microsoft.Win32;

namespace StandUp.Core.Services;

public class TimerService : ITimerService, IDisposable
{
    private System.Threading.Timer? _timer;
    private TimeSpan _duration = TimeSpan.FromMinutes(50);
    private TimeSpan _remaining;
    private TimerState _state = TimerState.Idle;

    private int _pauseUsedToday = 0;
    private int _maxPausePerDay = 2;
    private DateTime _lastPauseReset = DateTime.Today;

    public TimerState State => _state;
    public TimeSpan Remaining => _remaining;
    public int PauseUsedToday => _pauseUsedToday;
    public int MaxPausePerDay => _maxPausePerDay;

    public event EventHandler? TimerElapsed;
    public event EventHandler<TimeSpan>? Tick;

    public TimerService()
    {
        _remaining = _duration;
        SystemEvents.PowerModeChanged += OnPowerModeChanged;
    }

    public void Start()
    {
        if (_state is TimerState.Running or TimerState.Locked) return;
        _state = TimerState.Running;
        _timer?.Dispose();
        _timer = new System.Threading.Timer(OnTick, null, 1000, 1000);
    }

    public void Pause()
    {
        if (_state != TimerState.Running) return;
        ResetDailyPauseCountIfNeeded();
        if (_pauseUsedToday >= _maxPausePerDay) return;

        _pauseUsedToday++;
        _state = TimerState.Paused;
        _timer?.Change(Timeout.Infinite, Timeout.Infinite);
    }

    public void Resume()
    {
        if (_state != TimerState.Paused) return;
        _state = TimerState.Running;
        _timer?.Change(1000, 1000);
    }

    public void Reset()
    {
        _timer?.Change(Timeout.Infinite, Timeout.Infinite);
        _remaining = _duration;
        _state = TimerState.Idle;
    }

    public void SetDuration(TimeSpan duration)
    {
        _duration = duration;
        _remaining = duration;
    }

    public void SetMaxPausePerDay(int max) => _maxPausePerDay = max;

    private void OnTick(object? state)
    {
        _remaining = _remaining.Subtract(TimeSpan.FromSeconds(1));
        Tick?.Invoke(this, _remaining);

        if (_remaining <= TimeSpan.Zero)
        {
            _timer?.Change(Timeout.Infinite, Timeout.Infinite);
            _state = TimerState.Locked;
            TimerElapsed?.Invoke(this, EventArgs.Empty);
        }
    }

    private void OnPowerModeChanged(object sender, PowerModeChangedEventArgs e)
    {
        if (e.Mode == PowerModes.Suspend && _state == TimerState.Running)
            _timer?.Change(Timeout.Infinite, Timeout.Infinite);
        else if (e.Mode == PowerModes.Resume && _state == TimerState.Running)
            _timer?.Change(1000, 1000);
    }

    private void ResetDailyPauseCountIfNeeded()
    {
        if (_lastPauseReset < DateTime.Today)
        {
            _pauseUsedToday = 0;
            _lastPauseReset = DateTime.Today;
        }
    }

    public void Dispose()
    {
        SystemEvents.PowerModeChanged -= OnPowerModeChanged;
        _timer?.Dispose();
    }
}
