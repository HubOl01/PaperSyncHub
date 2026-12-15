using Avalonia.Controls;
using Avalonia.Interactivity;

namespace app.Views;

public partial class RemoveProjectWindow : Window
{
    public RemoveProjectWindow() => InitializeComponent();

    private void Cancel(object? sender, RoutedEventArgs e) => Close(false);
    private void Confirm(object? sender, RoutedEventArgs e) => Close(true);
}
