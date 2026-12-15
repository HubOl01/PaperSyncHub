using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using app.Models;
using app.Repositories;
using app.Services;
using AvaloniaEdit.Document;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace app.ViewModels;

public partial class TextEditorViewModel : ViewModelBase
{
    private readonly string _path;
    private readonly Action _close;
    private readonly Encoding _encoding;
    private string _savedText;

    public RunInspector? Inspector { get; }
    public TextDocument TextDocument { get; }
    public string DirectoryPath => Path.GetDirectoryName(Path.GetFullPath(_path))!;
    public string FileName => Path.GetFileName(_path);
    public string Extension => Path.GetExtension(_path).ToLowerInvariant();
    public bool HasPreview => IsMarkdown || Extension is ".csv" or ".tsv" or ".svg" or ".json";
    public bool IsMarkdown => Extension is ".md" or ".markdown";
    public bool IsPython => Path.GetExtension(_path).Equals(".py", StringComparison.OrdinalIgnoreCase);
    public string MarkdownText => IsMarkdown ? TextDocument.Text : "";
    private readonly Func<string, Task>? _openReport;
    private readonly Artifact? _script;
    public string[] ReportFiles { get; private set; } = [];
    private string ReportPath => Path.ChangeExtension(_path, ".md");
    [ObservableProperty] private bool _hasReport;
    private readonly ExecutionLogRepository? _logs;
    [ObservableProperty] private bool _isRunning;
    [ObservableProperty] private string _consoleText = "Нажмите «Запустить» или F5 для запуска текущего скрипта.";
    [ObservableProperty] private string _runSummary = "";
    public bool IsDirty => TextDocument.Text != _savedText;
    [ObservableProperty] private string _status = "Сохранено";

    public TextEditorViewModel(string path, Action close, Artifact? script = null, ExecutionLogRepository? logs = null,
        Func<string, Task>? openReport = null, Artifact? reportScript = null)
    {
        _path = Path.GetFullPath(path);
        _script = script;
        var source = IsPython ? script : reportScript;
        if (source != null && logs != null)
        {
            Inspector = new RunInspector(IsPython ? _path : Path.ChangeExtension(_path, ".py"), source.Id, logs);
            _ = Inspector.Refresh();
        }
        _openReport = openReport;
        _logs = logs;
        _close = close;
        using var reader = new StreamReader(path, new UTF8Encoding(false, true), true);
        _savedText = reader.ReadToEnd();
        _encoding = reader.CurrentEncoding;
        TextDocument = new TextDocument(_savedText);
        TextDocument.TextChanged += (_, _) =>
        {
            OnPropertyChanged(nameof(MarkdownText));
            OnPropertyChanged(nameof(IsDirty));
            Inspector?.Editing(IsDirty);
            Status = IsDirty ? "Есть несохранённые изменения" : "Сохранено";
        };
    }

    [RelayCommand]
    private async Task OpenReport()
    {
        if (_openReport == null || IsRunning) return;
        try { await _openReport(ReportPath); }
        catch (Exception ex) { Status = $"Не удалось открыть отчёт. {ex.Message}"; }
    }

