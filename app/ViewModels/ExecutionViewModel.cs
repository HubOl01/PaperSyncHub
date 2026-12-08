using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using app.Models;
using app.Repositories;
using app.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace app.ViewModels;

public partial class ExecutionViewModel : ViewModelBase
{
    private readonly string _root;
    private readonly ExecutionLogRepository _logs;
    public IReadOnlyList<Artifact> Scripts { get; }
    public ObservableCollection<ExecutionLog> History { get; } = new();
    [ObservableProperty] private Artifact? _selectedScript;
    [ObservableProperty] private string _status = "";
    [ObservableProperty] private bool _isRunning;

    public ExecutionViewModel(IEnumerable<Artifact> artifacts, string root, ExecutionLogRepository logs)
    {
        _root = root;
        _logs = logs;
        Scripts = artifacts.Where(a => string.Equals(Path.GetExtension(a.RelativePath), ".py",
            System.StringComparison.OrdinalIgnoreCase)).ToList();
        SelectedScript = Scripts.FirstOrDefault();
        if (SelectedScript == null) Status = "Добавьте файл .py в структуру проекта.";
    }

    partial void OnSelectedScriptChanged(Artifact? value)
    {
        History.Clear();
        if (value != null) _ = LoadHistoryAsync(value);
        RunCommand.NotifyCanExecuteChanged();
    }

    private async Task LoadHistoryAsync(Artifact script)
    {
        var history = await _logs.GetByArtifactIdAsync(script.Id);
        if (SelectedScript != script) return;
        History.Clear();
        foreach (var log in history) History.Add(log);
    }

    private bool CanRun() => SelectedScript != null;

    [RelayCommand(CanExecute = nameof(CanRun))]
    private async Task Run()
    {
        var script = SelectedScript!;
        IsRunning = true;
        Status = $"Выполняется {script.Title}…";
        try
        {
            var path = Path.GetFullPath(Path.Combine(_root, script.RelativePath));
            var log = await PythonRunner.RunAsync(script, path);
            await _logs.AddAsync(log);
            await LoadHistoryAsync(script);
            Status = log.ExitCode == 0 ? "Расчёт завершён." : "Ошибка расчёта. Подробности в журнале.";
        }
        catch (System.Exception ex) when (ex is IOException or System.ArgumentException or Microsoft.EntityFrameworkCore.DbUpdateException)
        {
            Status = $"Не удалось завершить операцию. {ex.Message}";
        }
        finally { IsRunning = false; }
    }
}
