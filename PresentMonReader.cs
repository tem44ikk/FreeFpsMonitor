
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

public class PresentMonReader
{
    private Process? _process;
    private bool _errorReported;
    private readonly object _lock = new();

    private const string SessionName = "FpsMonitor";

    public event Action<int, double>? ProcessFpsUpdated;
    public event Action<string>? ErrorOccurred;

    private class FrameWindow
    {
        public Queue<double> Times { get; } = new();
        public DateTime Updated { get; set; }
    }

    public Task StartAsync()
    {
        Stop();
        _errorReported = false;

        string exePath = Path.Combine(
            AppContext.BaseDirectory,
            "PresentMon",
            "PresentMon.exe");

        if (!File.Exists(exePath))
        {
            ReportError("PresentMon.exe не найден по пути:\n" + exePath);
            return Task.CompletedTask;
        }

        try
        {
            // На случай, если предыдущий запуск оставил ETW-сессию.
            StopExistingSession(exePath);

            var startInfo = new ProcessStartInfo
            {
                FileName = exePath,
                Arguments =
                    $"--session_name {SessionName} --output_stdout --v1_metrics --terminate_on_proc_exit",
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true
            };

            var process = new Process
            {
                StartInfo = startInfo
            };

            if (!process.Start())
            {
                process.Dispose();
                ReportError("Не удалось запустить PresentMon.");
                return Task.CompletedTask;
            }

            lock (_lock)
            {
                _process = process;
            }

            _ = ReadOutputAsync(process);
        }
        catch (Exception ex)
        {
            ReportError(
                "Не удалось запустить PresentMon.\n" + ex.Message);
        }

        return Task.CompletedTask;
    }

    private async Task ReadOutputAsync(Process process)
    {
        var frameTimes =
            new Dictionary<(int Pid, string SwapChain), FrameWindow>();

        int processIdIndex = -1;
        int displayIndex = -1;
        int presentIndex = -1;
        int swapChainIndex = -1;

        try
        {
            while (true)
            {
                string? line =
                    await process.StandardOutput.ReadLineAsync();

                if (line == null)
                    break;

                if (string.IsNullOrWhiteSpace(line))
                    continue;

                line = line.TrimStart('\uFEFF');

                if (line.StartsWith(
                    "Application,",
                    StringComparison.OrdinalIgnoreCase))
                {
                    string[] headers = SplitCsvLine(line);

                    processIdIndex = FindColumn(headers, "ProcessID");
                    displayIndex = FindColumn(
                        headers, "msBetweenDisplayChange");
                    presentIndex = FindColumn(
                        headers, "msBetweenPresents");
                    swapChainIndex = FindColumn(
                        headers, "SwapChainAddress");

                    continue;
                }

                if (processIdIndex < 0)
                    continue;

                string[] values = SplitCsvLine(line);

                if (values.Length <= processIdIndex)
                    continue;

                if (!int.TryParse(
                    values[processIdIndex].Trim(),
                    NumberStyles.Integer,
                    CultureInfo.InvariantCulture,
                    out int pid))
                {
                    continue;
                }

                double frameTime = 0;

                if (displayIndex >= 0 &&
                    values.Length > displayIndex)
                {
                    double.TryParse(
                        values[displayIndex].Trim(),
                        NumberStyles.Float,
                        CultureInfo.InvariantCulture,
                        out frameTime);
                }

                if (frameTime <= 0 &&
                    presentIndex >= 0 &&
                    values.Length > presentIndex)
                {
                    double.TryParse(
                        values[presentIndex].Trim(),
                        NumberStyles.Float,
                        CultureInfo.InvariantCulture,
                        out frameTime);
                }

                if (frameTime <= 0 || frameTime > 1000)
                    continue;

                string swapChain = "default";

                if (swapChainIndex >= 0 &&
                    values.Length > swapChainIndex)
                {
                    swapChain = values[swapChainIndex].Trim();

                    if (string.IsNullOrEmpty(swapChain))
                        swapChain = "default";
                }

                var key = (pid, swapChain);

                if (!frameTimes.TryGetValue(key, out FrameWindow? window))
                {
                    window = new FrameWindow();
                    frameTimes[key] = window;
                }

                window.Times.Enqueue(frameTime);
                window.Updated = DateTime.UtcNow;

                while (window.Times.Count > 30)
                    window.Times.Dequeue();

                if (window.Times.Count < 2)
                    continue;

                DateTime now = DateTime.UtcNow;
                double bestFps = 0;

                foreach (var item in frameTimes)
                {
                    if (item.Key.Pid != pid)
                        continue;

                    FrameWindow candidate = item.Value;

                    if ((now - candidate.Updated).TotalSeconds > 2)
                        continue;

                    if (candidate.Times.Count < 2)
                        continue;

                    double average = candidate.Times.Average();

                    if (average <= 0)
                        continue;

                    double candidateFps = 1000.0 / average;

                    if (candidateFps > bestFps)
                        bestFps = candidateFps;
                }

                if (bestFps > 0 && bestFps < 1000)
                    ProcessFpsUpdated?.Invoke(pid, bestFps);
            }

            string errorText =
                await process.StandardError.ReadToEndAsync();

            await process.WaitForExitAsync();

            if (process.ExitCode != 0)
            {
                string message = string.IsNullOrWhiteSpace(errorText)
                    ? $"PresentMon завершился с кодом {process.ExitCode}."
                    : errorText.Trim();

                ReportError(message);
            }
        }
        catch (Exception ex)
        {
            try
            {
                if (!process.HasExited)
                    ReportError("Ошибка чтения данных PresentMon:\n" + ex.Message);
            }
            catch
            {
                // Процесс уже закрыт.
            }
        }
        finally
        {
            lock (_lock)
            {
                if (ReferenceEquals(_process, process))
                    _process = null;
            }

            process.Dispose();
        }
    }

