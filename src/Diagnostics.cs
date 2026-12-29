namespace JHBlueprintX.Core;

public record Diagnostic(string Severity, string Code, string Message, string? Function = null, int Line = 0, int Column = 0, string? DocumentId = null, string? File = null);

public sealed class SourceException(Diagnostic diagnostic) : Exception(diagnostic.Message)
{
    public Diagnostic Diagnostic { get; } = diagnostic;
}
