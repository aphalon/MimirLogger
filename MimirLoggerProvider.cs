using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MimirLogger;
using System.Collections.Concurrent;
using System.Text.Json;

[ProviderAlias("Mimir")]
public sealed class MimirLoggerProvider : ILoggerProvider
{
    private readonly MimirLoggerOptions _options;
    private readonly ConcurrentQueue<LogEntry> _logQueue = new();
    private readonly Timer _autoFlushTimer;
    private readonly object _writeLock = new();

    private StreamWriter? _logWriter;
    private string _currentLogFile = string.Empty;
    private DateTime _logDate;
    private int _rowsWritten;
    private bool _disposed;

    public MimirLoggerProvider(IOptions<MimirLoggerOptions> options)
    {
        _options = options.Value; // Extract the actual options class from the wrapper
        _logDate = DateTime.Now;

        var logDir = Path.Combine(_options.BaseLogDirectory, _options.LogType);
        if (!Directory.Exists(logDir)) Directory.CreateDirectory(logDir);
        _options.BaseLogDirectory = logDir;

        _autoFlushTimer = new Timer(_ => FlushQueue(), null, _options.AutoFlushLoopDelay, _options.AutoFlushLoopDelay);
    }

    public MimirLoggerProvider(MimirLoggerOptions options)
    {
        _options = options;
        _logDate = DateTime.Now;

        var logDir = Path.Combine(_options.BaseLogDirectory, _options.LogType);
        if (!Directory.Exists(logDir)) Directory.CreateDirectory(logDir);
        _options.BaseLogDirectory = logDir;

        // Timer flushes periodically
        _autoFlushTimer = new Timer(_ => FlushQueue(), null, _options.AutoFlushLoopDelay, _options.AutoFlushLoopDelay);
    }

    public ILogger CreateLogger(string categoryName) => new CustomFileLogger(categoryName, this);

    internal void EnqueueLog(LogEntry entry)
    {
        _logQueue.Enqueue(entry);

        // Auto-flush based on row count
        if (Interlocked.Increment(ref _rowsWritten) % _options.FlushAfter == 0)
        {
            FlushQueue();
        }
    }

    private void FlushQueue()
    {
        if (_logQueue.IsEmpty) return;

        lock (_writeLock)
        {
            EnsureLogOpen();
            if (_logWriter == null) return;

            while (_logQueue.TryDequeue(out var entry))
            {
                if (_options.LogFormat == LogFormats.Json)
                {
                    var obj = new Dictionary<string, object?>
                    {
                        ["created"] = entry.Timestamp,
                        ["category"] = entry.Category,
                        ["level"] = entry.LogLevel.ToString(),
                        ["threadId"] = entry.ThreadId,
                        ["message"] = entry.Message
                    };

                    if (entry.Exception != null)
                        obj["exception"] = new ExceptionDeconstruct(entry.Exception);

                    _logWriter.WriteLine(JsonSerializer.Serialize(obj));
                }
                else // Text Format
                {
                    var ts = entry.Timestamp.ToString("HH:mm:ss");
                    var levelChar = GetLevelChar(entry.LogLevel);
                    var thread = $"[{entry.ThreadId:X2}:{levelChar}]";

                    _logWriter.WriteLine($"{ts} {thread} [{entry.Category}] {entry.Message}");

                    if (entry.Exception != null)
                    {
                        var flatException = string.Join(" | ",
                                    entry.Exception.ToString()
                                        .Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)
                                        .Select(line => line.Trim()));

                        _logWriter.WriteLine($"{ts} {thread} [{entry.Category}] => {flatException}");
                    }
                }
            }
            _logWriter.Flush();
        }
    }

    private void EnsureLogOpen()
    {
        var now = DateTime.Now;
        // Roll over if crossing midnight in Day mode
        if (_logWriter == null || (_options.FilenameType == LogFilenameTypes.Day && now.Date > _logDate.Date))
        {
            _logWriter?.Dispose();

            var extension = _options.LogFormat == LogFormats.Json ? "jsonl" : "log";
            var filename = _options.FilenameType == LogFilenameTypes.Day
                ? $"{now:yyyy-MM-dd}.{extension}"
                : $"{now:yyyy-MM-dd_HHmmss}.{extension}";

            var fullPath = Path.Combine(_options.BaseLogDirectory, filename);
            _logWriter = new StreamWriter(fullPath, append: true);
            _logDate = now;
            _currentLogFile = filename;

            // Trigger cleanup after opening the new file
            CleanupOldLogs();
        }
    }

    private static char GetLevelChar(LogLevel level) => level switch
    {
        LogLevel.Trace => 'V', // Verbose
        LogLevel.Debug => 'D',
        LogLevel.Information => 'I',
        LogLevel.Warning => 'W',
        LogLevel.Error => 'E',
        LogLevel.Critical => 'F', // Fatal
        _ => 'U'
    };

    private void CleanupOldLogs()
    {
        // If set to 0 or less, cleanup is disabled
        if (_options.RetentionDays <= 0) return;

        try
        {
            var cutoff = DateTime.Now.Date.AddDays(-_options.RetentionDays);
            var dirInfo = new DirectoryInfo(_options.BaseLogDirectory);

            if (!dirInfo.Exists) return;

            // Clean up both possible formats just in case the format setting was changed
            var extensions = new[] { "*.log", "*.jsonl" };

            foreach (var ext in extensions)
            {
                foreach (var file in dirInfo.GetFiles(ext))
                {
                    if (file.LastWriteTime < cutoff)
                    {
                        try
                        {
                            file.Delete();
                        }
                        catch
                        {
                            // Swallow individual file deletion errors (e.g., file locked by another process)
                        }
                    }
                }
            }
        }
        catch
        {
            // Swallow directory access errors so log initialization never brings down the app
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _autoFlushTimer?.Dispose();
        FlushQueue();
        _logWriter?.Dispose();
    }
}

public class LogEntry
{
    public DateTime Timestamp { get; init; } = DateTime.Now;
    public int ThreadId { get; init; } = Thread.CurrentThread.ManagedThreadId;
    public LogLevel LogLevel { get; init; }
    public string Category { get; init; } = string.Empty;
    public string Message { get; init; } = string.Empty;
    public Exception? Exception { get; init; }
}

public sealed class CustomFileLogger : ILogger
{
    private readonly string _categoryName;
    private readonly MimirLoggerProvider _provider;

    public CustomFileLogger(string categoryName, MimirLoggerProvider provider)
    {
        _categoryName = categoryName;
        _provider = provider;
    }

    public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null; // Scopes omitted for simplicity

    public bool IsEnabled(LogLevel logLevel) => logLevel != LogLevel.None;

    public void Log<TState>(
        LogLevel logLevel,
        EventId eventId,
        TState state,
        Exception? exception,
        Func<TState, Exception?, string> formatter)
    {
        if (!IsEnabled(logLevel)) return;

        _provider.EnqueueLog(new LogEntry
        {
            LogLevel = logLevel,
            Category = _categoryName,
            Message = formatter(state, exception),
            Exception = exception
        });
    }
}