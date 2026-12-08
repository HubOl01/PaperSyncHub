using Avalonia.Controls;
using app.ViewModels;

namespace app.Views;

public partial class TextEditorView : UserControl
{
    public TextEditorView()
    {
        InitializeComponent();
        SizeChanged += (_, _) => ArrangePanes();
        DataContextChanged += (_, _) => ArrangePanes();
    }

    private void ArrangePanes()
    {
        Panes.Columns = DataContext is TextEditorViewModel { IsMarkdown: true } && Bounds.Width >= 650 ? 2 : 1;
    }
}
