using Avalonia.Interactivity;
using Avalonia.Controls;
using app.ViewModels;

namespace app.Views;

public partial class GitPanelView : UserControl
{
    public GitPanelView()
    {
        InitializeComponent();
    }

    private async void Share(object? sender, RoutedEventArgs args)
    {
        if (sender is not Button { DataContext: Models.GitCommit version } ||
            DataContext is not GitPanelViewModel vm || TopLevel.GetTopLevel(this) is not Window owner) return;
        try
        {
            vm.Busy = true;
            var path = await ArchivePicker.Save(owner, $"Снимок-{version.CommitHash[..8]}");
            if (path == null) return;
            vm.Status = "Создание архива…";
            await Services.ProjectArchive.ExportAsync(path, version.ProjectId, version.CommitHash);
            vm.Status = $"Снимок сохранён. Передайте этот ZIP получателю для импорта — {path}";
        }
        catch (System.Exception ex) { vm.Status = $"Ошибка экспорта. {ex.Message}"; }
        finally { vm.Busy = false; }
    }

    private void PreviousChange(object? sender, RoutedEventArgs e) => Jump(-1);
    private void NextChange(object? sender, RoutedEventArgs e) => Jump(1);

    private void Jump(int direction)
    {
        if (DataContext is not GitPanelViewModel { Rows: var rows } || rows.Length == 0) return;
        bool Changed(int i) => rows[i].Removed || rows[i].Added;
        var index = Changes.SelectedIndex;
        if (index < 0 && direction < 0) index = 0;
        for (var count = 0; count < rows.Length; count++)
        {
            index = (index + direction + rows.Length) % rows.Length;
            if (!Changed(index) || (index > 0 && Changed(index - 1))) continue;
            Changes.SelectedIndex = index;
            Changes.ScrollIntoView(index);
            return;
        }
    }
}
