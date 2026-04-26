using StandUp.Data.Repositories;

namespace StandUp.App.ViewModels;

public class StatsViewModel : ViewModelBase
{
    private readonly SessionRecordRepository _sessionRepo;

    private int _todayCompleted;
    private double _weekRate;
    private int _streakDays;
    private int _totalSquats;

    public int TodayCompleted { get => _todayCompleted; set => SetField(ref _todayCompleted, value); }
    public double WeekCompletionRate { get => _weekRate; set => SetField(ref _weekRate, value); }
    public int StreakDays { get => _streakDays; set => SetField(ref _streakDays, value); }
    public int TotalSquats { get => _totalSquats; set => SetField(ref _totalSquats, value); }

    public StatsViewModel(SessionRecordRepository sessionRepo)
    {
        _sessionRepo = sessionRepo;
    }

    public async Task LoadAsync()
    {
        var stats = await _sessionRepo.GetStatsAsync();
        TodayCompleted = stats.TodayCompleted;
        WeekCompletionRate = stats.WeekCompletionRate;
        StreakDays = stats.StreakDays;
        TotalSquats = stats.TotalSquats;
    }
}
