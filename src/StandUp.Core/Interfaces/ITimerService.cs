namespace StandUp.Core.Interfaces;

public interface ITimerService
{
    TimerState State { get; }
    TimeSpan Remaining { get; }
    int PauseUsedToday { get; }
    int MaxPausePerDay { get; }

    event EventHandler? TimerElapsed;
    event EventHandler<TimeSpan>? Tick;

    void Start();
    void Pause();
    void Resume();
    void Reset();
    void SetDuration(TimeSpan duration);
    void SetMaxPausePerDay(int max);
}

public enum TimerState { Idle, Running, Paused, Locked }
