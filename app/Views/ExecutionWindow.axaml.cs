using Avalonia.Controls;
using app.ViewModels;

namespace app.Views;

public partial class ExecutionWindow : Window
{
    public ExecutionWindow()
    {
        InitializeComponent();
        Closing += (_, e) => e.Cancel = DataContext is ExecutionViewModel { IsRunning: true };
    }
}
