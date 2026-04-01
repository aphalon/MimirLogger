using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Threading;
using Microsoft.Extensions.Logging;

public enum LogFormats { Text, Json }
public enum LogFilenameTypes { Unique, Day }

public class MimirLoggerOptions
{
    public string BaseLogDirectory { get; set; } = ".";
    public string LogType { get; set; } = "App";
    public LogFormats LogFormat { get; set; } = LogFormats.Text;
    public LogFilenameTypes FilenameType { get; set; } = LogFilenameTypes.Day;
    public int AutoFlushLoopDelay { get; set; } = 1_000;
    public int FlushAfter { get; set; } = 10;

    /// <summary>Number of days to keep log files. Set to 0 to disable cleanup.</summary>
    public int RetentionDays { get; set; } = 30;
}