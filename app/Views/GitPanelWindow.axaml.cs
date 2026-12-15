using Avalonia;
using Avalonia.Controls;
using Avalonia.Markup.Xaml;

namespace app.Views;

public partial class GitPanelWindow : Window
{
    public GitPanelWindow()
    {
        InitializeComponent();
        Closing += (_, e) => e.Cancel = DataContext is ViewModels.GitPanelViewModel { Busy: true };
    }
}