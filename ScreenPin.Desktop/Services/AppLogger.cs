using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace ScreenPin.Services;

public static class AppLogger
{
    private const long MaxFileBytes = 1024 * 1024;
    private const int MaxFiles = 4;
    private static readonly object Sync = new();
    private static readonly Dictionary<string, DateTimeOffset> LastWritten = new();
    private static readonly TimeSpan RepeatInterval = TimeSpan.FromMinutes(1);

    [System.Diagnostics.Conditional("DEBUG")]
    public static void Info(string location, string message)
    {
        Write(location, message, false);
    }

    public static void Error(string location, Exception exception)
    {
        try
        {
            string exceptionText = exception.ToString();
            if (exceptionText.Length > 8000)
                exceptionText = exceptionText[..8000] + " [truncated]";
            string loggerStack = Environment.StackTrace;
            if (loggerStack.Length > 8000)
                loggerStack = loggerStack[..8000] + " [truncated]";
            Write(location, exceptionText + Environment.NewLine +
                "Logger stack:" + Environment.NewLine + loggerStack, true);
        }
        catch { }
    }

    private static void Write(string location, string message, bool throttle)
    {
        try
        {
            lock (Sync)
            {
                DateTimeOffset now = DateTimeOffset.UtcNow;
                string key = location + "|" + message;
                if (throttle && LastWritten.TryGetValue(key, out var last) &&
                    now - last < RepeatInterval)
                    return;

                string directory = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "ScreenPin", "Logs");
                Directory.CreateDirectory(directory);
                string current = Path.Combine(directory, "screenpin.log");
                string entry = $"{DateTimeOffset.Now:O} [{location}] {message}{Environment.NewLine}";
                long entryBytes = Encoding.UTF8.GetByteCount(entry);

                if (File.Exists(current) &&
                    new FileInfo(current).Length + entryBytes > MaxFileBytes)
                {
                    for (int index = MaxFiles - 1; index >= 1; index--)
                    {
                        string destination = Path.Combine(directory, $"screenpin.{index}.log");
                        string source = index == 1
                            ? current
                            : Path.Combine(directory, $"screenpin.{index - 1}.log");
                        if (File.Exists(source))
                            File.Move(source, destination, overwrite: true);
                    }
                }

                File.AppendAllText(current, entry, Encoding.UTF8);
                if (throttle)
                {
                    if (LastWritten.Count >= 128)
                        LastWritten.Clear();
                    LastWritten[key] = now;
                }
            }
        }
        catch
        {
            // Logging must never interrupt the application or resource cleanup.
        }
    }
}