    private static void StopExistingSession(string exePath)
    {
        try
        {
            if (!File.Exists(exePath))
                return;

            var stopInfo = new ProcessStartInfo
            {
                FileName = exePath,
                Arguments = $"--session_name {SessionName} --stop_existing_session",
                UseShellExecute = false,
                CreateNoWindow = true
            };

            using Process? stopProcess = Process.Start(stopInfo);

            stopProcess?.WaitForExit(3000);
        }
        catch
        {
            // Если старой сессии нет, продолжаем запуск.
        }
    }

    private static int FindColumn(string[] headers, string name)
    {
        return Array.FindIndex(
            headers,
            h => string.Equals(
                h.Trim(),
                name,
                StringComparison.OrdinalIgnoreCase));
    }

    private static string[] SplitCsvLine(string line)
    {
        var result = new List<string>();
        var current = new System.Text.StringBuilder();

        bool insideQuotes = false;

        for (int i = 0; i < line.Length; i++)
        {
            char c = line[i];

            if (c == '"')
            {
                if (insideQuotes &&
                    i + 1 < line.Length &&
                    line[i + 1] == '"')
                {
                    current.Append('"');
                    i++;
                }
                else
                {
                    insideQuotes = !insideQuotes;
                }
            }
            else if (c == ',' && !insideQuotes)
            {
                result.Add(current.ToString());
                current.Clear();
            }
            else
            {
                current.Append(c);
            }
        }

        result.Add(current.ToString());

        return result.ToArray();
    }

    private void ReportError(string message)
    {
        if (_errorReported)
            return;

        _errorReported = true;
        ErrorOccurred?.Invoke(message);
    }

    public void Stop()
    {
        Process? process;

        lock (_lock)
        {
            process = _process;
            _process = null;
        }

        string exePath = Path.Combine(
            AppContext.BaseDirectory,
            "PresentMon",
            "PresentMon.exe");

        // Сначала просим PresentMon завершить ETW-сессию штатно.
        StopExistingSession(exePath);

        if (process != null)
        {
            try
            {
                if (!process.HasExited)
                {
                    // Если штатное завершение не сработало,
                    // используем принудительное завершение как запасной вариант.
                    if (!process.WaitForExit(1500))
                        process.Kill(true);
                }
            }
            catch
            {
            }
        }
    }
}
