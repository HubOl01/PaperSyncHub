using System;
using System.IO;
using System.Text;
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

    public TextDocument TextDocument { get; }
    public string DirectoryPath => Path.GetDirectoryName(Path.GetFullPath(_path))!;
    public string FileName => Path.GetFileName(_path);
    public bool IsMarkdown => Path.GetExtension(_path).ToLowerInvariant() is ".md" or ".markdown";
    public string MarkdownText => TextDocument.Text;
    public bool IsDirty => TextDocument.Text != _savedText;
    [ObservableProperty] private string _status = "Сохранено";

    public TextEditorViewModel(string path, Action close)
    {
        _path = path;
        _close = close;
        using var reader = new StreamReader(path, new UTF8Encoding(false, true), true);
        _savedText = reader.ReadToEnd();
        _encoding = reader.CurrentEncoding;
        TextDocument = new TextDocument(_savedText);
        TextDocument.TextChanged += (_, _) =>
        {
            OnPropertyChanged(nameof(MarkdownText));
            OnPropertyChanged(nameof(IsDirty));
            Status = IsDirty ? "Есть несохранённые изменения" : "Сохранено";
        };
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
        if (IsDirty)
            Status = "Сохраните правки или выберите «Закрыть без сохранения».";
        else
            _close();
    }

    [RelayCommand]
    private void DiscardAndClose() => _close();
}
