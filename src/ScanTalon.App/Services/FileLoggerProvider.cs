using System.IO;
using Microsoft.Extensions.Logging;

namespace ScanTalon.App.Services;

/// <summary>Minimal log file (%LOCALAPPDATA%\ScanTalon\scantalon.log), useful when a scanner misbehaves.</summary>
internal sealed class FileLoggerProvider : ILoggerProvider
{
    private const long MaxSize = 2 * 1024 * 1024;
    private readonly string _path;
    private readonly Lock _lock = new();

    public FileLoggerProvider(string folder)
    {
        Directory.CreateDirectory(folder);
        _path = Path.Combine(folder, "scantalon.log");
        if (File.Exists(_path) && new FileInfo(_path).Length > MaxSize)
            File.Move(_path, _path + ".old", overwrite: true);
    }

    public ILogger CreateLogger(string categoryName) => new FileLogger(this, categoryName);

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
            }
        }
    }

    private sealed class FileLogger(FileLoggerProvider provider, string category) : ILogger
    {
        private readonly string _category = category[(category.LastIndexOf('.') + 1)..];

        // Our own messages from Information; framework chatter (HttpClient etc.) only from Warning.
        private readonly LogLevel _minimum = category.StartsWith("ScanTalon.", StringComparison.Ordinal)
            ? LogLevel.Information
            : LogLevel.Warning;

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => logLevel >= _minimum;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (!IsEnabled(logLevel)) return;
            var line = $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {logLevel,-11} {_category}: {formatter(state, exception)}";
            if (exception is not null) line += Environment.NewLine + exception;
            provider.Write(line);
        }
    }
}
