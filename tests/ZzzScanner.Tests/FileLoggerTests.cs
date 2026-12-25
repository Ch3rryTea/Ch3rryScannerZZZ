using System.Globalization;
using Xunit;
using ZzzScanner.App;

namespace ZzzScanner.Tests;

public sealed class FileLoggerTests
{
    [Fact]
    public void Info_WritesDailyLogFileAndRaisesMessageLogged()
    {
        string tempDir = Path.Combine(Path.GetTempPath(), $"zzz_logger_{Guid.NewGuid():N}");
        try
        {
            var logger = new FileLogger(tempDir);
            string? received = null;
            logger.MessageLogged += line => received = line;

            logger.Info("Scanner started.");

            Assert.NotNull(received);
            Assert.Contains("[INFO] Scanner started.", received, StringComparison.Ordinal);

            string expectedFile = Path.Combine(
                tempDir,
                string.Create(CultureInfo.InvariantCulture, $"scanner-{DateTime.Now:yyyyMMdd}.log"));
            Assert.True(File.Exists(expectedFile));
            string content = File.ReadAllText(expectedFile);
            Assert.Contains("[INFO] Scanner started.", content, StringComparison.Ordinal);
        }
        finally
        {
            if (Directory.Exists(tempDir))
            {
                Directory.Delete(tempDir, recursive: true);
            }
        }
    }

    [Fact]
    public void Error_WhenLogFileIsLocked_DoesNotThrowAndStillRaisesEvent()
    {
        string tempDir = Path.Combine(Path.GetTempPath(), $"zzz_logger_locked_{Guid.NewGuid():N}");
        try
        {
            Directory.CreateDirectory(tempDir);
            string logFile = Path.Combine(
                tempDir,
                string.Create(CultureInfo.InvariantCulture, $"scanner-{DateTime.Now:yyyyMMdd}.log"));

            using var exclusiveLock = new FileStream(logFile, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);

            var logger = new FileLogger(tempDir);
            string? received = null;
            logger.MessageLogged += line => received = line;

            Exception? ex = Record.Exception(() => logger.Error("Locked log test."));

            Assert.Null(ex);
            Assert.NotNull(received);
            Assert.Contains("[ERROR] Locked log test.", received, StringComparison.Ordinal);
        }
        finally
        {
            if (Directory.Exists(tempDir))
            {
                Directory.Delete(tempDir, recursive: true);
            }
        }
    }
}
