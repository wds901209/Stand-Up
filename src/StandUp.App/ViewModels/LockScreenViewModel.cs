using System.Collections.ObjectModel;
using System.IO;
using System.Windows.Media.Imaging;
using WpfApp = System.Windows.Application;
using WpfBrush = System.Windows.Media.Brush;
using WpfBrushes = System.Windows.Media.Brushes;
using WpfColor = System.Windows.Media.Color;
using WpfSolidBrush = System.Windows.Media.SolidColorBrush;
using StandUp.Core.Interfaces;
using StandUp.Data.Entities;
using StandUp.Data.Repositories;
using StandUp.Vision;
using StandUp.Vision.Models;

namespace StandUp.App.ViewModels;

public class LockScreenViewModel : ViewModelBase
{
    private readonly ILockService _lockService;
    private readonly ITimerService _timerService;
    private readonly IPinService _pinService;
    private readonly SessionRecordRepository _sessionRepo;
    private readonly SquatDetector _detector;
    private readonly CameraService _camera;

    private int _requiredCount = 5;
    private int _completedCount;
    private int _workDurationMin = 50;
    private DateTime _triggerTime;

    // ── UI 狀態 ──────────────────────────────────────────
    private string _phaseTitle = "";
    private string _phaseSubtitle = "";
    private string _adjustmentHint = "";
    private bool _showAdjustmentHint;
    private WpfBrush _phaseTitleColor = WpfBrushes.White;
    private bool _cameraAvailable;
    private bool _showPinFallback;
    private string _debugText = "";
    private string _progressText = "深蹲進度：0 / 5";
    private DetectionPhase _currentPhase = DetectionPhase.Warmup;

    public string PhaseTitle         { get => _phaseTitle;          set => SetField(ref _phaseTitle, value); }
    public string PhaseSubtitle      { get => _phaseSubtitle;       set => SetField(ref _phaseSubtitle, value); }
    public string AdjustmentHint     { get => _adjustmentHint;      set => SetField(ref _adjustmentHint, value); }
    public bool ShowAdjustmentHint   { get => _showAdjustmentHint;  set => SetField(ref _showAdjustmentHint, value); }
    public WpfBrush PhaseTitleColor  { get => _phaseTitleColor;     set => SetField(ref _phaseTitleColor, value); }
    public bool CameraAvailable      { get => _cameraAvailable;     set => SetField(ref _cameraAvailable, value); }
    public bool ShowPinFallback      { get => _showPinFallback;     set => SetField(ref _showPinFallback, value); }
    public string DebugText          { get => _debugText;           set => SetField(ref _debugText, value); }
    public string ProgressText       { get => _progressText;        set => SetField(ref _progressText, value); }

    public int RequiredCount
    {
        get => _requiredCount;
        set { SetField(ref _requiredCount, value); RebuildDots(); UpdateProgressText(0); }
    }
    public int CompletedCount
    {
        get => _completedCount;
        set { SetField(ref _completedCount, value); UpdateDots(value); UpdateProgressText(value); }
    }

    public ObservableCollection<DotState> DotStates { get; } = new();

    public event EventHandler? UnlockRequested;
    public event EventHandler<BitmapSource>? FrameUpdated;

    public LockScreenViewModel(
        ILockService lockService, ITimerService timerService,
        IPinService pinService, SessionRecordRepository sessionRepo,
        SquatDetector detector, CameraService camera)
    {
        _lockService = lockService;
        _timerService = timerService;
        _pinService = pinService;
        _sessionRepo = sessionRepo;
        _detector = detector;
        _camera = camera;
    }

    public void Initialize(int requiredCount, int cameraIndex, int workDurationMin,
        double standThreshold, double squatThreshold)
    {
        _triggerTime = DateTime.UtcNow;
        _workDurationMin = workDurationMin;
        RequiredCount = requiredCount;
        CompletedCount = 0;

        _detector.RequiredCount = requiredCount;
        _detector.Configure(standThreshold, squatThreshold);
        _detector.SquatCompleted += OnSquatCompleted;
        _detector.AllSquatsCompleted += OnAllSquatsCompleted;
        _detector.FrameReady += OnFrameReady;
        _detector.StatusChanged += OnStatusChanged;

        PhaseTitle = "正在初始化...";
        PhaseSubtitle = "請保持站立靜止";
        PhaseTitleColor = WpfBrushes.Orange;

        CameraAvailable = _camera.TryOpen(cameraIndex);
        if (CameraAvailable)
        {
            _detector.StartDetection();
            ShowPinFallback = false;
        }
        else
        {
            ShowPinFallback = true;
            PhaseTitle = "攝影機不可用";
            PhaseSubtitle = "請輸入 PIN 碼解鎖";
            PhaseTitleColor = WpfBrushes.OrangeRed;
        }
    }

    private void OnStatusChanged(object? sender, DetectionStatus status)
    {
        WpfApp.Current.Dispatcher.InvokeAsync(() => ApplyStatus(status));
    }

