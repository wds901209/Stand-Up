namespace StandUp.App.ViewModels;

public class DotState : ViewModelBase
{
    private System.Windows.Media.Brush _color = System.Windows.Media.Brushes.DimGray;
    public System.Windows.Media.Brush Color { get => _color; set => SetField(ref _color, value); }
}
