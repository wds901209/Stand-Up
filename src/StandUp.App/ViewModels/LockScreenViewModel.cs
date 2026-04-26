using System.Collections.ObjectModel;
using System.IO;
using System.Windows;
using System.Windows.Media.Imaging;
using StandUp.Core.Interfaces;
using StandUp.Data.Entities;
using StandUp.Data.Repositories;
using StandUp.Vision;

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
    private string _statusMessage = "請緩慢完成深蹲動作";
    private string _progressText = "深蹲進度：0 / 5";
    private bool _cameraAvailable;
    private bool _showPinFallback;
    private DateTime _triggerTime;
    private int _workDurationMin = 50;

    public int RequiredCount
    {
        get => _requiredCount;
        set { SetField(ref _requiredCount, value); RebuildDots(); UpdateProgressText(); }
    }

    public int CompletedCount
    {
        get => _completedCount;
        set { SetField(ref _completedCount, value); UpdateDots(value); UpdateProgressText(); }
    }

    public string StatusMessage { get => _statusMessage; set => SetField(ref _statusMessage, value); }
    public string ProgressText { get => _progressText; set => SetField(ref _progressText, value); }
    public bool CameraAvailable { get => _cameraAvailable; set => SetField(ref _cameraAvailable, value); }
    public bool ShowPinFallback { get => _showPinFallback; set => SetField(ref _showPinFallback, value); }
    public ObservableCollection<DotState> DotStates { get; } = new();

    public event EventHandler? UnlockRequested;
    public event EventHandler<BitmapSource>? FrameUpdated;

    public LockScreenViewModel(
        ILockService lockService,
        ITimerService timerService,
        IPinService pinService,
        SessionRecordRepository sessionRepo,
        SquatDetector detector,
        CameraService camera)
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

        CameraAvailable = _camera.TryOpen(cameraIndex);
        if (CameraAvailable)
        {
            _detector.StartDetection();
            ShowPinFallback = false;
        }
        else
        {
            ShowPinFallback = true;
            StatusMessage = "攝影機不可用，請輸入 PIN 碼解鎖";
        }
    }

    private void OnSquatCompleted(object? sender, int count)
    {
        System.Windows.Application.Current.Dispatcher.InvokeAsync(() =>
        {
            CompletedCount = count;
            StatusMessage = count < RequiredCount ? $"完成 {count}/{RequiredCount}！繼續！" : "全部完成！";
        });
    }

    private async void OnAllSquatsCompleted(object? sender, EventArgs e)
    {
        var duration = (int)(DateTime.UtcNow - _triggerTime).TotalSeconds;
        await SaveSessionAsync(SessionStatus.Completed, duration);
        System.Windows.Application.Current.Dispatcher.InvokeAsync(RequestUnlock);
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
            System.Windows.Application.Current.Dispatcher.InvokeAsync(
                () => FrameUpdated?.Invoke(this, bmp));
        }
        catch { /* ignore frame decode errors */ }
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
        var record = new SessionRecord
        {
            TriggerTime = _triggerTime,
            CompletedTime = status == SessionStatus.Completed ? DateTime.UtcNow : null,
            RequiredCount = RequiredCount,
            CompletedCount = CompletedCount,
            Status = status,
            DurationSec = durationSec,
            Note = CameraAvailable ? null : "CameraUnavailable"
        };
        await _sessionRepo.AddAsync(record);
    }

    private void Cleanup()
    {
        _detector.SquatCompleted -= OnSquatCompleted;
        _detector.AllSquatsCompleted -= OnAllSquatsCompleted;
        _detector.FrameReady -= OnFrameReady;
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
            DotStates[i].Color = i < completed
                ? System.Windows.Media.Brushes.LimeGreen
                : System.Windows.Media.Brushes.DimGray;
    }

    private void UpdateProgressText()
        => ProgressText = $"深蹲進度：{_completedCount} / {_requiredCount}";
}
