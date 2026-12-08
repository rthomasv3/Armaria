using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading.Channels;
using System.Threading.Tasks;
using Armaria.Server.Logging.Abstractions;
using Armaria.Server.Storage;
using Armaria.Server.Storage.Abstractions;

namespace Armaria.Server.Logging;

// Lines are formatted when logged (so the time is when it happened) and queued; one
// background task writes each batch to the console and to the day's file, then flushes.
// Created in Program before anything else, so startup failures are logged too.
public sealed class LogService : ILogService, IDisposable
{
    private static readonly TimeSpan WaitLimit = TimeSpan.FromSeconds(5);
    private static readonly UTF8Encoding Utf8NoBom = new UTF8Encoding(false);

    private readonly string _directory;
    private readonly LogSeverity _minimum;
    private readonly int _retentionDays;
    private readonly IFileSystem _files;
    private readonly TimeProvider _time;
    private readonly TextWriter _console;
    private readonly Channel<LogEntry> _queue;
    private readonly Task _writer;

    // Only the writer task touches these. _file is null when the day's file couldn't be
    // opened: the console still gets everything, and the next day tries again.
    private DateOnly _fileDate;
    private StreamWriter _file;

    public LogService(ServerConfig config, IFileSystem files, TimeProvider time, TextWriter console)
    {
        _directory = config.LogsDirectory;
        _minimum = config.LogLevel;
        _retentionDays = config.LogRetentionDays;
        _files = files;
        _time = time;
        _console = console;
        _queue = Channel.CreateUnbounded<LogEntry>(new UnboundedChannelOptions { SingleReader = true });
        _writer = Task.Run(WriteLoopAsync);
    }

    public bool IsEnabled(LogSeverity severity)
    {
        return severity >= _minimum;
    }

    public void Write(LogSeverity severity, string message, Exception exception = null)
    {
        if (IsEnabled(severity))
        {
            DateTimeOffset now = _time.GetLocalNow();
            _queue.Writer.TryWrite(new LogEntry
            {
                Date = DateOnly.FromDateTime(now.DateTime),
                Line = LogLine.Format(now, severity, message, exception),
            });
        }
    }

    public void Debug(string message)
    {
        Write(LogSeverity.Debug, message);
    }

    public void Info(string message)
    {
        Write(LogSeverity.Info, message);
    }

    public void Warn(string message, Exception exception = null)
    {
        Write(LogSeverity.Warn, message, exception);
    }

    public void Error(string message, Exception exception = null)
    {
        Write(LogSeverity.Error, message, exception);
    }

    public void Flush()
    {
        TaskCompletionSource done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        if (_queue.Writer.TryWrite(new LogEntry { Flushed = done }))
        {
            done.Task.Wait(WaitLimit);
        }
    }

    // Writes whatever is still queued, then closes the file. Anything logged afterwards
    // is dropped.
    public void Dispose()
    {
        _queue.Writer.TryComplete();
        _writer.Wait(WaitLimit);
    }

    private async Task WriteLoopAsync()
    {
        ChannelReader<LogEntry> reader = _queue.Reader;
        StringBuilder consoleText = new StringBuilder();
        List<TaskCompletionSource> flushed = new List<TaskCompletionSource>();
        while (await reader.WaitToReadAsync().ConfigureAwait(false))
        {
            while (reader.TryRead(out LogEntry entry))
            {
                if (entry.Flushed != null)
                {
                    flushed.Add(entry.Flushed);
                }
                else
                {
                    consoleText.Append(entry.Line);
                    WriteToFile(entry);
                }
            }

            WriteToConsole(consoleText.ToString());
            consoleText.Clear();
            FlushFile();
            foreach (TaskCompletionSource done in flushed)
            {
                done.TrySetResult();
            }
            flushed.Clear();
        }
        CloseFile();
    }

    private void WriteToConsole(string text)
    {
        if (text.Length > 0)
        {
            try
            {
                _console.Write(text);
                _console.Flush();
            }
            catch (Exception)
            {
                // Nowhere left to report it; the file still has the lines.
            }
        }
    }

    private void WriteToFile(LogEntry entry)
    {
        if (entry.Date != _fileDate)
        {
            OpenFile(entry.Date);
        }
        if (_file != null)
        {
            try
            {
                _file.Write(entry.Line);
            }
            catch (Exception e)
            {
                FileFailed(e);
            }
        }
    }

    private void OpenFile(DateOnly date)
    {
        CloseFile();
        _fileDate = date;
        try
        {
            _file = new StreamWriter(_files.OpenAppend(Path.Combine(_directory, LogFileNames.For(date))), Utf8NoBom);
        }
        catch (Exception e)
        {
            FileFailed(e);
        }
        DeleteOldFiles(date);
    }

    // Keeps today's file and the previous ARMARIA_LOG_RETENTION_DAYS days.
    private void DeleteOldFiles(DateOnly today)
    {
        DateOnly oldestKept = today.AddDays(-_retentionDays);
        try
        {
            foreach (FileDetails file in _files.ListFiles(_directory))
            {
                if (LogFileNames.TryParse(file.Name, out DateOnly date) && date < oldestKept)
                {
                    _files.DeleteFile(Path.Combine(_directory, file.Name));
                }
            }
        }
        catch (Exception e)
        {
            Warn($"Couldn't delete old log files in {_directory}.", e);
        }
    }

    // Queued like any other line, so it reaches the console (and the file, if it works).
    private void FileFailed(Exception e)
    {
        CloseFile();
        Error($"Can't write the log file in {_directory}; logging to the console only until tomorrow.", e);
    }

    private void FlushFile()
    {
        if (_file != null)
        {
            try
            {
                _file.Flush();
            }
            catch (Exception e)
            {
                FileFailed(e);
            }
        }
    }

    private void CloseFile()
    {
        if (_file != null)
        {
            StreamWriter file = _file;
            _file = null;
            try
            {
                file.Dispose();
            }
            catch (Exception)
            {
                // Already failing; FileFailed has reported it.
            }
        }
    }

    private sealed class LogEntry
    {
        public DateOnly Date { get; set; }
        public string Line { get; set; }
        // Set on flush markers only.
        public TaskCompletionSource Flushed { get; set; }
    }
}
