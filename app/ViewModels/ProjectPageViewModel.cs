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
    private readonly MainWindowViewModel _main;
    private readonly ArtifactRepository _artifacts;
    private readonly GitPanelViewModel _versions;
    private static Window? Owner =>
        (Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?.MainWindow;

    [ObservableProperty] private string _projectName;
    [ObservableProperty] private string _newProjectName = "";
    [ObservableProperty] private bool _isRenamingProject;
    [ObservableProperty] private string _status = "";
    [ObservableProperty, NotifyPropertyChangedFor(nameof(IsOverview), nameof(IsTemplates), nameof(IsTasks))]
    private ViewModelBase? _centerContent;
    public bool IsOverview => CenterContent == null;
    public bool IsTemplates => CenterContent is TemplatesPageViewModel;
    public bool IsTasks => CenterContent is TaskPageViewModel;
    [ObservableProperty] private Artifact? _selectedArtifact;
    public ObservableCollection<Artifact> Artifacts { get; } = new();

    public ProjectPageViewModel(Project project, MainWindowViewModel main,
        ArtifactRepository artifactRepo, GitCommitRepository gitCommitRepo, GitService gitService)
    {
        _project = project;
        _main = main;
        _artifacts = artifactRepo;
        _projectName = project.Name;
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
        if (CanLeaveEditor()) OpenSection(new TemplatesPageViewModel(_main));
    }

    [RelayCommand]
    private void ShowTasks()
    {
        if (CanLeaveEditor()) OpenSection(new TaskPageViewModel(_project.Id, _main.TaskRepo, _main));
    }

    [RelayCommand]
    private async Task ShowGitPanel()
    {
        if (Owner is not { } owner || !CanLeaveEditor()) return;
        await _versions.RefreshAsync();
        await new GitPanelWindow { DataContext = _versions }.ShowDialog(owner);
    }

    [RelayCommand]
    private async Task ShowExecution()
    {
        if (Owner is not { } owner || !CanLeaveEditor()) return;
        var execution = new ExecutionViewModel(Artifacts, _project.LocalPath, _main.ExecutionLogRepo);
        await new ExecutionWindow { DataContext = execution }.ShowDialog(owner);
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
            var artifact = new Artifact
            {
                ProjectId = _project.Id, RelativePath = path, Title = file.Name, Context = "",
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
            added++;
        }
        if (files.Count > 0) Status = $"Добавлено файлов: {added}.";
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
        switch (Path.GetExtension(path).ToLowerInvariant())
        {
            case ".md": case ".markdown": case ".tex": case ".txt": case ".py":
                try { CenterContent = new TextEditorViewModel(path, () => OpenSection(null)); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
                {
                    Status = $"Не удалось открыть текст: {ex.Message}";
                }
                break;
            default:
                Status = $"Файл данных: {path}";
                break;
        }
    }

    [RelayCommand]
    private async Task DeleteArtifact(Artifact artifact)
    {
        if (SelectedArtifact == artifact && !CanLeaveEditor()) return;
        if (await _main.ArtifactDependencyRepo.HasLinksAsync(artifact.Id))
        {
            Status = "Файл участвует в связях проекта. Удаление записи заблокировано.";
            return;
        }
        await _artifacts.DeleteAsync(artifact);
        Artifacts.Remove(artifact);
        if (SelectedArtifact == artifact) OpenSection(null);
        Status = $"«{artifact.Title}» убран из проекта. Файл остался на диске.";
    }
}
