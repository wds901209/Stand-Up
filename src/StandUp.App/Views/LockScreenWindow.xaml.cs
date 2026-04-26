using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using StandUp.App.ViewModels;

namespace StandUp.App.Views;

public partial class LockScreenWindow : Window
{
    private readonly LockScreenViewModel _vm;
    private readonly List<Window> _overlays = new();

    [DllImport("user32.dll")]
    private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter,
        int X, int Y, int cx, int cy, uint uFlags);
    private static readonly IntPtr HwndTopmost = new(-1);
    private const uint SwpNomove = 0x0002;
    private const uint SwpNosize = 0x0001;

    private System.Threading.Timer? _topmostTimer;

    public LockScreenWindow(LockScreenViewModel vm)
    {
        InitializeComponent();
        _vm = vm;
        DataContext = vm;

        vm.UnlockRequested += (_, _) => Dispatcher.InvokeAsync(CloseAll);
        vm.FrameUpdated += (_, bs) => Dispatcher.InvokeAsync(() => CameraImage.Source = bs);
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);

        // Install WM_SYSCOMMAND hook to block Alt+F4 (保留的一個攔截)
        var source = HwndSource.FromHwnd(new WindowInteropHelper(this).Handle);
        source?.AddHook(WndProc);

        // Cover secondary screens
        CreateOverlays();

        // Periodically re-assert topmost in case other windows steal focus
        _topmostTimer = new System.Threading.Timer(_ =>
        {
            Dispatcher.InvokeAsync(() =>
            {
                var hwnd = new WindowInteropHelper(this).Handle;
                SetWindowPos(hwnd, HwndTopmost, 0, 0, 0, 0, SwpNomove | SwpNosize);
            });
        }, null, 500, 500);
    }

    protected override void OnContentRendered(EventArgs e)
    {
        base.OnContentRendered(e);

        // Load config and init detection (config values injected via App)
        var app = (App)System.Windows.Application.Current;
        app.InitializeLockScreen(_vm);
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        const int WmSyscommand = 0x0112;
        const int ScClose = 0xF060;
        const int ScMinimize = 0xF020;
        const int ScMaximize = 0xF030;
        const int ScRestore = 0xF120;

        if (msg == WmSyscommand)
        {
            var cmd = wParam.ToInt32() & 0xFFF0;
            if (cmd is ScClose or ScMinimize or ScMaximize or ScRestore)
            {
                handled = true;
                return IntPtr.Zero;
            }
        }
        return IntPtr.Zero;
    }

    private void CreateOverlays()
    {
        foreach (var screen in System.Windows.Forms.Screen.AllScreens)
        {
            if (screen.Primary) continue;
            try
            {
                var overlay = new OverlayWindow
                {
                    Left = screen.Bounds.X,
                    Top = screen.Bounds.Y,
                    Width = screen.Bounds.Width,
                    Height = screen.Bounds.Height
                };
                overlay.Show();
                _overlays.Add(overlay);
            }
            catch { /* 忽略次螢幕建立失敗 */ }
        }
    }

    private void CloseAll()
    {
        _topmostTimer?.Dispose();
        foreach (var o in _overlays) o.Close();
        _overlays.Clear();
        Close();
    }

    private void PinInput_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == System.Windows.Input.Key.Enter) TryPinConfirm();
    }

    private void PinConfirm_Click(object sender, RoutedEventArgs e) => TryPinConfirm();

    private void TryPinConfirm()
    {
        var pin = PinInput.Password;
        if (!_vm.TryPinUnlock(pin))
        {
            PinInput.Clear();
            _vm.PhaseSubtitle = "PIN 碼錯誤，請再試一次";
        }
    }
}
