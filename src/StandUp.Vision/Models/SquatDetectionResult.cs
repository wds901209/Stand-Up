using System.Drawing;
using StandUp.Vision.Models;

namespace StandUp.Vision.Models;

public class SquatDetectionResult
{
    public bool HasPerson { get; init; }
    public double NormalizedY { get; init; }
    public SquatState CurrentState { get; init; }
    public int CompletedCount { get; init; }
    public Rectangle BoundingRect { get; init; }
    public bool LowLight { get; init; }
    public string StatusMessage { get; init; } = string.Empty;
}
