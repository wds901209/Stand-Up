using System.Windows;
using StandUp.App.ViewModels;

namespace StandUp.App.Views;

public partial class StatsWindow : Window
{
    public StatsWindow(StatsViewModel vm)
    {
        InitializeComponent();
        DataContext = vm;
        Loaded += async (_, _) => await vm.LoadAsync();
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Close();
}
