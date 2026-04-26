using System.Windows;

namespace StandUp.App.Views;

public partial class PinDialog : Window
{
    public string Pin { get; private set; } = string.Empty;

    public PinDialog(string prompt)
    {
        InitializeComponent();
        PromptText.Text = prompt;
        Loaded += (_, _) => PinBox.Focus();
    }

    private void Confirm_Click(object sender, RoutedEventArgs e) => Confirm();
    private void Cancel_Click(object sender, RoutedEventArgs e) => DialogResult = false;
    private void PinBox_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == System.Windows.Input.Key.Enter) Confirm();
    }

    private void Confirm()
    {
        Pin = PinBox.Password;
        DialogResult = true;
    }
}
