using Avalonia.Controls;
using Avalonia.Interactivity;

namespace app.Views;

public partial class RemoveFileWindow : Window
{
    public RemoveFileWindow() => InitializeComponent();

    private void Cancel(object? sender, RoutedEventArgs e) => Close(false);
    private void Confirm(object? sender, RoutedEventArgs e) => Close(true);
}
