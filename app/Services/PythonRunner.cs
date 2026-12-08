using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using app.Models;

namespace app.Services;

public static class PythonRunner
{
    public static async Task<ExecutionLog> RunAsync(Artifact script, string path)
    {
        var log = new ExecutionLog { ArtifactId = script.Id, CreatedAt = DateTime.UtcNow };
        var timer = Stopwatch.StartNew();
        using var process = new Process
        {
            StartInfo = new ProcessStartInfo
            {
                FileName = OperatingSystem.IsWindows() ? "python" : "python3",
                WorkingDirectory = Path.GetDirectoryName(path)!,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                RedirectStandardInput = true,
                CreateNoWindow = true,
                ArgumentList = { path }
            }
        };
        try
        {
            process.Start();
            process.StandardInput.Close();
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
            var stdout = ReadOutputAsync(process.StandardOutput, timeout.Token);
            var stderr = ReadOutputAsync(process.StandardError, timeout.Token);
            try
            {
                await Task.WhenAll(process.WaitForExitAsync(timeout.Token), stdout, stderr);
                log.ExitCode = process.ExitCode;
                log.Output = (await stdout + "\n" + await stderr).TrimEnd();
            }
            catch (OperationCanceledException)
            {
                if (!process.HasExited) process.Kill(entireProcessTree: true);
                await process.WaitForExitAsync();
                log.ExitCode = -1;
                log.Output = "Время выполнения превысило 30 секунд.";
            }
        }
        catch (Exception ex) when (ex is Win32Exception or IOException or UnauthorizedAccessException)
        {
            log.ExitCode = -1;
            log.Output = $"Не удалось выполнить скрипт. Проверьте путь к файлу и установку Python. {ex.Message}";
        }
        log.DurationMs = (int)timer.ElapsedMilliseconds;
        return log;
    }

    private static async Task<string> ReadOutputAsync(StreamReader reader, CancellationToken token)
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
            truncated |= available < count;
        }
        return truncated ? output.Append("\n[Вывод сокращён]").ToString() : output.ToString();
    }
}
