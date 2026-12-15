using System.Linq;
using app.Models;
using app.ViewModels;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Controls;
using Avalonia.Data.Converters;

namespace app.Views;

public partial class ProjectPageView : UserControl
{
    public static readonly FuncValueConverter<ArtifactType, string> FileIcon = new(type => type switch
    {
        ArtifactType.Code => "/Assets/file-code.svg",
        ArtifactType.Dataset => "/Assets/file-data.svg",
        _ => "/Assets/file-text.svg"
    });

    public static readonly IMultiValueConverter IsSelectedFile =
        new FuncMultiValueConverter<object?, bool>(values =>
            values.FirstOrDefault() is Artifact file && ReferenceEquals(file, values.LastOrDefault()));

    public ProjectPageView()
    {
        InitializeComponent();
        AddHandler(KeyDownEvent, OnProjectShortcut, RoutingStrategies.Tunnel);
        FileForm.PropertyChanged += (_, e) =>
        {
            if (e.Property == IsVisibleProperty && FileForm.IsVisible)
                Avalonia.Threading.Dispatcher.UIThread.Post(() =>
                {
                    if (FileForm.IsEffectivelyVisible) NewFileName.Focus();
                });
        };
    }

    private void OnProjectShortcut(object? sender, KeyEventArgs e)
    {
        if (DataContext is not ProjectPageViewModel { CenterContent: TextEditorViewModel editor }) return;
        if (editor.IsRunning && e.Key == Key.F5 && e.KeyModifiers == KeyModifiers.Shift)
            editor.RunCommand.Cancel();
        else if (EditorShortcuts.Shortcut(e) == Key.S && !e.KeyModifiers.HasFlag(KeyModifiers.Shift))
            editor.SaveFile();
        else return;
        e.Handled = true;
    }
}
