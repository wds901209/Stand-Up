namespace StandUp.Data.Entities;

public class UserConfig
{
    public int Id { get; set; }
    public int WorkDurationMin { get; set; } = 50;
    public int SquatCount { get; set; } = 5;
    public int RestDurationMin { get; set; } = 5;
    public string PinHash { get; set; } = string.Empty;
    public int CameraIndex { get; set; } = 0;
    public double StandUpThreshold { get; set; } = 0.45;
    public double SquatThreshold { get; set; } = 0.60;
    public bool AutoStart { get; set; } = true;
    public int MaxPausePerDay { get; set; } = 2;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}
