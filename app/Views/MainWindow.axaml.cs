using Avalonia.Controls;
using app.ViewModels;

namespace app.Views;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
        Closing += (_, e) =>
        {
            if (DataContext is MainWindowViewModel { CurrentPage: ProjectPageViewModel project })
                e.Cancel = !project.CanLeaveEditor();
        };
    }
}