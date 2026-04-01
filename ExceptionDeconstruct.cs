using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.Json.Serialization;
using System.Threading.Tasks;

namespace MimirLogger
{
    public sealed class ExceptionDeconstruct
    {
        [JsonPropertyName("message")]
        public string Message { get; init; } = string.Empty;

        [JsonPropertyName("exceptionType")]
        public string ExceptionType { get; init; } = string.Empty;

        [JsonPropertyName("method")]
        public string Method { get; init; } = string.Empty;

        [JsonPropertyName("fileName")]
        public string FileName { get; init; } = string.Empty;

        [JsonPropertyName("line")]
        public int Line { get; init; }

        /// <summary>Prettified stack frames. Always an array (never null) for clean JSON.</summary>
        [JsonPropertyName("stackLines")]
        public List<string> StackLines { get; init; } = [];

        /// <summary>Inner / aggregate exceptions. Always an array (never null) for clean JSON.</summary>
        [JsonPropertyName("innerExceptions")]
        public List<ExceptionDeconstruct> InnerExceptions { get; init; } = [];

        public ExceptionDeconstruct() { }

        public ExceptionDeconstruct(Exception ex)
        {
            Message = ex.Message;
            ExceptionType = ex.GetType().ToString();

            if (ex is AggregateException agg)
            {
                InnerExceptions = agg.InnerExceptions
                    .Select(inner => new ExceptionDeconstruct(inner))
                    .ToList();
            }
            else if (ex.InnerException is not null)
            {
                InnerExceptions.Add(new ExceptionDeconstruct(ex.InnerException));
            }

            var lines = (ex.StackTrace ?? "")
                .Split('\n')
                .Select(l => l.Replace("\r", ""))
                .Where(l => !string.IsNullOrWhiteSpace(l))
                .ToArray();

            var stackCount = 0;
            var method = string.Empty;
            var fileName = "System/NET Exception";
            var lineNumber = 0;

            try
            {
                for (var i = 0; i < lines.Length; i++)
                {
                    var line = lines[i];

                    if (i == 0)
                    {
                        var subStrings = line.Split(new[] { " in " }, StringSplitOptions.RemoveEmptyEntries);
                        var methodStrings = subStrings[0].Split(new[] { "   at " }, StringSplitOptions.RemoveEmptyEntries);
                        var fileStrings = subStrings.Length > 1
                            ? subStrings[1].Split(new[] { ":line " }, StringSplitOptions.RemoveEmptyEntries)
                            : [subStrings[0], string.Empty];

                        method = methodStrings[^1];
                        fileName = fileStrings[0].Contains(".cs") ? fileStrings[0] : "System/NET Exception";
                        _ = int.TryParse(fileStrings.Length > 1 ? fileStrings[1] : "0", out lineNumber);
                        StackLines.Add(method);
                    }
                    else if (line.StartsWith("---"))
                    {
                        stackCount++;
                        StackLines.Add($"=== Sub-stack {stackCount} ===");
                    }
                    else
                    {
                        StackLines.Add(line.Replace("   at ", " @ "));
                    }
                }
            }
            catch
            {
                // Fallback: emit raw stack lines rather than throwing during error handling
                stackCount = 0;
                StackLines.Clear();
                foreach (var line in lines)
                {
                    if (line.StartsWith("---"))
                    {
                        stackCount++;
                        StackLines.Add($"=== Sub-stack {stackCount} ===");
                    }
                    else
                    {
                        StackLines.Add(line);
                    }
                }
            }

            Method = method;
            FileName = fileName;
            Line = lineNumber;
        }
    }
}