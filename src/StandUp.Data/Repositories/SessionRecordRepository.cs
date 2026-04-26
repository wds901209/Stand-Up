using Microsoft.EntityFrameworkCore;
using StandUp.Data.Entities;

namespace StandUp.Data.Repositories;

public class SessionRecordRepository
{
    private readonly AppDbContext _db;

    public SessionRecordRepository(AppDbContext db) => _db = db;

    public async Task AddAsync(SessionRecord record)
    {
        _db.SessionRecords.Add(record);
        await _db.SaveChangesAsync();
    }

    public async Task<List<SessionRecord>> GetTodayAsync()
    {
        var today = DateTime.Today;
        return await _db.SessionRecords
            .Where(r => r.TriggerTime >= today)
            .OrderByDescending(r => r.TriggerTime)
            .ToListAsync();
    }

    public async Task<StatsDto> GetStatsAsync()
    {
        var today = DateTime.Today;
        var weekStart = today.AddDays(-(int)today.DayOfWeek);

        var todayCompleted = await _db.SessionRecords
            .CountAsync(r => r.TriggerTime >= today && r.Status == SessionStatus.Completed);

        var weekRecords = await _db.SessionRecords
            .Where(r => r.TriggerTime >= weekStart)
            .ToListAsync();

        double weekRate = weekRecords.Count == 0 ? 0
            : (double)weekRecords.Count(r => r.Status == SessionStatus.Completed) / weekRecords.Count * 100;

        int totalSquats = await _db.SessionRecords.SumAsync(r => r.CompletedCount);

        int streak = await CalculateStreakAsync();

        return new StatsDto
        {
            TodayCompleted = todayCompleted,
            WeekCompletionRate = Math.Round(weekRate, 1),
            StreakDays = streak,
            TotalSquats = totalSquats
        };
    }

    private async Task<int> CalculateStreakAsync()
    {
        var dates = await _db.SessionRecords
            .Where(r => r.Status == SessionStatus.Completed)
            .Select(r => r.TriggerTime.Date)
            .Distinct()
            .OrderByDescending(d => d)
            .ToListAsync();

        int streak = 0;
        var check = DateTime.Today;
        foreach (var d in dates)
        {
            if (d == check)
            {
                streak++;
                check = check.AddDays(-1);
            }
            else break;
        }
        return streak;
    }
}

public record StatsDto(
    int TodayCompleted,
    double WeekCompletionRate,
    int StreakDays,
    int TotalSquats)
{
    public StatsDto() : this(0, 0, 0, 0) { }
}
