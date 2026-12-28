using Serilog;
using Serilog.Configuration;
using Serilog.Core;
using Serilog.Events;
using Serilog.Sinks.File;

namespace MarketEra.Api.Services;

public static class SerilogNullLoggerSinkExtensions
{
    public static LoggerConfiguration Null(
        this LoggerSinkConfiguration sinkConfiguration,
        string? path = null,
        RollingInterval rollingInterval = RollingInterval.Infinite,
        int? retainedFileCountLimit = null,
        string? outputTemplate = null,
        IFormatProvider? formatProvider = null,
        long? fileSizeLimitBytes = null,
        int? bufferedCount = null,
        string? formatter = null,
        bool? shared = null,
        TimeSpan? flushToDiskInterval = null)
        => sinkConfiguration.Sink(NullLogEventSink.Instance);

    private sealed class NullLogEventSink : ILogEventSink
    {
        public static readonly NullLogEventSink Instance = new();

        public void Emit(LogEvent logEvent) { }
    }
}