    private void ApplyStatus(DetectionStatus status)
    {
        bool phaseChanged = status.Phase != _currentPhase;
        _currentPhase = status.Phase;

        switch (status.Phase)
        {
            case DetectionPhase.Warmup:
                PhaseTitle = "初始化背景中";
                PhaseSubtitle = status.Message;
                PhaseTitleColor = WpfBrushes.Orange;
                break;

            case DetectionPhase.Positioning:
                if (!status.HasPerson)
                {
                    PhaseTitle = "請站到鏡頭前";
                    PhaseSubtitle = "";
                    PhaseTitleColor = WpfBrushes.OrangeRed;
                }
                else if (status.Adjustment != null)
                {
                    PhaseTitle = "調整位置";
                    PhaseSubtitle = status.Adjustment;
                    PhaseTitleColor = WpfBrushes.Orange;
                }
                else
                {
                    PhaseTitle = "確認位置中...";
                    PhaseSubtitle = status.Message;
                    PhaseTitleColor = new WpfSolidBrush(WpfColor.FromRgb(100, 200, 255));
                }
                break;

            case DetectionPhase.Ready:
                PhaseTitle = "準備好了！";
                PhaseSubtitle = "請開始深蹲";
                PhaseTitleColor = new WpfSolidBrush(WpfColor.FromRgb(100, 230, 100));
                break;

            case DetectionPhase.Active:
                if (!status.HasPerson)
                {
                    PhaseTitle = "請回到鏡頭前！";
                    PhaseSubtitle = "";
                    PhaseTitleColor = WpfBrushes.OrangeRed;
                }
                else if (status.LowLight)
                {
                    PhaseTitle = "光線不足";
                    PhaseSubtitle = "請打開燈或移到明亮的地方";
                    PhaseTitleColor = WpfBrushes.Orange;
                }
                else
                {
                    bool isSquatting = status.SquatState == SquatState.Squatting;
                    PhaseTitle = isSquatting ? "蹲下中！" : "站立";
                    PhaseSubtitle = status.Message;
                    PhaseTitleColor = isSquatting
                        ? new WpfSolidBrush(WpfColor.FromRgb(255, 165, 0))
                        : new WpfSolidBrush(WpfColor.FromRgb(100, 230, 100));
                }
                break;
        }

        // 調整提示（位置錯誤或動作提示）
        if (status.Adjustment != null && status.Phase == DetectionPhase.Active)
        {
            AdjustmentHint = status.Adjustment;
            ShowAdjustmentHint = true;
        }
        else
        {
            ShowAdjustmentHint = false;
        }

        // Debug bar
        string personIcon = status.HasPerson ? "✓" : "✗";
        DebugText = $"人:{personIcon}  Y={status.NormalizedY:F3}  {status.SquatState}  [{status.Phase}]";
    }

    private void OnSquatCompleted(object? sender, int count)
    {
        WpfApp.Current.Dispatcher.InvokeAsync(() =>
        {
            CompletedCount = count;
            PhaseSubtitle = count < RequiredCount
                ? $"完成 {count}/{RequiredCount}，繼續！"
                : "全部完成！";
        });
    }

    private async void OnAllSquatsCompleted(object? sender, EventArgs e)
    {
        var duration = (int)(DateTime.UtcNow - _triggerTime).TotalSeconds;
        await SaveSessionAsync(SessionStatus.Completed, duration);
        await WpfApp.Current.Dispatcher.InvokeAsync(RequestUnlock);
    }

    private void OnFrameReady(object? sender, byte[] jpegBytes)
    {
        try
        {
            var bmp = new BitmapImage();
            bmp.BeginInit();
            bmp.StreamSource = new MemoryStream(jpegBytes);
            bmp.CacheOption = BitmapCacheOption.OnLoad;
            bmp.EndInit();
            bmp.Freeze();
            WpfApp.Current.Dispatcher.InvokeAsync(() => FrameUpdated?.Invoke(this, bmp));
        }
        catch { }
    }

    public bool TryPinUnlock(string pin)
    {
        if (!_pinService.VerifyPin(pin)) return false;
        _ = SaveSessionAsync(SessionStatus.PinOverride, 0);
        RequestUnlock();
        return true;
    }

    private void RequestUnlock()
    {
        Cleanup();
        _lockService.Unlock();
        _timerService.SetDuration(TimeSpan.FromMinutes(_workDurationMin));
        _timerService.Reset();
        _timerService.Start();
        UnlockRequested?.Invoke(this, EventArgs.Empty);
    }

    private async Task SaveSessionAsync(SessionStatus status, int durationSec)
    {
        await _sessionRepo.AddAsync(new SessionRecord
        {
            TriggerTime = _triggerTime,
            CompletedTime = status == SessionStatus.Completed ? DateTime.UtcNow : null,
            RequiredCount = RequiredCount,
            CompletedCount = CompletedCount,
            Status = status,
            DurationSec = durationSec,
            Note = CameraAvailable ? null : "CameraUnavailable"
        });
    }

    private void Cleanup()
    {
        _detector.SquatCompleted -= OnSquatCompleted;
        _detector.AllSquatsCompleted -= OnAllSquatsCompleted;
        _detector.FrameReady -= OnFrameReady;
        _detector.StatusChanged -= OnStatusChanged;
        _detector.StopDetection();
        _camera.Close();
    }

    private void RebuildDots()
    {
        DotStates.Clear();
        for (int i = 0; i < _requiredCount; i++)
            DotStates.Add(new DotState());
    }

    private void UpdateDots(int completed)
    {
        for (int i = 0; i < DotStates.Count; i++)
            DotStates[i].Color = i < completed ? WpfBrushes.LimeGreen : WpfBrushes.DimGray;
    }

    private void UpdateProgressText(int completed)
        => ProgressText = $"深蹲進度：{completed} / {_requiredCount}";
}
