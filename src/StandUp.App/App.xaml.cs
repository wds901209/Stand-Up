using System.Windows;
using System.Windows.Forms;
using Microsoft.Extensions.DependencyInjection;
using StandUp.App.ViewModels;
using StandUp.App.Views;
using StandUp.Core.Interfaces;
using StandUp.Core.Services;
using StandUp.Data;
using StandUp.Data.Entities;
using StandUp.Data.Repositories;
using StandUp.Vision;

namespace StandUp.App;

public partial class App : System.Windows.Application
{
    private ServiceProvider? _services;
    private NotifyIcon? _trayIcon;
    private System.Threading.Timer? _trayUpdateTimer;
    private UserConfig? _currentConfig;

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        _services = BuildServices();
        await InitializeDatabaseAsync();

        _currentConfig = await LoadConfigAsync();

        var timerSvc = _services.GetRequiredService<ITimerService>();
        timerSvc.SetDuration(TimeSpan.FromMinutes(_currentConfig.WorkDurationMin));
        timerSvc.SetMaxPausePerDay(_currentConfig.MaxPausePerDay);

        var pinSvc = (PinService)_services.GetRequiredService<IPinService>();
        pinSvc.LoadHash(_currentConfig.PinHash);

        var lockSvc = _services.GetRequiredService<ILockService>();
        lockSvc.Locked += OnLocked;
        timerSvc.TimerElapsed += (_, _) => lockSvc.Lock();

        SetupAutoStart(_currentConfig.AutoStart);
        SetupTrayIcon(timerSvc);

        timerSvc.Start();
        _trayUpdateTimer = new System.Threading.Timer(
            _ => UpdateTrayText(timerSvc), null, 0, 1000);
    }

    private ServiceProvider BuildServices()
    {
        var sc = new ServiceCollection();
        sc.AddSingleton<AppDbContext>();
        sc.AddSingleton<UserConfigRepository>();
        sc.AddSingleton<SessionRecordRepository>();
        sc.AddSingleton<ITimerService, TimerService>();
        sc.AddSingleton<ILockService, LockService>();
        sc.AddSingleton<IPinService, PinService>();
        sc.AddSingleton<CameraService>();
        sc.AddSingleton<SquatDetector>();
        sc.AddTransient<LockScreenViewModel>();
        sc.AddTransient<SettingsViewModel>();
        sc.AddTransient<StatsViewModel>();
        return sc.BuildServiceProvider();
    }

    private async Task InitializeDatabaseAsync()
    {
        var db = _services!.GetRequiredService<AppDbContext>();
        await db.Database.EnsureCreatedAsync();
    }

    private async Task<UserConfig> LoadConfigAsync()
    {
        var repo = _services!.GetRequiredService<UserConfigRepository>();
        return await repo.GetOrCreateAsync();
    }

    // Called by LockScreenWindow after it renders, to hand off config values to the VM
    public void InitializeLockScreen(LockScreenViewModel vm)
    {
        var cfg = _currentConfig ?? new UserConfig();
        vm.Initialize(
            cfg.SquatCount,
            cfg.CameraIndex,
            cfg.WorkDurationMin,
            cfg.StandUpThreshold,
            cfg.SquatThreshold);
    }

    private void SetupTrayIcon(ITimerService timer)
    {
        _trayIcon = new NotifyIcon
        {
            Text = "Stand Up",
            Visible = true,
            Icon = SystemIcons.Application
        };

        var menu = new ContextMenuStrip();
        menu.Items.Add("暫停計時", null, (_, _) => timer.Pause());
        menu.Items.Add("繼續計時", null, (_, _) => timer.Resume());
        menu.Items.Add("重置計時", null, (_, _) => timer.Reset());
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("統計", null, (_, _) => Dispatcher.InvokeAsync(OpenStats));
        menu.Items.Add("設定", null, (_, _) => Dispatcher.InvokeAsync(OpenSettings));
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("結束", null, (_, _) => Dispatcher.InvokeAsync(RequestExit));

        _trayIcon.ContextMenuStrip = menu;
        _trayIcon.DoubleClick += (_, _) => Dispatcher.InvokeAsync(OpenSettings);
    }

    private void UpdateTrayText(ITimerService timer)
    {
        Dispatcher.InvokeAsync(() =>
        {
            if (_trayIcon == null) return;
            var rem = timer.Remaining;
            _trayIcon.Text = $"Stand Up [{rem:mm\\:ss}]";
        });
    }

    private void OnLocked(object? sender, EventArgs e)
    {
        Dispatcher.InvokeAsync(() =>
        {
            var vm = _services!.GetRequiredService<LockScreenViewModel>();
            var win = new LockScreenWindow(vm);
            win.Show();
        });
    }

    private void OpenStats()
    {
        var vm = _services!.GetRequiredService<StatsViewModel>();
        var win = new StatsWindow(vm);
        win.Show();
    }

    private void OpenSettings()
    {
        var vm = _services!.GetRequiredService<SettingsViewModel>();
        var win = new SettingsWindow(vm);
        if (win.ShowDialog() == true)
            RefreshConfig();
    }

    private async void RefreshConfig()
    {
        _currentConfig = await LoadConfigAsync();
    }

    private void RequestExit()
    {
        var pinSvc = _services!.GetRequiredService<IPinService>();
        if (!pinSvc.HasPin)
        {
            DoExit();
            return;
        }

        var dialog = new PinDialog("請輸入 PIN 碼以結束程式");
        if (dialog.ShowDialog() == true && pinSvc.VerifyPin(dialog.Pin))
            DoExit();
        else
            System.Windows.MessageBox.Show("PIN 碼錯誤或已鎖定", "Stand Up",
                MessageBoxButton.OK, MessageBoxImage.Warning);
    }

    private void DoExit()
    {
        _trayUpdateTimer?.Dispose();
        _trayIcon?.Dispose();
        _services?.Dispose();
        Shutdown();
    }

    private static void SetupAutoStart(bool enable)
    {
        using var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(
            @"SOFTWARE\Microsoft\Windows\CurrentVersion\Run", true);
        if (key == null) return;
        const string appName = "StandUp";
        if (enable)
            key.SetValue(appName, Environment.ProcessPath ?? string.Empty);
        else
            key.DeleteValue(appName, throwOnMissingValue: false);
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _trayUpdateTimer?.Dispose();
        _trayIcon?.Dispose();
        _services?.Dispose();
        base.OnExit(e);
    }
}
