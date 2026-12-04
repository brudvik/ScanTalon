using System.IO;
using Microsoft.Extensions.Logging;

namespace ScanTalon.App.Services;

/// <summary>
/// A minimal log file in <c>%LOCALAPPDATA%\ScanTalon\scantalon.log</c>, for finding out afterwards
/// why a scanner misbehaved (requests, HTTP status codes, timings).
/// </summary>
/// <remarks>
/// Deliberately simple instead of a logging library: one file, appended line by line under a lock,
/// rotated to <c>scantalon.log.old</c> at start-up once it passes <see cref="MaxSize"/>. Writing is
/// synchronous, which is fine for the few lines per scan the app produces.
/// </remarks>
internal sealed class FileLoggerProvider : ILoggerProvider
{
    /// <summary>Size at which the log is set aside at the next start, so it never grows without bound.</summary>
    private const long MaxSize = 2 * 1024 * 1024;

    private readonly string _path;

    /// <summary>Serialises writes from loggers on different threads.</summary>
    private readonly Lock _lock = new();

    /// <summary>Creates the provider, writing to <c>scantalon.log</c> in <paramref name="folder"/>.</summary>
    public FileLoggerProvider(string folder)
    {
        Directory.CreateDirectory(folder);
        _path = Path.Combine(folder, "scantalon.log");
        if (File.Exists(_path) && new FileInfo(_path).Length > MaxSize)
            File.Move(_path, _path + ".old", overwrite: true);
    }

    /// <inheritdoc />
    public ILogger CreateLogger(string categoryName) => new FileLogger(this, categoryName);

    /// <summary>Nothing to release: the file is opened and closed for every line.</summary>
    public void Dispose()
    {
    }

    private void Write(string line)
    {
        lock (_lock)
        {
            try
            {
                File.AppendAllText(_path, line + Environment.NewLine);
            }
            catch (IOException)
            {
                // A locked or full disk must never break scanning; the line is simply lost.
            }
        }
    }

    /// <summary>The logger for one category (usually a class name).</summary>
    private sealed class FileLogger(FileLoggerProvider provider, string category) : ILogger
    {
        /// <summary>The class name without its namespace, to keep lines short.</summary>
        private readonly string _category = category[(category.LastIndexOf('.') + 1)..];

        // Our own messages from Information; framework chatter (HttpClient etc.) only from Warning.
        private readonly LogLevel _minimum = category.StartsWith("ScanTalon.", StringComparison.Ordinal)
            ? LogLevel.Information
            : LogLevel.Warning;

        /// <summary>Scopes are not written to the file.</summary>
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        /// <inheritdoc />
        public bool IsEnabled(LogLevel logLevel) => logLevel >= _minimum;

        /// <summary>Writes one line: time, level, class and message, followed by the exception if any.</summary>
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (!IsEnabled(logLevel)) return;
            var line = $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {logLevel,-11} {_category}: {formatter(state, exception)}";
            if (exception is not null) line += Environment.NewLine + exception;
            provider.Write(line);
        }
    }
}
