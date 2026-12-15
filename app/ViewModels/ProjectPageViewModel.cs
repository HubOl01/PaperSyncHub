using System;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using app.Models;
using app.Repositories;
using app.Services;
using app.Views;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Platform.Storage;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace app.ViewModels;

public partial class ProjectPageViewModel : ViewModelBase
{
    private readonly Project _project;
    public int ProjectId => _project.Id;
    private readonly MainWindowViewModel _main;
    private readonly ArtifactRepository _artifacts;
    private readonly GitPanelViewModel _versions;
    private static Window? Owner =>
        (Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?.MainWindow;

    [ObservableProperty] private string _projectName;
    [ObservableProperty] private string _newProjectName = "";
    [ObservableProperty] private bool _isRenamingProject;
    [ObservableProperty] private string _status = "";
    [ObservableProperty, NotifyPropertyChangedFor(nameof(IsOverview), nameof(IsTemplates), nameof(IsTasks), nameof(Editor))]
    private ViewModelBase? _centerContent;
    public TextEditorViewModel? Editor => CenterContent as TextEditorViewModel;
    public bool IsOverview => CenterContent == null;
    public bool IsTemplates => CenterContent is TemplatesPageViewModel;
    public bool IsTasks => CenterContent is TaskPageViewModel;
    [ObservableProperty] private Artifact? _selectedArtifact;
    [ObservableProperty] private bool _creatingFile;
    [ObservableProperty] private string _fileStem = "";
    [ObservableProperty] private string _extension = ".md";
    [ObservableProperty] private string _newFileFolder;
    public ObservableCollection<Artifact> Artifacts { get; } = new();

    public ProjectPageViewModel(Project project, MainWindowViewModel main,
        ArtifactRepository artifactRepo, GitCommitRepository gitCommitRepo, GitService gitService)
    {
        _project = project;
        _main = main;
        _artifacts = artifactRepo;
        _projectName = project.Name;
        _newFileFolder = string.IsNullOrWhiteSpace(project.LocalPath)
            ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
                "ОргСтатья", $"Проект {project.Id}")
            : Path.GetFullPath(project.LocalPath);
        _versions = new GitPanelViewModel(project.Id, gitService, gitCommitRepo);
        _ = LoadArtifactsAsync();
    }

    private async Task LoadArtifactsAsync()
    {
        foreach (var item in await _artifacts.GetByProjectIdAsync(_project.Id))
            Artifacts.Add(item);
    }

    public bool CanLeaveEditor()
    {
        if (CenterContent is TextEditorViewModel { IsRunning: true } running)
        {
            running.Status = "Сначала остановите скрипт или дождитесь завершения.";
            return false;
        }
        if (CenterContent is TemplatesPageViewModel { Editing: true } templates)
        {
            templates.Status = "Сохраните шаблон или отмените редактирование.";
            return false;
        }
        if (CenterContent is not TextEditorViewModel { IsDirty: true } editor) return true;
        editor.CloseFileCommand.Execute(null);
        return false;
    }

    private void OpenSection(ViewModelBase? page)
    {
        SelectedArtifact = null;
        Status = "";
        CenterContent = page;
    }

    [RelayCommand]
    private void GoHome()
    {
        if (CanLeaveEditor()) OpenSection(null);
    }

    [RelayCommand]
    private void GoBack()
    {
        if (CanLeaveEditor()) _main.CurrentPage = new HomePageViewModel(_main);
    }

    [RelayCommand]
    private void ShowTemplates()
    {
        if (CanLeaveEditor()) OpenSection(new TemplatesPageViewModel(GoHome));
    }

    [RelayCommand]
    private void ShowTasks()
    {
        if (CanLeaveEditor()) OpenSection(new TaskPageViewModel(_project.Id, _main.TaskRepo, _main));
    }

    [RelayCommand]
    private Task ShowGitPanel() => OpenHistory(false);

    [RelayCommand]
    private Task NewSnapshot() => OpenHistory(true);

