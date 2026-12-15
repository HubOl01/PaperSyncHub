using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using app.ViewModels;
using AvaloniaEdit.Highlighting;
using AvaloniaEdit.Indentation;
using AvaloniaEdit.Document;

namespace app.Views;

public partial class TextEditorView : UserControl
{
    public TextEditorView()
    {
        InitializeComponent();
        AddHandler(KeyDownEvent, OnShortcut, RoutingStrategies.Tunnel);
        AttachedToVisualTree += (_, _) => Avalonia.Threading.Dispatcher.UIThread.Post(() =>
        {
            if (IsEffectivelyVisible && DataContext is TextEditorViewModel vm)
                (vm.IsPython ? Code : Source).TextArea.Focus();
        });
        SizeChanged += (_, _) => ArrangePanes();
        Source.TextArea.TextView.ScrollOffsetChanged += (_, _) => SyncPreviewScroll();
        PreviewPane.AddHandler(ScrollViewer.ScrollChangedEvent, (_, e) =>
        {
            if (e.ExtentDelta.Y != 0 || e.ViewportDelta.Y != 0)
                SyncPreviewScroll();
        });
        Code.TextArea.LeftMargins.Add(new Border { Width = 10, IsHitTestVisible = false });
        Code.SyntaxHighlighting = HighlightingManager.Instance.GetDefinition("Python");
        Code.Options.ConvertTabsToSpaces = true;
        Code.Options.IndentationSize = 4;
        Code.Options.HighlightCurrentLine = true;
        Code.TextArea.IndentationStrategy = new PythonIndentation();
        DataContextChanged += (_, _) =>
        {
            if (DataContext is TextEditorViewModel editor)
                (editor.IsPython ? Code : Source).Document = editor.TextDocument;
            DataPanel.SetEditor(DataContext as TextEditorViewModel, Source);
            ArrangePanes();
        };
    }

    private void SyncPreviewScroll()
    {
        if (DataContext is not TextEditorViewModel { IsMarkdown: true } ||
            PreviewPane.FindDescendantOfType<ScrollViewer>() is not { } preview) return;

        var range = Source.ExtentHeight - Source.ViewportHeight;
        var progress = range > 0 ? System.Math.Clamp(Source.VerticalOffset / range, 0, 1) : 0;
        preview.Offset = new(preview.Offset.X, progress * preview.ScrollBarMaximum.Y);
    }

    private void OnShortcut(object? sender, KeyEventArgs e)
    {
        if (DataContext is not TextEditorViewModel vm) return;
        var key = EditorShortcuts.Shortcut(e);
        var shift = e.KeyModifiers.HasFlag(KeyModifiers.Shift);
        if (key == Key.S && !shift) vm.SaveFile();
        else if (key == Key.W && !shift) vm.CloseFileCommand.Execute(null);
        else
        {
            var editor = vm.IsPython ? Code : Source;
            if (!editor.TextArea.IsKeyboardFocusWithin || e.Source is TextBox || key == Key.None) return;
            if (key == Key.F && !shift)
            {
                editor.SearchPanel.Open();
                editor.SearchPanel.Reactivate();
            }
            else if (editor.IsReadOnly) return;
            else if (key == Key.Z && !shift) editor.Undo();
            else if ((key == Key.Z && shift) || (key == Key.Y && !shift)) editor.Redo();
            else
            {
                var start = editor.SelectionStart;
                var length = editor.SelectionLength;
                var edit = vm.IsMarkdown
                    ? EditorShortcuts.Markdown(key, shift, editor.Text, start, length)
                    : vm.IsPython && key == Key.OemQuestion && !shift
                        ? EditorShortcuts.Prefix(editor.Text, start, length, "# ", comment: true)
                        : null;
                if (edit == null) return;
                editor.Document.Replace(edit.Offset, edit.Length, edit.Value);
                editor.Select(edit.SelectionStart, edit.SelectionLength);
                editor.TextArea.Caret.BringCaretToView();
            }
        }
        e.Handled = true;
    }

    private sealed class PythonIndentation : DefaultIndentationStrategy
    {
        public override void IndentLine(TextDocument document, DocumentLine line)
        {
            base.IndentLine(document, line);
            if (line.PreviousLine is { } previous && document.GetText(previous).TrimEnd().EndsWith(':'))
                document.Insert(line.Offset, "    ");
        }
    }

    private async void OpenTemplates(object? sender, Avalonia.Interactivity.RoutedEventArgs args)
    {
        if (DataContext is not TextEditorViewModel editor || TopLevel.GetTopLevel(this) is not Window owner) return;
        var dialog = new Window
        {
            Title = "Шаблоны · " + editor.FileName, Width = 880, Height = 600,
            MinWidth = 540, MinHeight = 420, WindowStartupLocation = WindowStartupLocation.CenterOwner
        };
        var templates = new TemplatesPageViewModel(() => dialog.Close(), editor);
        dialog.Content = new TemplatesPageView { DataContext = templates };
        dialog.Closing += (_, e) =>
        {
            if (!templates.Editing) return;
            templates.Status = "Сохраните шаблон или отмените редактирование.";
            e.Cancel = true;
        };
        await dialog.ShowDialog(owner);
    }

    private enum PaneLayout { Single, SideBySide, Stacked }
    private PaneLayout? _layout;
    private GridLength _previewWidth = GridLength.Star;
    private GridLength _previewHeight = GridLength.Star;

    private void ArrangePanes()
    {
        var layout = DataContext is not TextEditorViewModel { HasPreview: true }
            ? PaneLayout.Single : Bounds.Width >= 650 ? PaneLayout.SideBySide : PaneLayout.Stacked;
        if (_layout == layout) return;
        var columns = Panes.ColumnDefinitions;
        var rows = Panes.RowDefinitions;
        if (_layout == PaneLayout.SideBySide) _previewWidth = columns[2].Width;
        if (_layout == PaneLayout.Stacked) _previewHeight = rows[2].Height;
        _layout = layout;
        var wide = layout == PaneLayout.SideBySide;
        var stacked = layout == PaneLayout.Stacked;
        columns[0].MinWidth = columns[2].MinWidth = wide ? 210 : 0;
        rows[0].MinHeight = rows[2].MinHeight = stacked ? 88 : 0;
        columns[1].Width = new GridLength(wide ? 11 : 0);
        rows[1].Height = new GridLength(stacked ? 11 : 0);
        columns[2].Width = wide ? _previewWidth : new GridLength(0);
        rows[2].Height = stacked ? _previewHeight : new GridLength(0);
        Grid.SetColumn(PreviewSplitter, wide ? 1 : 0);
        Grid.SetRow(PreviewSplitter, stacked ? 1 : 0);
        Grid.SetColumn(PreviewPane, wide ? 2 : 0);
        Grid.SetRow(PreviewPane, stacked ? 2 : 0);
        PreviewSplitter.ResizeDirection = wide ? GridResizeDirection.Columns : GridResizeDirection.Rows;
        PreviewSplitter.Classes.Set("vertical", wide);
        PreviewSplitter.Classes.Set("horizontal", stacked);
    }
}
