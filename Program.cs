using JHBlueprintX.Core;

if (args is ["--test"])
{
    SyntaxChecks.Run();
    return 0;
}
if (args.Length != 1)
{
    Console.Error.WriteLine("dotnet run -- <file.effect> | --test");
    return 2;
}
try
{
    var result = EffectSource.Parse(File.ReadAllText(args[0]));
    Console.WriteLine(result.GamePath);
    Console.WriteLine($"properties {result.Properties.Count}, modifiers {result.Modifiers.Count}, events {result.Events.Count}");
    foreach (var ev in result.Events)
    {
        var pos = ev.Position;
        Console.WriteLine($"on {ev.Name} at {pos.Line}:{pos.Column}, conditions {ev.Condition?.Terms.Count ?? 0}");
    }
    return 0;
}
catch (SourceException error)
{
    var d = error.Diagnostic;
    Console.Error.WriteLine($"{d.Code} {d.Line}:{d.Column} {d.Message}");
    return 1;
}
catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException)
{
    Console.Error.WriteLine("无法读取输入文件。");
    return 2;
}