    [RelayCommand(IncludeCancelCommand = true)]
    private async Task Run(CancellationToken token)
    {
        if (!IsPython || _script == null || _logs == null) return;
        SaveFile();
        if (IsDirty) return;
        try
        {
            using (var reader = new StreamReader(_path, _encoding, true))
            {
                if (reader.ReadToEnd() != _savedText)
                {
                    Status = "Скрипт изменён на диске. Откройте его заново перед запуском.";
                    return;
                }
            }
            HasReport = false;
            var previousReport = File.GetLastWriteTimeUtc(ReportPath);
            var results = new[] { ".svg", ".csv" }.Select(ext => Path.ChangeExtension(_path, ext))
                .ToDictionary(path => path, File.GetLastWriteTimeUtc);
            IsRunning = true;
            if (Inspector != null) await Inspector.Running(true);
            RunSummary = "Выполняется…";
            ConsoleText = "";
            var progress = new Progress<string>(text => { if (IsRunning) ConsoleText += text; });
            var log = await PythonRunner.RunAsync(_script, _path, token, progress);
            HasReport = log.ExitCode == 0 && _openReport != null && File.Exists(ReportPath)
                && File.GetLastWriteTimeUtc(ReportPath) != previousReport;
            ReportFiles = results.Where(pair => File.Exists(pair.Key)
                    && File.GetLastWriteTimeUtc(pair.Key) != pair.Value && new FileInfo(pair.Key).LinkTarget == null)
                .Select(pair => pair.Key).ToArray();
            RunSummary = $"Код {log.ExitCode}   ·   {log.DurationMs} мс";
            ConsoleText = log.Output.Length == 0 ? "Завершено без вывода." : log.Output;
            await _logs.AddAsync(log);
            Status = "Сохранено";
        }
        catch (Exception ex)
        {
            Status = $"Ошибка запуска или записи журнала. {ex.Message}";
            RunSummary = "Ошибка";
        }
        finally
        {
            if (Inspector != null) await Inspector.Running(false);
            IsRunning = false;
        }
    }

    [RelayCommand]
    private void Demo(string tool) => Status = $"{tool} · Демонстрационный режим. Сервис не подключён.";

    public void ApplyTemplate(string body)
    {
        if (!IsMarkdown) return;
        var current = TextDocument.Text;
        var newline = current.Contains("\r\n") ? "\r\n" : "\n";
        var pattern = body.ReplaceLineEndings(newline);
        if (!pattern.Contains("{{content}}") && current.Length > 0)
            pattern += newline + newline + "{{content}}";
        var result = System.Text.RegularExpressions.Regex.Replace(pattern, @"\{\{(title|content)\}\}",
            match => match.Groups[1].Value == "title" ? Path.GetFileNameWithoutExtension(FileName) : current);
        if (result != current) TextDocument.Replace(0, TextDocument.TextLength, result);
    }

    [RelayCommand]
    public void SaveFile()
    {
        if (!IsDirty) return;
        try
        {
            // Opening an existing file prevents a missing source from being silently recreated.
            var file = new FileInfo(_path);
            var target = file.ResolveLinkTarget(true)?.FullName ?? file.FullName;
            using var stream = new FileStream(target, FileMode.Open, FileAccess.ReadWrite, FileShare.Read | FileShare.Delete);
            using var reader = new StreamReader(stream, _encoding, true, leaveOpen: true);
            if (reader.ReadToEnd() != _savedText)
            {
                Status = "Файл изменён на диске. Скопируйте свои правки перед повторным открытием.";
                return;
            }
            var text = TextDocument.Text;
            var temporary = Path.Combine(Path.GetDirectoryName(target)!, Path.GetRandomFileName());
            var options = new FileStreamOptions { Mode = FileMode.CreateNew, Access = FileAccess.Write };
            if (!OperatingSystem.IsWindows())
                options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
            var output = new FileStream(temporary, options);
            try
            {
                using (output)
                {
                    using (var writer = new StreamWriter(output, _encoding, leaveOpen: true))
                        writer.Write(text);
                    output.Flush(flushToDisk: true);
                }
                if (!OperatingSystem.IsWindows()) File.SetUnixFileMode(temporary, File.GetUnixFileMode(target));
                File.Replace(temporary, target, null);
            }
            finally { File.Delete(temporary); }
            _savedText = text;
            Inspector?.Editing(false);
            OnPropertyChanged(nameof(IsDirty));
            Status = "Сохранено";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            Status = $"Не удалось сохранить файл. {ex.Message}";
        }
    }

    [RelayCommand]
    private void CloseFile()
    {
        if (IsRunning)
            Status = "Сначала остановите скрипт.";
        else if (IsDirty)
            Status = "Сохраните правки или выберите «Закрыть без сохранения».";
        else
            _close();
    }

    [RelayCommand]
    private void DiscardAndClose() { if (!IsRunning) _close(); }
}
