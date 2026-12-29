using System.Globalization;
using System.Text.Json;

namespace JHBlueprintX.Core;

public record EffectPosition(int Line, int Column, int Offset);
public record EffectDefinition(string GamePath, IReadOnlyList<EffectProperty> Properties,
    IReadOnlyList<EffectModifier> Modifiers, IReadOnlyList<EffectEvent> Events, EffectPosition Position);
public record EffectProperty(string Name, EffectValue Value, EffectPosition Position);
public record EffectModifier(string Attribute, string Operation, EffectCall Magnitude, EffectPosition Position, EffectValue? Channel = null);
public record EffectEvent(string Name, EffectCondition? Condition,
    IReadOnlyList<EffectStatement> Statements, EffectPosition Position);
public record EffectCondition(IReadOnlyList<EffectCall> Terms, EffectPosition Position);
public abstract record EffectStatement(EffectPosition Position);
public record EffectAction(EffectCall Call, EffectPosition Position) : EffectStatement(Position);
public record EffectIf(EffectCondition Condition, IReadOnlyList<EffectStatement> Then,
    IReadOnlyList<EffectStatement> Else, EffectPosition Position) : EffectStatement(Position);

public abstract record EffectValue(EffectPosition Position);
public record EffectNumber(double Value, string Text, EffectPosition Position) : EffectValue(Position);
public record EffectString(string Value, EffectPosition Position) : EffectValue(Position);
public record EffectBoolean(bool Value, EffectPosition Position) : EffectValue(Position);
public record EffectIdentifier(string Name, EffectPosition Position) : EffectValue(Position);
public record EffectArray(IReadOnlyList<EffectValue> Items, EffectPosition Position) : EffectValue(Position);
public record EffectCall(string Name, IReadOnlyList<EffectValue> Arguments, EffectPosition Position) : EffectValue(Position);

/// <summary>
/// 将独立 GE 配置源码解析成有源码位置的声明树，不执行代码或生成 Kismet 字节码。
/// 函数及枚举的业务含义、参数数量和资源引用由后续配置生成器验证。
/// </summary>
public static class EffectSource
{
    public static EffectDefinition Parse(string source)
    {
        ArgumentNullException.ThrowIfNull(source);
        return new Parser(source).Parse();
    }

    private enum TokenKind
    {
        End, Identifier, String, Number, LeftBrace, RightBrace, LeftParen, RightParen,
        LeftBracket, RightBracket, Comma, Semicolon, And
    }

    private sealed record Token(TokenKind Kind, string Text, EffectPosition Position, string? StringValue = null);

    private static SourceException Error(string code, string message, EffectPosition position)
        => new(new Diagnostic("error", code, message, Line: position.Line, Column: position.Column));

    private sealed class Lexer(string source)
    {
        private int offset;
        private int line = 1;
        private int column = 1;
        private EffectPosition Position => new(line, column, offset);
        private char Current => offset < source.Length ? source[offset] : '\0';
        private char Peek => offset + 1 < source.Length ? source[offset + 1] : '\0';
        private bool AtEnd => offset == source.Length;
        private static bool IsStart(char value) => value is >= 'A' and <= 'Z' or >= 'a' and <= 'z' or '_';
        private static bool IsDigit(char value) => value is >= '0' and <= '9';

        private void Advance()
        {
            // 列号按 UTF-16 代码单元计数，与编辑器的位置坐标一致；CRLF 只计一行。
            if (Current == '\r')
            {
                offset++;
                if (Current == '\n') offset++;
                line++;
                column = 1;
            }
            else if (Current == '\n')
            {
                offset++;
                line++;
                column = 1;
            }
            else
            {
                offset++;
                column++;
            }
        }

        public Token Next()
        {
            SkipTrivia();
            var position = Position;
            if (AtEnd) return new(TokenKind.End, "", position);
            if (IsStart(Current))
            {
                Advance();
                while (IsStart(Current) || IsDigit(Current)) Advance();
                return new(TokenKind.Identifier, source[position.Offset..offset], position);
            }
            if (Current == '"') return ReadString(position);
            if (IsDigit(Current) || Current is '+' or '-' || Current == '.' && IsDigit(Peek))
                return ReadNumber(position);

            var kind = Current switch
            {
                '{' => TokenKind.LeftBrace,
                '}' => TokenKind.RightBrace,
                '(' => TokenKind.LeftParen,
                ')' => TokenKind.RightParen,
                '[' => TokenKind.LeftBracket,
                ']' => TokenKind.RightBracket,
                ',' => TokenKind.Comma,
                ';' => TokenKind.Semicolon,
                '&' when Peek == '&' => TokenKind.And,
                _ => throw Error("JHX601", $"无法识别字符“{Current}”；标识符仅允许英文字母、数字和下划线，且不能以数字开头。", position)
            };
            Advance();
            if (kind == TokenKind.And) Advance();
            return new(kind, source[position.Offset..offset], position);
        }