    private async Task OpenHistory(bool create)
    {
        if (Owner is not { } owner || !CanLeaveEditor()) return;
        await _versions.RefreshAsync();
        if (create) await _versions.OpenCommitDialogCommand.ExecuteAsync(null);
        await new GitPanelWindow { DataContext = _versions }.ShowDialog(owner);
    }

    [RelayCommand]
    private async Task ShowExecution()
    {
        if (Owner is not { } owner || !CanLeaveEditor()) return;
        var execution = new ExecutionViewModel(Artifacts, _project.LocalPath, _main.ExecutionLogRepo);
        if (SelectedArtifact is { } selected && execution.Scripts.Contains(selected)) execution.SelectedScript = selected;
        await new ExecutionWindow { DataContext = execution }.ShowDialog(owner);
        if (Editor?.Inspector is { } inspector) await inspector.Refresh();
    }

    [RelayCommand]
    private void RenameProject()
    {
        NewProjectName = ProjectName;
        IsRenamingProject = true;
    }

    [RelayCommand]
    private void CancelRename() => IsRenamingProject = false;

    [RelayCommand]
    private async Task ConfirmRename()
    {
        if (string.IsNullOrWhiteSpace(NewProjectName))
        {
            Status = "Введите название проекта.";
            return;
        }
        _project.Name = NewProjectName.Trim();
        _project.UpdatedAt = DateTime.UtcNow;
        await _main.ProjectRepo.UpdateAsync(_project);
        ProjectName = _project.Name;
        IsRenamingProject = false;
        Status = "";
    }

    [RelayCommand]
    private void BeginFile(string extension)
    {
        if (!CanLeaveEditor()) return;
        Status = "";
        Extension = extension;
        FileStem = "";
        CreatingFile = true;
    }

    [RelayCommand]
    private void CancelFile()
    {
        CreatingFile = false;
        Status = "";
    }

