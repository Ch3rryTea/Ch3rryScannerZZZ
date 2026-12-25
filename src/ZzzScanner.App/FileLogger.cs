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
        try
        {
            Directory.CreateDirectory(_logDirectory);
        }
        catch (IOException)
        {
            // Log directory could not be created; writes will degrade gracefully.
        }
        catch (UnauthorizedAccessException)
        {
            // Log directory is not writable; writes will degrade gracefully.
        }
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
            try
            {
                Directory.CreateDirectory(_logDirectory);
                File.AppendAllText(logFile, formatted + Environment.NewLine);
            }
            catch (IOException)
            {
                // Ignore transient lock or I/O failures so logging never crashes callers.
            }
            catch (UnauthorizedAccessException)
            {
                // Ignore unwritable log directory errors so logging never crashes callers.
            }
        }

        MessageLogged?.Invoke(formatted);
    }
}
