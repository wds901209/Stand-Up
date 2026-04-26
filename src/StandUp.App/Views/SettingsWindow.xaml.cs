using System.Windows;
using StandUp.App.ViewModels;

namespace StandUp.App.Views;

public partial class SettingsWindow : Window
{
    private readonly SettingsViewModel _vm;

    public SettingsWindow(SettingsViewModel vm)
    {
        InitializeComponent();
        _vm = vm;
        DataContext = vm;
        Loaded += async (_, _) => await vm.LoadAsync();
    }

    private void PinBox_PasswordChanged(object sender, RoutedEventArgs e)
        => _vm.NewPin = PinBox.Password;

    private async void Save_Click(object sender, RoutedEventArgs e)
    {
        if (await _vm.SaveAsync())
            Close();
    }

    private void Cancel_Click(object sender, RoutedEventArgs e) => Close();
}
