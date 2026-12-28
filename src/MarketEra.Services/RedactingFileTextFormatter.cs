using Serilog.Events;
using Serilog.Formatting;

namespace MarketEra.Api.Services;

public sealed class RedactingFileTextFormatter : ITextFormatter
{
    private readonly string[] _secrets;

    public RedactingFileTextFormatter() => _secrets = BackendLoggingSecrets.GetCapturedSecrets();

    public void Format(LogEvent logEvent, TextWriter output)
    {
        var message = BackendLoggingSecrets.Redact(logEvent.RenderMessage(), _secrets);
        output.Write(logEvent.Timestamp.ToString("yyyy-MM-dd HH:mm:ss.fff zzz"));
        output.Write(" [");
        output.Write(logEvent.Level);
        output.Write("] ");
        output.WriteLine(message);
        if (logEvent.Exception is { } error)
            output.WriteLine(BackendLoggingSecrets.Redact(error.ToString(), _secrets));
    }
}