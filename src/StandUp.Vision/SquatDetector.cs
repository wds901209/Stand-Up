using System.Drawing;
using Emgu.CV;
using Emgu.CV.CvEnum;
using Emgu.CV.Structure;
using Emgu.CV.Util;
using StandUp.Core.Interfaces;
using StandUp.Vision.Models;

namespace StandUp.Vision;

public enum DetectionPhase { Warmup, Positioning, Ready, Active }

public class SquatDetector : ISquatDetector, IDisposable
{
    private readonly CameraService _camera;
    private BackgroundSubtractorMOG2? _bgSubtractor;

    private SquatState _squatState = SquatState.Standing;
    private DetectionPhase _phase = DetectionPhase.Warmup;

    private DateTime _squatStartTime;
    private DateTime _lastSquatTime = DateTime.MinValue;
    private DateTime _phaseEnteredAt;
    private DateTime _personDetectedSince = DateTime.MinValue;
    private DateTime _lastStandingAt = DateTime.MinValue;   // 站立狀態開始時間（用來提示「快蹲」）

    private int _completedCount;
    private bool _detecting;
    private CancellationTokenSource? _cts;
    private bool _disposed;

    private const int MogHistory = 30;
    private const int WarmupFrames = 30;
    private int _frameCount = 0;

    // 連續偵測到人的時間達到此值才算「位置穩定」
    private const double PositionStableSec = 1.5;
    // 站立超過此秒數沒有動作 → 提示
    private const double StandingIdlePromptSec = 5.0;
    // 蹲下但還沒站起來超過此秒數 → 提示再深一點
    private const double SquattingDeepPromptSec = 3.0;

    private double _standThreshold = 0.45;
    private double _squatThreshold = 0.60;
    private const double MinSquatDurationSec = 0.5;
    private const double MinIntervalSec = 1.0;
    private const double MinContourRatio = 0.02;

    public int RequiredCount { get; set; } = 5;
    public int CompletedCount => _completedCount;
    public bool IsDetecting => _detecting;

    public event EventHandler<int>? SquatCompleted;
    public event EventHandler? AllSquatsCompleted;
    public event EventHandler<byte[]>? FrameReady;
    public event EventHandler<DetectionStatus>? StatusChanged;

