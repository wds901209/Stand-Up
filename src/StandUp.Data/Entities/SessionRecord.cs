namespace StandUp.Data.Entities;

public class SessionRecord
{
    public int Id { get; set; }
    public DateTime TriggerTime { get; set; }
    public DateTime? CompletedTime { get; set; }
    public int RequiredCount { get; set; }
    public int CompletedCount { get; set; }
    public SessionStatus Status { get; set; }
    public int? DurationSec { get; set; }
    public string? Note { get; set; }
}

public enum SessionStatus { Completed, Skipped, PinOverride, Interrupted }
