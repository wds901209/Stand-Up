using StandUp.Core.Interfaces;
using StandUp.Core.Services;
using StandUp.Data.Entities;
using StandUp.Data.Repositories;

namespace StandUp.App.ViewModels;

public class SettingsViewModel : ViewModelBase
{
    private readonly UserConfigRepository _configRepo;
    private readonly ITimerService _timerService;
    private readonly PinService _pinService;
    private UserConfig? _config;

    private int _workDuration;
    private int _squatCount;
    private int _restDuration;
    private int _cameraIndex;
    private int _maxPausePerDay;
    private bool _autoStart;
    private string _newPin = string.Empty;
    private string _statusMessage = string.Empty;

    public int WorkDuration { get => _workDuration; set => SetField(ref _workDuration, value); }
    public int SquatCount { get => _squatCount; set => SetField(ref _squatCount, value); }
    public int RestDuration { get => _restDuration; set => SetField(ref _restDuration, value); }
    public int CameraIndex { get => _cameraIndex; set => SetField(ref _cameraIndex, value); }
    public int MaxPausePerDay { get => _maxPausePerDay; set => SetField(ref _maxPausePerDay, value); }
    public bool AutoStart { get => _autoStart; set => SetField(ref _autoStart, value); }
    public string NewPin { get => _newPin; set => SetField(ref _newPin, value); }
    public string StatusMessage { get => _statusMessage; set => SetField(ref _statusMessage, value); }

    public SettingsViewModel(UserConfigRepository configRepo, ITimerService timerService, IPinService pinService)
    {
        _configRepo = configRepo;
        _timerService = timerService;
        _pinService = (PinService)pinService;
    }

    public async Task LoadAsync()
    {
        _config = await _configRepo.GetOrCreateAsync();
        WorkDuration = _config.WorkDurationMin;
        SquatCount = _config.SquatCount;
        RestDuration = _config.RestDurationMin;
        CameraIndex = _config.CameraIndex;
        MaxPausePerDay = _config.MaxPausePerDay;
        AutoStart = _config.AutoStart;
    }

    public async Task<bool> SaveAsync()
    {
        if (_config == null) return false;
        if (WorkDuration is < 10 or > 120)
        {
            StatusMessage = "工作時長必須介於 10～120 分鐘";
            return false;
        }
        if (SquatCount is < 1 or > 20)
        {
            StatusMessage = "深蹲次數必須介於 1～20";
            return false;
        }

        _config.WorkDurationMin = WorkDuration;
        _config.SquatCount = SquatCount;
        _config.RestDurationMin = RestDuration;
        _config.CameraIndex = CameraIndex;
        _config.MaxPausePerDay = MaxPausePerDay;
        _config.AutoStart = AutoStart;

        if (!string.IsNullOrWhiteSpace(NewPin))
        {
            if (NewPin.Length < 4 || NewPin.Length > 8 || !NewPin.All(char.IsDigit))
            {
                StatusMessage = "PIN 碼必須為 4～8 位數字";
                return false;
            }
            _pinService.SetPin(NewPin);
            _config.PinHash = _pinService.GetHash() ?? string.Empty;
        }

        await _configRepo.SaveAsync(_config);

        _timerService.SetDuration(TimeSpan.FromMinutes(WorkDuration));
        _timerService.SetMaxPausePerDay(MaxPausePerDay);

        StatusMessage = "設定已儲存";
        return true;
    }
}
