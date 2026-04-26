namespace StandUp.Core.Interfaces;

public interface ISquatDetector
{
    int RequiredCount { get; set; }
    int CompletedCount { get; }
    bool IsDetecting { get; }

    event EventHandler<int>? SquatCompleted;
    event EventHandler? AllSquatsCompleted;

    void StartDetection();
    void StopDetection();
    void Reset();
}
