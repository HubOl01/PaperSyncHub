using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using app.Models;

namespace app.Services;

public record FileDigest(string Name, string? Hash);
public record RunEvidence(string Python, FileDigest Code, FileDigest[] Inputs, FileDigest[] Outputs, string? Issue)
{
    public static RunEvidence? Read(string? json)
    {
        if (json == null) return null;
        try
        {
            var data = JsonSerializer.Deserialize<RunEvidence>(json);
            if (data is not { Python: not null, Code: not null, Inputs: not null, Outputs: not null }) return null;
            return data.Files.All(f => f != null && SafeName(f.Name)) ? data : null;
        }
        catch (JsonException) { return null; }
    }

    private static bool SafeName(string name) => !string.IsNullOrWhiteSpace(name) &&
        name is not "." and not ".." && name.IndexOfAny(['/', '\\', ':', '\0']) < 0 && !name.Any(char.IsControl);

    [System.Text.Json.Serialization.JsonIgnore]
    public IEnumerable<FileDigest> Files => new[] { Code }.Concat(Inputs).Concat(Outputs);

    public string Describe() => string.Join("\n", new[] { Python, $"Скрипт · {Code.Name}" }
        .Concat(Inputs.Select(f => $"Вход · {f.Name}"))
        .Concat(Outputs.Select(f => $"Результат · {f.Name}"))
        .Concat(Issue == null ? [] : new[] { Issue }));

    internal static FileDigest Digest(string path, CancellationToken token = default)
    {
        string name = Path.GetFileName(path);
        if (!File.Exists(path) || new FileInfo(path).LinkTarget != null) return new(name, null);
        using var stream = File.OpenRead(path);
        using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        byte[] buffer = new byte[81920];
        int n;
        while ((n = stream.Read(buffer)) > 0)
        {
            token.ThrowIfCancellationRequested();
            sha.AppendData(buffer, 0, n);
        }
        return new(name, Convert.ToHexString(sha.GetHashAndReset()));
    }

    // Only sibling files explicitly named by the author, plus the editor's report convention.
    internal record Candidate(string Path, bool Required, DateTime? PreviousWrite);
    internal static (RunEvidence Start, Candidate[] Outputs) Begin(string path, string version, CancellationToken token)
    {
        var root = Path.GetDirectoryName(path)!;
        var inputs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var outputs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var code = Digest(path, token);
        foreach (var line in File.ReadLines(path))
        {
            token.ThrowIfCancellationRequested();
            var target = line.StartsWith("# input:", StringComparison.Ordinal) ? inputs :
                line.StartsWith("# output:", StringComparison.Ordinal) ? outputs : null;
            if (target == null) continue;
            var name = line[(line.IndexOf(':') + 1)..].Trim();
            if (!SafeName(name) || name.Equals(code.Name, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Укажите имя соседнего файла после # input: или # output: без пути.");
            target.Add(name);
        }
        if (inputs.Overlaps(outputs)) throw new InvalidDataException("Один файл объявлен и входом, и результатом.");
        var declared = outputs.ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var ext in new[] { ".md", ".csv", ".svg" })
        {
            var name = Path.ChangeExtension(code.Name, ext);
            if (!inputs.Contains(name)) outputs.Add(name);
        }
        var start = new RunEvidence(version, code, inputs.Select(n => Digest(Path.Combine(root, n), token)).ToArray(), [], null);
        return (start, outputs.Select(name =>
        {
            var file = Path.Combine(root, name);
            return new Candidate(file, declared.Contains(name), File.Exists(file) ? File.GetLastWriteTimeUtc(file) : null);
        }).ToArray());
    }

    internal RunEvidence Finish(string path, Candidate[] candidates, CancellationToken token)
    {
        var root = Path.GetDirectoryName(path)!;
        string? issue = null;
        foreach (var f in Files)
        {
            if (f.Hash == null || Digest(Path.Combine(root, f.Name), token) != f)
                issue = $"Вход недоступен или изменился во время запуска · {f.Name}";
        }
        var results = new List<FileDigest>();
        foreach (var (file, required, before) in candidates)
        {
            var name = Path.GetFileName(file);
            if (!File.Exists(file) && !required && before == null) continue;
            var result = Digest(file, token);
            if (result.Hash == null || File.GetLastWriteTimeUtc(file) == before)
                issue = $"Скрипт не обновил результат · {name}";
            results.Add(result);
        }
        return this with { Outputs = results.ToArray(), Issue = issue };
    }
}

public record RunCheck(string Title, string Detail, string Evidence, bool Current = false, bool Warning = false)
{
    public string InputNames { get; init; } = "";
    public string ScriptName { get; init; } = "";
    public string OutputNames { get; init; } = "";
    public string Background => Current ? "#E3F5EE" : Warning ? "#FFF0D7" : "#EEF0FA";
    public string Ink => Current ? "#12624C" : Warning ? "#8F430B" : "#434C76";
    public static RunCheck Empty => new("Нет проверенного запуска", "Запустите скрипт для проверки", "");
    public static RunCheck Pending => new("Проверяем файлы…", "", "");

    public static async Task<RunCheck> InspectAsync(string path, ExecutionLog? last, string? python = null)
    {
        if (last == null) return Empty;
        var data = RunEvidence.Read(last.EvidenceJson);
        if (data == null) return new("Нет сведений о файлах запуска", "Повторите запуск для проверки", "", Warning: true);
        python ??= await PythonRunner.VersionAsync();
        return await Task.Run(() =>
        {
            var root = Path.GetDirectoryName(path)!;
            var changes = new List<string>();
            var evidence = $"{data.Python}   ·   {last.CreatedAt:dd.MM.yyyy HH:mm:ss} UTC";
            if (last.ExitCode != 0) changes.Add("Последний запуск не завершён успешно");
            if (data.Issue != null) changes.Add(data.Issue);
            if (python == "" || python != data.Python) changes.Add(python == "" ? "Версия Python неизвестна" : $"Сейчас {python}");
            void Check(string role, FileDigest f)
            {
                string? current;
                try { current = RunEvidence.Digest(Path.Combine(root, f.Name)).Hash; }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { current = null; }
                if (current == null) changes.Add($"{role} · {f.Name} — недоступен");
                else if (current != f.Hash) changes.Add($"{role} · {f.Name} — изменён");
            }
            if (data.Code.Name != Path.GetFileName(path)) changes.Add("Имя скрипта изменилось");
            Check("Код", data.Code);
            foreach (var f in data.Inputs) Check("Вход", f);
            foreach (var f in data.Outputs) Check("Результат", f);
            var result = changes.Count > 0
                ? new RunCheck(last.ExitCode == 0 ? "Требуется пересчёт" : "Запуск неуспешен",
                    string.Join(" • ", changes), evidence, Warning: true)
                : data.Outputs.Length == 0 ? new RunCheck("Нет файлов результата", data.Python, evidence)
                : new RunCheck("Результаты актуальны",
                    $"{data.Python}   ·   Входы {data.Inputs.Length}  →  Скрипт  →  Результаты {data.Outputs.Length}", evidence, true);
            return result with
            {
                ScriptName = data.Code.Name,
                InputNames = data.Inputs.Length == 0 ? "Не указаны" : string.Join("\n", data.Inputs.Select(f => f.Name)),
                OutputNames = data.Outputs.Length == 0 ? "Нет файлов" : string.Join("\n", data.Outputs.Select(f => f.Name))
            };
        });
    }
}