        private void SkipTrivia()
        {
            while (!AtEnd)
            {
                if (char.IsWhiteSpace(Current) || offset == 0 && Current == '\uFEFF')
                {
                    Advance();
                    continue;
                }
                if (Current == '/' && Peek == '/')
                {
                    Advance();
                    Advance();
                    while (!AtEnd && Current is not '\r' and not '\n') Advance();
                    continue;
                }
                if (Current == '/' && Peek == '*')
                {
                    var start = Position;
                    Advance();
                    Advance();
                    while (!AtEnd && !(Current == '*' && Peek == '/')) Advance();
                    if (AtEnd) throw Error("JHX602", "块注释缺少结束符 */。", start);
                    Advance();
                    Advance();
                    continue;
                }
                break;
            }
        }

        private Token ReadString(EffectPosition position)
        {
            Advance();
            while (!AtEnd)
            {
                if (Current == '"')
                {
                    Advance();
                    var text = source[position.Offset..offset];
                    try
                    {
                        var value = JsonSerializer.Deserialize<string>(text)!;
                        return new(TokenKind.String, text, position, value);
                    }
                    catch (JsonException)
                    {
                        throw Error("JHX602", "字符串包含无效的 JSON 转义或 Unicode 字符。", position);
                    }
                    catch (InvalidOperationException)
                    {
                        throw Error("JHX602", "字符串包含无效的 Unicode 转义。", position);
                    }
                }
                if (Current < ' ') throw Error("JHX602", "字符串中的换行和控制字符必须使用 JSON 转义。", Position);
                if (Current == '\\')
                {
                    Advance();
                    if (AtEnd) break;
                    if (Current < ' ') throw Error("JHX602", "字符串中的换行和控制字符必须使用 JSON 转义。", Position);
                }
                Advance();
            }
            throw Error("JHX602", "字符串缺少结束引号。", position);
        }

