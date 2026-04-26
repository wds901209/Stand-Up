using System.Drawing;
using Emgu.CV;
using Emgu.CV.CvEnum;
using Emgu.CV.Structure;
using Emgu.CV.Util;
using StandUp.Core.Interfaces;
using StandUp.Vision.Models;

namespace StandUp.Vision;

public class SquatDetector : ISquatDetector, IDisposable
{
    private readonly CameraService _camera;
    private BackgroundSubtractorMOG2? _bgSubtractor;

    private SquatState _currentState = SquatState.Standing;
    private DateTime _squatStartTime;
    private DateTime _lastSquatTime = DateTime.MinValue;
    private int _completedCount;
    private bool _detecting;
    private CancellationTokenSource? _cts;
    private bool _disposed;

    private double _standThreshold = 0.45;
    private double _squatThreshold = 0.60;
    private const double MinSquatDurationSec = 0.5;
    private const double MinIntervalSec = 1.0;
    private const int MinContourArea = 5000;

    public int RequiredCount { get; set; } = 5;
    public int CompletedCount => _completedCount;
    public bool IsDetecting => _detecting;

    public event EventHandler<int>? SquatCompleted;
    public event EventHandler? AllSquatsCompleted;

    // Expose current frame (JPEG bytes) for UI display
    public event EventHandler<byte[]>? FrameReady;

    public SquatDetector(CameraService camera)
    {
        _camera = camera;
    }

    public void Configure(double standThreshold, double squatThreshold)
    {
        _standThreshold = standThreshold;
        _squatThreshold = squatThreshold;
    }

    public void StartDetection()
    {
        if (_detecting) return;
        _detecting = true;
        _completedCount = 0;
        _currentState = SquatState.Standing;
        _bgSubtractor = new BackgroundSubtractorMOG2(500, 16, true);
        _cts = new CancellationTokenSource();
        Task.Run(() => DetectionLoop(_cts.Token));
    }

    public void StopDetection()
    {
        _detecting = false;
        _cts?.Cancel();
        _bgSubtractor?.Dispose();
        _bgSubtractor = null;
    }

    public void Reset()
    {
        _completedCount = 0;
        _currentState = SquatState.Standing;
        _lastSquatTime = DateTime.MinValue;
    }

    private async Task DetectionLoop(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested && _detecting)
        {
            try
            {
                using var frame = _camera.GrabFrame();
                if (frame == null)
                {
                    await Task.Delay(100, ct);
                    continue;
                }

                var result = ProcessFrame(frame);

                // Encode frame as JPEG and notify UI
                using var display = frame.Clone();
                DrawOverlay(display, result);
                var buf = new Emgu.CV.Util.VectorOfByte();
                CvInvoke.Imencode(".jpg", display, buf);
                FrameReady?.Invoke(this, buf.ToArray());

                // ~15 FPS
                await Task.Delay(67, ct);
            }
            catch (OperationCanceledException) { break; }
            catch (Exception) { await Task.Delay(100, ct); }
        }
    }

    private SquatDetectionResult ProcessFrame(Mat frame)
    {
        if (_bgSubtractor == null)
            return new SquatDetectionResult { HasPerson = false };

        // Check lighting
        var mean = CvInvoke.Mean(frame);
        bool lowLight = mean.V0 < 30;

        using var resized = new Mat();
        CvInvoke.Resize(frame, resized, new Size(640, 480));

        using var fgMask = new Mat();
        _bgSubtractor.Apply(resized, fgMask);

        using var kernel = CvInvoke.GetStructuringElement(
            ElementShape.Rectangle, new Size(5, 5), new Point(-1, -1));
        CvInvoke.MorphologyEx(fgMask, fgMask, MorphOp.Close, kernel,
            new Point(-1, -1), 2, BorderType.Default, new MCvScalar());

        using var contours = new VectorOfVectorOfPoint();
        CvInvoke.FindContours(fgMask, contours, null,
            RetrType.External, ChainApproxMethod.ChainApproxSimple);

        if (contours.Size == 0)
            return new SquatDetectionResult { HasPerson = false, LowLight = lowLight, StatusMessage = "請站在鏡頭前方" };

        int largestIdx = Enumerable.Range(0, contours.Size)
            .OrderByDescending(i => CvInvoke.ContourArea(contours[i]))
            .First();

        var boundingRect = CvInvoke.BoundingRectangle(contours[largestIdx]);

        if (boundingRect.Width * boundingRect.Height < MinContourArea)
            return new SquatDetectionResult { HasPerson = false, LowLight = lowLight, StatusMessage = "請站在鏡頭前方" };

        double centroidY = boundingRect.Y + boundingRect.Height / 2.0;
        double normalizedY = centroidY / 480.0;

        UpdateStateMachine(normalizedY);

        string status = _currentState == SquatState.Squatting ? "蹲下中..." : "請緩慢完成深蹲動作";
        if (lowLight) status = "光線不足，請調整環境光源";

        GC.Collect(0, GCCollectionMode.Optimized);

        return new SquatDetectionResult
        {
            HasPerson = true,
            NormalizedY = normalizedY,
            CurrentState = _currentState,
            CompletedCount = _completedCount,
            BoundingRect = boundingRect,
            LowLight = lowLight,
            StatusMessage = status
        };
    }

    private void UpdateStateMachine(double normalizedY)
    {
        var now = DateTime.UtcNow;
        switch (_currentState)
        {
            case SquatState.Standing:
                if (normalizedY > _squatThreshold)
                {
                    _currentState = SquatState.Squatting;
                    _squatStartTime = now;
                }
                break;

            case SquatState.Squatting:
                if (normalizedY < _standThreshold)
                {
                    var squatDuration = (now - _squatStartTime).TotalSeconds;
                    var interval = (now - _lastSquatTime).TotalSeconds;
                    if (squatDuration >= MinSquatDurationSec && interval >= MinIntervalSec)
                    {
                        _completedCount++;
                        _lastSquatTime = now;
                        SquatCompleted?.Invoke(this, _completedCount);

                        if (_completedCount >= RequiredCount)
                        {
                            _detecting = false;
                            AllSquatsCompleted?.Invoke(this, EventArgs.Empty);
                        }
                    }
                    _currentState = SquatState.Standing;
                }
                break;
        }
    }

    private void DrawOverlay(Mat frame, SquatDetectionResult result)
    {
        if (!result.HasPerson) return;
        var rect = result.BoundingRect;
        CvInvoke.Rectangle(frame, rect, new MCvScalar(0, 255, 0), 2);
        CvInvoke.PutText(frame, $"Y: {result.NormalizedY:F2}",
            new Point(rect.X, rect.Y - 10),
            FontFace.HersheySimplex, 0.6, new MCvScalar(0, 255, 0), 2);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        StopDetection();
        _cts?.Dispose();
    }
}