    [RelayCommand]
    private async Task ChooseFolder()
    {
        if (Owner is not { } owner) return;
        var folders = await owner.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            AllowMultiple = false, Title = "Папка для новых файлов"
        });
        if (folders.FirstOrDefault()?.TryGetLocalPath() is { } path) NewFileFolder = path;
    }

    [RelayCommand]
    private async Task CreateFile()
    {
        if (!CanLeaveEditor()) return;
        var stem = FileStem.Trim();
        if (stem.EndsWith(Extension, StringComparison.OrdinalIgnoreCase))
            stem = stem[..^Extension.Length].TrimEnd();
        if (stem is "" or "." or ".." || stem.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0
            || stem.Contains('\\') || stem.Contains('/'))
        {
            Status = "Введите имя файла без пути.";
            return;
        }
        var name = stem + Extension;
        try
        {
            Directory.CreateDirectory(NewFileFolder);
            var path = Path.GetFullPath(Path.Combine(NewFileFolder, name));
            if (File.Exists(path) || Artifacts.Any(a => Path.GetFullPath(Path.Combine(_project.LocalPath, a.RelativePath)) == path))
            {
                Status = "Файл с таким именем уже есть. Выберите другое имя.";
                return;
            }
            var content = Extension == ".py"
                ? "def main():\n    print(\"Привет, мир!\")\n\n\nif __name__ == \"__main__\":\n    main()\n"
                : $"# {stem}\n\n";
            using (var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write))
            using (var writer = new StreamWriter(stream))
                writer.Write(content);
            var artifact = await RegisterFile(path);
            CreatingFile = false;
            SelectArtifact(artifact);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException
            or Microsoft.EntityFrameworkCore.DbUpdateException)
        {
            Status = $"Не удалось создать или добавить файл. {ex.Message}";
        }
    }

    private async Task<Artifact> RegisterFile(string path)
    {
        var artifact = new Artifact
        {
            ProjectId = _project.Id, RelativePath = path, Title = Path.GetFileName(path), Context = "",
            Type = Path.GetExtension(path).ToLowerInvariant() switch
            {
                ".py" => ArtifactType.Code,
                ".md" or ".markdown" or ".tex" => ArtifactType.Article,
                ".txt" => ArtifactType.Note,
                _ => ArtifactType.Dataset
            }
        };
        await _artifacts.AddAsync(artifact);
        Artifacts.Add(artifact);
        return artifact;
    }

    [RelayCommand]
    private async Task AddArtifactFromFile()
    {
        if (Owner is not { } owner) return;
        var files = await owner.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            AllowMultiple = true, Title = "Добавить локальные файлы"
        });
        int added = 0;
        foreach (var file in files)
        {
            var path = file.TryGetLocalPath();
            if (path == null || Artifacts.Any(a => Path.Combine(_project.LocalPath, a.RelativePath) == path)) continue;
            await RegisterFile(path);
            added++;
        }
        if (files.Count > 0) Status = $"Добавлено файлов: {added}.";
    }

    private async Task OpenReport(string path)
    {
        if (!CanLeaveEditor()) return;
        if (!File.Exists(path)) throw new FileNotFoundException("Файл отчёта недоступен.", path);
        foreach (var result in Editor?.ReportFiles ?? [])
        {
            if (File.Exists(result) && !Artifacts.Any(a =>
                    Path.GetFullPath(Path.Combine(_project.LocalPath, a.RelativePath)) == result))
                await RegisterFile(result);
        }
        var report = Artifacts.FirstOrDefault(a => Path.GetFullPath(Path.Combine(_project.LocalPath, a.RelativePath)) == path)
            ?? await RegisterFile(path);
        SelectArtifact(report);
    }

    [RelayCommand]
    private void SelectArtifact(Artifact artifact)
    {
        if (!CanLeaveEditor()) return;
        OpenSection(null);
        SelectedArtifact = artifact;
        var path = Path.Combine(_project.LocalPath, artifact.RelativePath);
        if (!File.Exists(path))
        {
            Status = $"Файл недоступен: {path}. Верните его по этому пути и откройте снова.";
            return;
        }
        try
        {
            if (FileFormats.IsImage(path))
                CenterContent = new ImageFileViewModel(path, () => OpenSection(null));
            else if (FileFormats.IsText(path))
            {
                var source = Path.GetExtension(path).Equals(".md", StringComparison.OrdinalIgnoreCase)
                    ? Artifacts.FirstOrDefault(a => Path.GetFullPath(Path.Combine(_project.LocalPath, a.RelativePath))
                        == Path.GetFullPath(Path.ChangeExtension(path, ".py"))) : null;
                CenterContent = new TextEditorViewModel(path, () => OpenSection(null), artifact, _main.ExecutionLogRepo, OpenReport, source);
            }
            else
                Status = $"Предпросмотр недоступен для этого формата. {path}";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or InvalidDataException)
        {
            Status = $"Не удалось открыть файл. {ex.Message}";
        }
    }

    [RelayCommand]
    private async Task DeleteArtifact(Window? owner)
    {
        if (owner == null || SelectedArtifact is not { } artifact || !CanLeaveEditor()) return;
        if (await _main.ArtifactDependencyRepo.HasLinksAsync(artifact.Id))
        {
            Status = "Файл участвует в связях проекта. Удаление записи заблокировано.";
            return;
        }
        var dialog = new RemoveFileWindow { DataContext = artifact };
        if (!await dialog.ShowDialog<bool>(owner) || SelectedArtifact != artifact || !CanLeaveEditor()) return;
        try { await _artifacts.DeleteAsync(artifact); }
        catch (Microsoft.EntityFrameworkCore.DbUpdateException)
        {
            Status = "Не удалось удалить файл из проекта. Проверьте связи файла.";
            return;
        }
        Artifacts.Remove(artifact);
        if (SelectedArtifact == artifact) OpenSection(null);
        Status = $"«{artifact.Title}» убран из проекта. Файл остался на диске.";
    }
}
