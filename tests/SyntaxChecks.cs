using JHBlueprintX.Core;

internal static class SyntaxChecks
{
    private static void Check(bool ok, string label)
    {
        if (!ok) throw new InvalidOperationException(label);
    }

    private static void Expect(string source, string code, int? line = null, int? column = null)
    {
        try { EffectSource.Parse(source); }
        catch (SourceException e)
        {
            var d = e.Diagnostic;
            Check(d.Code == code, $"应返回 {code}，收到 {d.Code}");
            if (line.HasValue) Check(d.Line == line && d.Column == column, "诊断位置错误");
            return;
        }
        throw new InvalidOperationException($"缺少预期诊断 {code}");
    }

    public static void Run()
    {
        var source = File.ReadAllText("examples/breeze.effect");
        var result = EffectSource.Parse(source);
        Check(result.GamePath == "/Demo/Breeze", "路径");
        Check(result.Properties[1].Value is EffectArray { Items.Count: 2 }, "数组");
        Check(result.Modifiers.Single().Magnitude.Arguments.Single() is EffectNumber { Value: 2.5 }, "数字");
        var ev = result.Events.Single();
        Check(ev.Name == "Enter" && ev.Condition?.Terms.Count == 2, "条件合取");
        var branch = (EffectIf)ev.Statements.Single();
        Check(branch.Else.Count == 1, "分支");
        var call = ((EffectAction)branch.Then.Single()).Call;
        Check(call.Arguments.Single() is EffectString { Value: "微风" }, "字符串");
        var duplicate = File.ReadAllText("examples/duplicate.effect").ReplaceLineEndings("\n");
        foreach (var nl in new[] { "\n", "\r\n", "\r" })
            Expect(duplicate.ReplaceLineEndings(nl), "JHX605", 3, 5);
        Expect("effect \"x\" { duration 1e; }", "JHX603");
        Expect("effect \"x\" { duration 1 }", "JHX604");
        Expect("effect \"x\" { unknown 3; }", "JHX606");
        Expect("effect \"x\" {}", "JHX608");
        Expect("effect \"x\" { /*", "JHX602");
        Expect("effect \"x\" { duration " + new string('[', 80) + "1" + new string(']', 80) + "; }", "JHX609");
        Console.WriteLine("语法树与错误定位检查通过。");
    }
}
