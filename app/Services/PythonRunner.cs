using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using app.Models;

namespace app.Services;

public static class PythonRunner
{
    private static string Interpreter => OperatingSystem.IsWindows() ? "python" : "python3";

    public static async Task<string> VersionAsync()
    {
        using var probe = new Process { StartInfo = new ProcessStartInfo(Interpreter)
        {
            ArgumentList = { "-I", "-S", "--version" },
            UseShellExecute = false, RedirectStandardOutput = true, CreateNoWindow = true
        }};
        try
        {
            probe.Start();
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(3));
            await probe.WaitForExitAsync(timeout.Token);
            return probe.ExitCode == 0 ? (await probe.StandardOutput.ReadToEndAsync()).Trim() : "";
        }
        catch (OperationCanceledException)
        {
            if (!probe.HasExited) probe.Kill(true);
            return "";
        }
        catch (Exception ex) when (ex is Win32Exception or IOException or UnauthorizedAccessException) { return ""; }
    }

    public static async Task<ExecutionLog> RunAsync(Artifact script, string path,
        CancellationToken cancellation = default, IProgress<string>? output = null)
    {
        var log = new ExecutionLog { ArtifactId = script.Id, CreatedAt = DateTime.UtcNow };
        var timer = Stopwatch.StartNew();
        using var process = new Process
        {
            StartInfo = new ProcessStartInfo
            {
                FileName = Interpreter,
                WorkingDirectory = Path.GetDirectoryName(path)!,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                RedirectStandardInput = true,
                CreateNoWindow = true,
                ArgumentList = { "-u", path },
                Environment = { ["PYTHONIOENCODING"] = "utf-8" },
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8
            }
        };
        try
        {
            var python = await VersionAsync();
            var (start, times) = await Task.Run(() => RunEvidence.Begin(path, python, cancellation), cancellation);
            log.EvidenceJson = JsonSerializer.Serialize(start);
            cancellation.ThrowIfCancellationRequested();
            process.Start();
            process.StandardInput.Close();
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
            timeout.CancelAfter(TimeSpan.FromSeconds(30));
            var stdout = ReadOutputAsync(process.StandardOutput, timeout.Token, output);
            var stderr = ReadOutputAsync(process.StandardError, timeout.Token, output);
            try
            {
                await Task.WhenAll(process.WaitForExitAsync(timeout.Token), stdout, stderr);
                log.ExitCode = process.ExitCode;
                if (log.ExitCode == 0)
                    log.EvidenceJson = JsonSerializer.Serialize(await Task.Run(() => start.Finish(path, times, cancellation), cancellation));
                log.Output = (await stdout + "\n" + await stderr).TrimEnd();
            }
            catch (OperationCanceledException)
            {
                if (!process.HasExited) process.Kill(entireProcessTree: true);
                await process.WaitForExitAsync();
                log.ExitCode = -1;
                log.Output = cancellation.IsCancellationRequested ? "Остановлено пользователем." : "Время выполнения превысило 30 секунд.";
            }
        }
        catch (OperationCanceledException)
        {
            log.ExitCode = -1;
            log.Output = "Остановлено пользователем.";
        }
        catch (Exception ex) when (ex is Win32Exception or IOException or UnauthorizedAccessException or InvalidDataException)
        {
            log.ExitCode = -1;
            log.Output = $"Ошибка запуска или проверки файлов. {ex.Message}";
        }
        log.DurationMs = (int)timer.ElapsedMilliseconds;
        return log;
    }

    private static async Task<string> ReadOutputAsync(StreamReader reader, CancellationToken token, IProgress<string>? progress)
    {
        const int limit = 16000;
        var output = new StringBuilder();
        var buffer = new char[2048];
        bool truncated = false;
        int count;
        while ((count = await reader.ReadAsync(buffer.AsMemory(), token)) > 0)
        {
            int available = Math.Min(count, limit - output.Length);
            output.Append(buffer, 0, available);
            if (available > 0) progress?.Report(new string(buffer, 0, available));
            truncated |= available < count;
        }
        return truncated ? output.Append("\n[Вывод сокращён]").ToString() : output.ToString();
    }
}
