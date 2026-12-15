using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using app.Repositories;
using app.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace app.ViewModels;

public partial class RunInspector(string path, int scriptId, ExecutionLogRepository logs) : ViewModelBase
{
    private int _revision;
    private bool _dirty;
    private bool _running;
    [ObservableProperty] private RunCheck _check = RunCheck.Pending;
    [ObservableProperty] private bool _expanded;
    internal int Revision => _revision;
    internal string[] Watched { get; private set; } = [];
    internal (long Size, long Time)[] Stamps { get; private set; } = [];

    internal static (long Size, long Time) Stamp(string file)
    {
        try
        {
            var info = new FileInfo(file);
            return info.Exists ? (info.Length, info.LastWriteTimeUtc.Ticks) : (-1, 0);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return (-1, 0); }
    }

    public void Editing(bool dirty)
    {
        if (_dirty == dirty) return;
        _dirty = dirty;
        _ = Refresh();
    }

    public Task Running(bool active)
    {
        _running = active;
        return Refresh();
    }

    [RelayCommand]
    public async Task Refresh()
    {
        var revision = ++_revision;
        Watched = [];
        Stamps = [];
        if (_running) { Check = new("Идёт расчёт…", "Проверка после завершения", ""); return; }
        if (_dirty) { Check = new("Есть правки", "Сохраните файл для проверки", "", Warning: true); return; }
        Check = RunCheck.Pending;
        try
        {
            var last = await logs.LatestAsync(scriptId);
            if (revision != _revision) return;
            var files = RunEvidence.Read(last?.EvidenceJson)?.Files
                .Select(f => Path.Combine(Path.GetDirectoryName(path)!, f.Name)).ToArray() ?? [];
            var stamps = await Task.Run(() => files.Select(Stamp).ToArray());
            var result = await RunCheck.InspectAsync(path, last);
            if (revision != _revision) return;
            Watched = files;
            Stamps = stamps;
            Check = result;
        }
        catch (Exception ex)
        {
            if (revision == _revision) Check = new("Проверка недоступна", ex.Message, "", Warning: true);
        }
    }
}
