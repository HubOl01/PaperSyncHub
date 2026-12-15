using System;
using app.ViewModels;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;

namespace app.Views;

public partial class TemplatesPageView : UserControl
{
    public TemplatesPageView()
    {
        InitializeComponent();
        AddHandler(KeyDownEvent, OnShortcut, RoutingStrategies.Tunnel);
    }

    private void OnShortcut(object? sender, KeyEventArgs e)
    {
        if (DataContext is not TemplatesPageViewModel { Editing: true } vm) return;
        var key = EditorShortcuts.Shortcut(e);
        var shift = e.KeyModifiers.HasFlag(KeyModifiers.Shift);
        if (key == Key.S && !shift) vm.SaveTemplateCommand.Execute(null);
        else if (Body.IsFocused && key != Key.None)
        {
            var start = Math.Min(Body.SelectionStart, Body.SelectionEnd);
            var length = Math.Abs(Body.SelectionEnd - Body.SelectionStart);
            var edit = EditorShortcuts.Markdown(key, shift, Body.Text ?? "", start, length);
            if (edit == null) return;
            Body.SelectionStart = edit.Offset;
            Body.SelectionEnd = edit.Offset + edit.Length;
            Body.SelectedText = edit.Value;
            Body.SelectionStart = edit.SelectionStart;
            Body.SelectionEnd = edit.SelectionStart + edit.SelectionLength;
        }
        else return;
        e.Handled = true;
    }
}
