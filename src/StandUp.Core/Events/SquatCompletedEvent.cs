namespace StandUp.Core.Events;

public record SquatCompletedEvent(int CompletedCount, int RequiredCount);

public record AllSquatsCompletedEvent(int TotalCount, TimeSpan Duration);
