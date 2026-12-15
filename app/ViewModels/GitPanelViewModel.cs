using System.Linq;
using System;
using System.Threading.Tasks;
using app.Models;
using app.Repositories;
using app.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace app.ViewModels;

public record Revision(GitCommit? Version)
{
    public override string ToString() => Version?.Label ?? "Файлы на диске";
}

public partial class GitPanelViewModel : ViewModelBase
{
    private readonly int _projectId;
    private readonly GitService _gitService;
    private readonly GitCommitRepository _commitRepo;
    [ObservableProperty] private string _status = "";

    [ObservableProperty] private GitCommit[] _commits = [];
    [ObservableProperty, NotifyPropertyChangedFor(nameof(HasSnapshots))] private Revision[] _sources = [];
    [ObservableProperty] private Revision[] _targets = [];
    [ObservableProperty] private Revision? _from;
    [ObservableProperty] private Revision? _to;
    [ObservableProperty] private VersionFile[] _files = [];
    [ObservableProperty] private VersionFile? _file;
    [ObservableProperty] private DiffRow[] _rows = [];
    [ObservableProperty] private bool _busy;
    [ObservableProperty] private bool _comparing;
    public bool HasSnapshots => Sources.Length > 0;
    private int _request;

    partial void OnFromChanged(Revision? value) => _ = LoadFiles();
    partial void OnToChanged(Revision? value) => _ = LoadFiles();

    private async Task LoadFiles()
    {
        File = null;
        var request = ++_request;
        Files = [];
        if (From?.Version is not {} from || To == null) return;
        try
        {
            var files = await _gitService.TextFiles(from, To.Version);
            if (request != _request) return;
            Files = files;
            File = Files.FirstOrDefault();
            if (File == null) Status = "Нет текстовых файлов для сравнения.";
        }
        catch (Exception ex) { if (request == _request) Status = ex.Message; }
    }

    partial void OnFileChanged(VersionFile? value) => _ = LoadDiff(value);

    private async Task LoadDiff(VersionFile? file)
    {
        var request = ++_request;
        Rows = [];
        if (From?.Version is not {} from || To == null || file == null) return;
        var to = To.Version;
        Status = "Сравнение…";
        try
        {
            var rows = await Task.Run(() => _gitService.Compare(from, to, file));
            if (request != _request) return;
            Rows = rows;
            Status = rows.Length == 0 ? "Изменений нет" :
                $"Добавлено строк: {rows.Count(r => r.Added)}   Удалено: {rows.Count(r => r.Removed)}";
        }
        catch (Exception ex) { if (request == _request) Status = ex.Message; }
    }

    [RelayCommand]
    private void ToggleComparison()
    {
        if (!HasSnapshots) return;
        Comparing = !Comparing;
        Status = "";
        if (Comparing)
        {
            From = Sources.Length > 1 ? Sources[1] : Sources.FirstOrDefault();
            To = Sources.Length > 1 ? Sources[0] : Targets[0];
        }
        else From = To = null;
    }
    [ObservableProperty] private string _resultWarning = "";
    [ObservableProperty] private string _commitMessage = "";
    [ObservableProperty] private bool _isCommitDialogVisible;

    public GitPanelViewModel(int projectId, GitService gitService,
        GitCommitRepository commitRepo)
    {
        _projectId = projectId;
        _gitService = gitService;
        _commitRepo = commitRepo;
    }

    public async Task RefreshAsync()
    {
        Comparing = IsCommitDialogVisible = false;
        From = To = null;
        Status = "";
        Commits = (await _commitRepo.GetByProjectIdAsync(_projectId)).ToArray();
        Sources = Commits.Where(c => c.HasSnapshot).Select(c => new Revision(c)).ToArray();
        Targets = [new Revision(null), .. Sources];
    }

    [RelayCommand]
    private async Task OpenCommitDialog()
    {
        ResultWarning = "";
        CommitMessage = "";
        IsCommitDialogVisible = true;
        Busy = true;
        Status = "Проверка изменений…";
        try
        {
            ResultWarning = await _gitService.CheckResultsAsync();
            CommitMessage = await _gitService.DescribeAsync();
            Status = CommitMessage.Length == 0 ? "Изменений пока нет." : "";
        }
        catch (Exception ex) { Status = ex.Message; }
        finally { Busy = false; }
    }

    [RelayCommand]
    private async Task ConfirmCommit()
    {
        if (string.IsNullOrWhiteSpace(CommitMessage))
        {
            Status = "Опишите изменения перед сохранением.";
            return;
        }
        try
        {
            Busy = true;
            Status = "Создание снимка…";
            await _gitService.CreateCommitAsync(CommitMessage.Trim(), Environment.UserName);
            await RefreshAsync();
        }
        catch (Exception ex)
        {
            Status = ex.Message;
            return;
        }
        finally { Busy = false; }
    }

    [RelayCommand]
    private void CancelCommit() { Status = ""; IsCommitDialogVisible = false; }
}