    public SquatDetector(CameraService camera) => _camera = camera;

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
        _frameCount = 0;
        _squatState = SquatState.Standing;
        _phase = DetectionPhase.Warmup;
        _phaseEnteredAt = DateTime.UtcNow;
        _bgSubtractor = new BackgroundSubtractorMOG2(MogHistory, 16, true);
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
        _squatState = SquatState.Standing;
        _lastSquatTime = DateTime.MinValue;
        _frameCount = 0;
    }

    private async Task DetectionLoop(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested && _detecting)
        {
            try
            {
                using var frame = _camera.GrabFrame();
                if (frame == null) { await Task.Delay(100, ct); continue; }

                _frameCount++;
                var (status, displayFrame) = ProcessFrame(frame);

                StatusChanged?.Invoke(this, status);

                using var display = displayFrame ?? frame.Clone();
                DrawOverlay(display, status);
                var buf = new VectorOfByte();
                CvInvoke.Imencode(".jpg", display, buf);
                FrameReady?.Invoke(this, buf.ToArray());

                await Task.Delay(67, ct);
            }
            catch (OperationCanceledException) { break; }
            catch (Exception) { await Task.Delay(100, ct); }
        }
    }

    private (DetectionStatus status, Mat? display) ProcessFrame(Mat frame)
    {
        if (_bgSubtractor == null)
            return (new DetectionStatus(_phase, false, 0, _squatState, "系統錯誤"), null);

        var mean = CvInvoke.Mean(frame);
        bool lowLight = mean.V0 < 30;

        using var resized = new Mat();
        CvInvoke.Resize(frame, resized, new Size(640, 480));

        // ── 熱機階段：快速學習背景 ──────────────────────────
        bool isWarmup = _frameCount <= WarmupFrames;
        double lr = isWarmup ? 0.1 : -1;

        using var fgMask = new Mat();
        _bgSubtractor.Apply(resized, fgMask, lr);

        using var kernel = CvInvoke.GetStructuringElement(
            ElementShape.Rectangle, new Size(5, 5), new Point(-1, -1));
        CvInvoke.MorphologyEx(fgMask, fgMask, MorphOp.Close, kernel,
            new Point(-1, -1), 2, BorderType.Default, new MCvScalar());
        CvInvoke.MorphologyEx(fgMask, fgMask, MorphOp.Open, kernel,
            new Point(-1, -1), 1, BorderType.Default, new MCvScalar());

        if (isWarmup)
        {
            int remaining = WarmupFrames - _frameCount;
            return (new DetectionStatus(DetectionPhase.Warmup, false, 0, SquatState.Unknown,
                $"正在初始化... 請保持靜止 ({remaining})", lowLight: lowLight), null);
        }

        // ── 找人 ────────────────────────────────────────────
        using var contours = new VectorOfVectorOfPoint();
        CvInvoke.FindContours(fgMask, contours, null,
            RetrType.External, ChainApproxMethod.ChainApproxSimple);

        bool hasPerson = false;
        double normalizedY = 0;
        Rectangle boundingRect = default;

        if (contours.Size > 0)
        {
            int largestIdx = Enumerable.Range(0, contours.Size)
                .OrderByDescending(i => CvInvoke.ContourArea(contours[i])).First();

            double area = CvInvoke.ContourArea(contours[largestIdx]);
            if (area >= 640 * 480 * MinContourRatio)
            {
                boundingRect = CvInvoke.BoundingRectangle(contours[largestIdx]);
                normalizedY = (boundingRect.Y + boundingRect.Height / 2.0) / 480.0;
                hasPerson = true;
            }
        }

        var now = DateTime.UtcNow;

        // ── 確認位置階段 ─────────────────────────────────────
        if (_phase == DetectionPhase.Warmup || _phase == DetectionPhase.Positioning)
        {
            _phase = DetectionPhase.Positioning;

            if (!hasPerson)
            {
                _personDetectedSince = DateTime.MinValue;
                return (new DetectionStatus(_phase, false, normalizedY, SquatState.Unknown,
                    "請站在鏡頭前方", adjustment: "找不到人，請確保全身在鏡頭範圍內",
                    lowLight: lowLight), null);
            }

            // 判斷站立位置是否合理：重心 Y 應在 0.2～0.6 之間
            string? positionHint = GetPositionHint(normalizedY, hasPerson);
            if (positionHint != null)
            {
                _personDetectedSince = DateTime.MinValue;
                return (new DetectionStatus(_phase, true, normalizedY, SquatState.Standing,
                    "調整位置中", adjustment: positionHint, lowLight: lowLight), null);
            }

            // 位置 OK，開始計算穩定時間
            if (_personDetectedSince == DateTime.MinValue)
                _personDetectedSince = now;

            double stableSec = (now - _personDetectedSince).TotalSeconds;
            if (stableSec < PositionStableSec)
            {
                return (new DetectionStatus(_phase, true, normalizedY, SquatState.Standing,
                    $"確認位置中... ({stableSec:F1}/{PositionStableSec:F0} 秒)",
                    lowLight: lowLight), null);
            }

            // 穩定夠久 → 進入 Ready
            _phase = DetectionPhase.Ready;
            _phaseEnteredAt = now;
            _lastStandingAt = now;
        }

        // ── Ready：短暫提示後進入 Active ────────────────────
        if (_phase == DetectionPhase.Ready)
        {
            double readySec = (now - _phaseEnteredAt).TotalSeconds;
            if (readySec < 2.0)
            {
                return (new DetectionStatus(_phase, hasPerson, normalizedY, SquatState.Standing,
                    "準備好了！請開始深蹲", lowLight: lowLight), null);
            }
            _phase = DetectionPhase.Active;
            _lastStandingAt = now;
        }

        // ── Active：偵測深蹲 ─────────────────────────────────
        if (!hasPerson)
        {
            _squatState = SquatState.Standing;
            return (new DetectionStatus(_phase, false, normalizedY, SquatState.Unknown,
                "請回到鏡頭前！", adjustment: "偵測不到你了，請回到鏡頭範圍內",
                lowLight: lowLight, completedCount: _completedCount), null);
        }

        UpdateStateMachine(normalizedY, now);

        string mainMsg;
        string? hint = null;

        if (lowLight)
        {
            mainMsg = "光線不足";
            hint = "請打開燈或移到有光源的地方";
        }
        else if (_squatState == SquatState.Squatting)
        {
            double inSquatSec = (now - _squatStartTime).TotalSeconds;
            if (inSquatSec > SquattingDeepPromptSec)
                hint = "蹲下後請再站直起來，讓重心回到上方";
            mainMsg = $"蹲下中！(Y={normalizedY:F2})";
        }
        else
        {
            // Standing
            double idleSec = _lastStandingAt != DateTime.MinValue
                ? (now - _lastStandingAt).TotalSeconds : 0;

            if (idleSec > StandingIdlePromptSec)
                hint = $"來吧！往下蹲超過橘線（Y>{_squatThreshold:F2}）";

            mainMsg = $"站立 (Y={normalizedY:F2}) → 請往下蹲";
        }

        GC.Collect(0, GCCollectionMode.Optimized);

        return (new DetectionStatus(_phase, true, normalizedY, _squatState,
            mainMsg, adjustment: hint, lowLight: lowLight,
            completedCount: _completedCount,
            standThreshold: _standThreshold, squatThreshold: _squatThreshold,
            boundingRect: boundingRect), null);
    }

    private void UpdateStateMachine(double normalizedY, DateTime now)
    {
        switch (_squatState)
        {
            case SquatState.Standing:
                if (normalizedY > _squatThreshold)
                {
                    _squatState = SquatState.Squatting;
                    _squatStartTime = now;
                }
                else
                {
                    // 更新站立開始時間（用於計算 idle）
                    if (_lastSquatTime != DateTime.MinValue || _completedCount == 0)
                        _lastStandingAt = _lastStandingAt == DateTime.MinValue ? now : _lastStandingAt;
                }
                break;

            case SquatState.Squatting:
                if (normalizedY < _standThreshold)
                {
                    var dur = (now - _squatStartTime).TotalSeconds;
                    var interval = (now - _lastSquatTime).TotalSeconds;
                    if (dur >= MinSquatDurationSec && interval >= MinIntervalSec)
                    {
                        _completedCount++;
                        _lastSquatTime = now;
                        _lastStandingAt = now; // 重置 idle 計時
                        SquatCompleted?.Invoke(this, _completedCount);
                        if (_completedCount >= RequiredCount)
                        {
                            _detecting = false;
                            AllSquatsCompleted?.Invoke(this, EventArgs.Empty);
                        }
                    }
                    _squatState = SquatState.Standing;
                }
                break;
        }
    }

    // 判斷站立位置是否合理，回傳 null 表示 OK
    private string? GetPositionHint(double normalizedY, bool hasPerson)
    {
        if (!hasPerson) return "找不到人，請確保全身在鏡頭範圍內";
        if (normalizedY < 0.20) return "你在鏡頭中的位置太高，請後退或調低鏡頭";
        if (normalizedY > 0.70) return "你在鏡頭中的位置太低，請靠近或調高鏡頭";
        return null;
    }

    private void DrawOverlay(Mat frame, DetectionStatus status)
    {
        if (status.Phase == DetectionPhase.Warmup)
        {
            CvInvoke.PutText(frame, status.Message,
                new Point(10, 30), FontFace.HersheySimplex, 0.7,
                new MCvScalar(0, 165, 255), 2);
            return;
        }

        // 閾值線（Active 時顯示）
        if (status.Phase == DetectionPhase.Active && status.StandThreshold > 0)
        {
            int standLine = (int)(status.StandThreshold * 480);
            int squatLine = (int)(status.SquatThreshold * 480);
            CvInvoke.Line(frame, new Point(0, standLine), new Point(640, standLine),
                new MCvScalar(255, 220, 0), 1);
            CvInvoke.Line(frame, new Point(0, squatLine), new Point(640, squatLine),
                new MCvScalar(0, 100, 255), 2);
            CvInvoke.PutText(frame, $"STAND <{status.StandThreshold:F2}",
                new Point(5, standLine - 4), FontFace.HersheySimplex, 0.4,
                new MCvScalar(255, 220, 0), 1);
            CvInvoke.PutText(frame, $"SQUAT >{status.SquatThreshold:F2}",
                new Point(5, squatLine + 14), FontFace.HersheySimplex, 0.4,
                new MCvScalar(0, 100, 255), 1);
        }

        if (!status.HasPerson) return;

        // 人體邊框
        var rect = status.BoundingRect;
        if (rect.Width > 0)
        {
            var color = status.SquatState == SquatState.Squatting
                ? new MCvScalar(0, 165, 255)
                : new MCvScalar(0, 220, 0);
            CvInvoke.Rectangle(frame, rect, color, 2);

            // 重心點
            var center = new Point(rect.X + rect.Width / 2, rect.Y + rect.Height / 2);
            CvInvoke.Circle(frame, center, 8, color, -1);

            CvInvoke.PutText(frame, $"Y={status.NormalizedY:F3}",
                new Point(center.X + 12, center.Y),
                FontFace.HersheySimplex, 0.6, color, 2);
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        StopDetection();
        _cts?.Dispose();
    }
}

public class DetectionStatus
{
    public DetectionPhase Phase { get; }
    public bool HasPerson { get; }
    public double NormalizedY { get; }
    public SquatState SquatState { get; }
    public string Message { get; }
    public string? Adjustment { get; }   // 需要調整的提示（null = 不顯示）
    public bool LowLight { get; }
    public int CompletedCount { get; }
    public double StandThreshold { get; }
    public double SquatThreshold { get; }
    public Rectangle BoundingRect { get; }

    public DetectionStatus(
        DetectionPhase phase, bool hasPerson, double normalizedY,
        SquatState squatState, string message,
        string? adjustment = null, bool lowLight = false,
        int completedCount = 0,
        double standThreshold = 0, double squatThreshold = 0,
        Rectangle boundingRect = default)
    {
        Phase = phase;
        HasPerson = hasPerson;
        NormalizedY = normalizedY;
        SquatState = squatState;
        Message = message;
        Adjustment = adjustment;
        LowLight = lowLight;
        CompletedCount = completedCount;
        StandThreshold = standThreshold;
        SquatThreshold = squatThreshold;
        BoundingRect = boundingRect;
    }
}
