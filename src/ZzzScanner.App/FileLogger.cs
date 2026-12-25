using System.Globalization;

namespace ZzzScanner.App;

public sealed class FileLogger
{
    private readonly string _logDirectory;
    private readonly object _sync = new();

    public FileLogger(string logDirectory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(logDirectory);
        _logDirectory = logDirectory;
        Directory.CreateDirectory(_logDirectory);
    }

    public event Action<string>? MessageLogged;

    public void Info(string message) => Write("INFO", message);

    public void Warn(string message) => Write("WARN", message);

    public void Error(string message) => Write("ERROR", message);

    private void Write(string level, string message)
    {
        DateTime now = DateTime.Now;
        string formatted = string.Create(
            CultureInfo.InvariantCulture,
            $"[{now:HH:mm:ss}] [{level}] {message}");

        string logFile = Path.Combine(
            _logDirectory,
            string.Create(CultureInfo.InvariantCulture, $"scanner-{now:yyyyMMdd}.log"));

        lock (_sync)
        {
            File.AppendAllText(logFile, formatted + Environment.NewLine);
        }

        MessageLogged?.Invoke(formatted);
    }
}
