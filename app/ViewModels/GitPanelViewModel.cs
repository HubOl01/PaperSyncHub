using System.Collections.ObjectModel;
using System;
using System.Threading.Tasks;
using app.Models;
using app.Repositories;
using app.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace app.ViewModels;

public partial class GitPanelViewModel : ViewModelBase
{
    private readonly int _projectId;
    private readonly GitService _gitService;
    private readonly GitCommitRepository _commitRepo;
    [ObservableProperty] private string _status = "";

    [ObservableProperty] private ObservableCollection<GitCommit> _commits = new();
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
        Commits = new ObservableCollection<GitCommit>(await _commitRepo.GetByProjectIdAsync(_projectId));
    }

    [RelayCommand]
    private void OpenCommitDialog()
    {
        Status = "";
        CommitMessage = "";
        IsCommitDialogVisible = true;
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
            await _gitService.CreateCommitAsync(_projectId, CommitMessage.Trim(), Environment.UserName);
        }
        catch (InvalidOperationException ex)
        {
            Status = ex.Message;
            return;
        }
        Status = "";
        IsCommitDialogVisible = false;
        await RefreshAsync();
    }

    [RelayCommand]
    private void CancelCommit() => IsCommitDialogVisible = false;
}