        private Token ReadNumber(EffectPosition position)
        {
            if (Current is '+' or '-') Advance();
            bool digits = false;
            while (IsDigit(Current)) { digits = true; Advance(); }
            if (Current == '.')
            {
                Advance();
                while (IsDigit(Current)) { digits = true; Advance(); }
            }
            if (!digits) throw Error("JHX603", "数字必须包含至少一位十进制数字。", position);
            if (Current is 'e' or 'E')
            {
                Advance();
                if (Current is '+' or '-') Advance();
                if (!IsDigit(Current)) throw Error("JHX603", "指数缺少十进制数字。", Position);
                while (IsDigit(Current)) Advance();
            }
            // 拒绝把 12abc、1.2.3 等不完整数字拆成多个貌似有效的令牌。
            if (IsStart(Current) || Current == '.')
                throw Error("JHX603", "数字后不能直接连接标识符或另一个小数点。", Position);
            var text = source[position.Offset..offset];
            if (!double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var value)
                || !double.IsFinite(value) || !float.IsFinite((float)value))
                throw Error("JHX603", "数字必须位于有限单精度浮点范围内。", position);
            return new(TokenKind.Number, text, position);
        }
    }

    private sealed class Parser
    {
        private static readonly HashSet<string> Properties =
            new(["buff", "parent", "duration", "stackLimit", "stacking", "assetTags", "removedAssetTags", "ownedTags", "grant"], StringComparer.Ordinal);
        private readonly Lexer lexer;
        private Token current;
        private int depth;
        private const int MaximumDepth = 64;

        public Parser(string source)
        {
            lexer = new(source);
            current = lexer.Next();
        }

        private Token Take()
        {
            var result = current;
            current = lexer.Next();
            return result;
        }

        private bool At(string text) => current.Kind == TokenKind.Identifier && current.Text == text;
        private bool Accept(TokenKind kind)
        {
            if (current.Kind != kind) return false;
            Take();
            return true;
        }

        private Token Expect(TokenKind kind, string description)
        {
            if (current.Kind != kind)
            {
                var actual = current.Kind == TokenKind.End ? "文件结尾" : $"“{current.Text}”";
                throw Error("JHX604", $"此处需要{description}，实际为{actual}。", current.Position);
            }
            return Take();
        }

        private void Enter()
        {
            if (++depth > MaximumDepth)
                throw Error("JHX609", $"配置嵌套超过 {MaximumDepth} 层。", current.Position);
        }

        public EffectDefinition Parse()
        {
            if (!At("effect")) throw Error("JHX604", "配置源码必须以 effect 声明开始。", current.Position);
            var start = Take().Position;
            var path = Expect(TokenKind.String, "双引号包路径");
            if (string.IsNullOrWhiteSpace(path.StringValue))
                throw Error("JHX608", "effect 包路径不能为空。", path.Position);
            Expect(TokenKind.LeftBrace, "左花括号 {");
            var properties = new List<EffectProperty>();
            var modifiers = new List<EffectModifier>();
            var events = new List<EffectEvent>();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            while (current.Kind is not TokenKind.RightBrace and not TokenKind.End)
            {
                var name = Expect(TokenKind.Identifier, "属性、modifier 或 on 声明");
                if (Properties.Contains(name.Text))
                {
                    if (!seen.Add(name.Text))
                        throw Error("JHX605", $"顶层属性“{name.Text}”重复声明。", name.Position);
                    var value = Value();
                    Expect(TokenKind.Semicolon, "分号 ;");
                    properties.Add(new(name.Text, value, name.Position));
                }
                else if (name.Text == "modifier")
                {
                    var attribute = Expect(TokenKind.Identifier, "属性标识符");
                    var operation = Expect(TokenKind.Identifier, "修饰操作标识符");
                    var magnitude = Call();
                    EffectValue? channel = null;
                    if (At("channel")) { Take(); channel = Value(); }
                    Expect(TokenKind.Semicolon, "分号 ;");
                    modifiers.Add(new(attribute.Text, operation.Text, magnitude, name.Position, channel));
                }
                else if (name.Text == "on")
                {
                    var eventName = Expect(TokenKind.Identifier, "事件标识符");
                    EffectCondition? condition = null;
                    if (At("when")) { Take(); condition = Condition(); }
                    events.Add(new(eventName.Text, condition, Block(), name.Position));
                }
                else throw Error("JHX606", $"不支持顶层声明“{name.Text}”。", name.Position);
            }
            Expect(TokenKind.RightBrace, "右花括号 }");
            Expect(TokenKind.End, "文件结尾；每份源码只允许一个 effect 声明");
            if (properties.Count == 0 && modifiers.Count == 0 && events.Count == 0)
                throw Error("JHX608", "effect 声明不能为空。", start);
            return new(path.StringValue!, properties.ToArray(), modifiers.ToArray(), events.ToArray(), start);
        }

        private IReadOnlyList<EffectStatement> Block()
        {
            Enter();
            try
            {
                Expect(TokenKind.LeftBrace, "动作块左花括号 {");
                var statements = new List<EffectStatement>();
                while (current.Kind is not TokenKind.RightBrace and not TokenKind.End)
                    statements.Add(Statement());
                Expect(TokenKind.RightBrace, "动作块右花括号 }");
                return statements.ToArray();
            }
            finally { depth--; }
        }

        private EffectStatement Statement()
        {
            if (At("if"))
            {
                // else if 也经过深度检查，长条件链不会绕过块嵌套限制。
                Enter();
                try
                {
                    var start = Take().Position;
                    Expect(TokenKind.LeftParen, "if 条件左括号 (");
                    var condition = Condition();
                    Expect(TokenKind.RightParen, "if 条件右括号 )");
                    var then = Block();
                    IReadOnlyList<EffectStatement> otherwise = [];
                    if (At("else"))
                    {
                        Take();
                        otherwise = At("if") ? new[] { Statement() } : Block();
                    }
                    return new EffectIf(condition, then, otherwise, start);
                }
                finally { depth--; }
            }
            var call = Call();
            Expect(TokenKind.Semicolon, "动作后的分号 ;");
            return new EffectAction(call, call.Position);
        }

        private EffectCondition Condition()
        {
            var first = Call();
            var terms = new List<EffectCall> { first };
            while (Accept(TokenKind.And)) terms.Add(Call());
            return new(terms.ToArray(), first.Position);
        }

        private EffectCall Call()
        {
            var name = Expect(TokenKind.Identifier, "函数调用名称");
            return CallAfterName(name);
        }

        private EffectCall CallAfterName(Token name)
        {
            Enter();
            try
            {
                Expect(TokenKind.LeftParen, "函数参数左括号 (");
                var values = new List<EffectValue>();
                if (current.Kind != TokenKind.RightParen)
                {
                    do { values.Add(Value()); } while (Accept(TokenKind.Comma));
                }
                Expect(TokenKind.RightParen, "函数参数右括号 )");
                return new(name.Text, values.ToArray(), name.Position);
            }
            finally { depth--; }
        }

        private EffectValue Value()
        {
            if (current.Kind == TokenKind.String)
            {
                var token = Take();
                return new EffectString(token.StringValue!, token.Position);
            }
            if (current.Kind == TokenKind.Number)
            {
                var token = Take();
                return new EffectNumber(double.Parse(token.Text, NumberStyles.Float, CultureInfo.InvariantCulture),
                    token.Text, token.Position);
            }
            if (current.Kind == TokenKind.Identifier)
            {
                var token = Take();
                if (current.Kind == TokenKind.LeftParen) return CallAfterName(token);
                return token.Text switch
                {
                    "true" => new EffectBoolean(true, token.Position),
                    "false" => new EffectBoolean(false, token.Position),
                    _ => new EffectIdentifier(token.Text, token.Position)
                };
            }
            if (current.Kind == TokenKind.LeftBracket)
            {
                Enter();
                try
                {
                    var start = Take().Position;
                    var values = new List<EffectValue>();
                    if (current.Kind != TokenKind.RightBracket)
                    {
                        do { values.Add(Value()); } while (Accept(TokenKind.Comma));
                    }
                    Expect(TokenKind.RightBracket, "数组右方括号 ]");
                    return new EffectArray(values.ToArray(), start);
                }
                finally { depth--; }
            }
            throw Error("JHX607", "此处需要字符串、数字、布尔值、标识符、数组或函数调用，不能留空。", current.Position);
        }
    }
}
