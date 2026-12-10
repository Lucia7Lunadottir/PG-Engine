using System.Globalization;
using System.Numerics;
using System.Text.RegularExpressions;

namespace PG.Core;

/// <summary>
/// Сколько света даёт шейдер кодом — оценка на процессоре, как Guess у графа (ShaderGraph): живой свет и запекание
/// должны знать, что предмет светится, до того как видеокарта его нарисует (её 11.12, ROADMAP: «свечение шейдера кодом
/// живой свет не видит»). Читаем блок Surface по строкам: свойства материала, числа, float3(…), + − * /, свои переменные,
/// saturate, lerp, max, min, pow, abs. Чего не знаем (шум, текстура, время) — «в среднем 0,5»: свет примерно верный, без нуля.
/// </summary>
public static partial class CodeGlow
{
    private const float Unknown = .5f;
    private static readonly HashSet<string> Types = ["float", "float2", "float3", "float4", "half", "half3", "half4", "int"];

    /// <summary>Оценка Emission по значениям свойств материала (now — по слоту, цвета уже линейные).</summary>
    public static Func<Vector3[], Vector3> For(string surface, IReadOnlyList<(string Name, bool Color, int Slot)> properties) => now =>
    {
        var known = new Dictionary<string, Vector3>(StringComparer.Ordinal);
        foreach (var (name, color, slot) in properties)
            if (slot < now.Length) known[name] = color ? now[slot] : new Vector3(now[slot].X);
        known["Emission"] = Vector3.Zero;
        foreach (var (statement, maybe) in Statements(surface))
            if (Assignment().Match(statement) is { Success: true } m && !Types.Contains(m.Groups["name"].Value))
            {
                var name = m.Groups["name"].Value;
                var value = new Reader(m.Groups["value"].Value, known).Whole();
                var next = m.Groups["op"].Value switch
                {
                    "+=" => known.GetValueOrDefault(name) + value, "-=" => known.GetValueOrDefault(name) - value,
                    "*=" => known.GetValueOrDefault(name) * value, "/=" => known.GetValueOrDefault(name) / Safe(value), _ => value,
                };
                // под условием (if / else): может быть и так, и так — для света берём ярче, чтобы светящееся не потерялось
                known[name] = maybe && known.TryGetValue(name, out var was) ? Vector3.Max(was, next) : next;
            }
        return Vector3.Max(known["Emission"], Vector3.Zero);
    };

    /// <summary>Строки кода без комментариев и скобок блоков. maybe — строка под условием (if, else, цикл): может и не случиться.</summary>
    private static IEnumerable<(string Text, bool Maybe)> Statements(string body)
    {
        var text = Regex.Replace(body, @"//[^\n]*|/\*.*?\*/", "", RegexOptions.Singleline);
        var inside = new Stack<bool>();                 // этот блок { } — под условием?
        foreach (var raw in Regex.Split(text, @"(?<=[;{}])"))
        {
            var s = raw.Trim();
            if (s.EndsWith('{')) { inside.Push(Regex.IsMatch(s, @"^(else|if|for|while)\b")); s = s[..^1].Trim(); }
            if (s == "}") { if (inside.Count > 0) inside.Pop(); continue; }
            bool maybe = inside.Contains(true) || Regex.IsMatch(s, @"^(else|if|for|while)\b");
            s = Regex.Replace(s, @"^(else\s+)?(if|for|while)\s*\((?:[^()]|\((?:[^()]|\([^()]*\))*\))*\)\s*", "").Trim();
            s = Regex.Replace(s, @"^else\s*", "").TrimEnd(';').Trim();
            if (s.Length > 0 && !s.EndsWith('{')) yield return (s, maybe);
        }
    }

    [GeneratedRegex(@"^(?:(?:float[234]?|half[34]?|int)\s+)?(?<name>[A-Za-z_]\w*)\s*(?<op>[+\-*/]?=)(?!=)\s*(?<value>.+)$", RegexOptions.Singleline)]
    private static partial Regex Assignment();

    private static Vector3 Safe(Vector3 v) => new(Math.Abs(v.X) < 1e-6f ? 1 : v.X, Math.Abs(v.Y) < 1e-6f ? 1 : v.Y, Math.Abs(v.Z) < 1e-6f ? 1 : v.Z);

    /// <summary>Разбор выражения: сумма → произведение → множитель → (вызов, число, имя, скобки) с .xyz/.r после.</summary>
    private sealed class Reader(string text, Dictionary<string, Vector3> known)
    {
        private int at;

        public Vector3 Whole()
        {
            try
            {
                return Sum();
            }
            catch (Exception e) when (e is IndexOutOfRangeException or ArgumentException or FormatException)
            {
                return new Vector3(Unknown);
            }
        }

        private char Peek() { Skip(); return at < text.Length ? text[at] : '\0'; }

        private void Skip() { while (at < text.Length && char.IsWhiteSpace(text[at])) at++; }

        private Vector3 Sum()
        {
            var v = Product();
            while (Peek() is '+' or '-')
            {
                bool minus = text[at++] == '-';
                var r = Product();
                v = minus ? v - r : v + r;
            }
            return v;
        }

        private Vector3 Product()
        {
            var v = Unary();
            while (Peek() is '*' or '/')
            {
                bool divide = text[at++] == '/';
                var r = Unary();
                v = divide ? v / Safe(r) : v * r;
            }
            return v;
        }

        private Vector3 Unary()
        {
            if (Peek() == '-') { at++; return -Unary(); }
            if (Peek() == '+') { at++; return Unary(); }
            return Swizzle(Atom());
        }

        private Vector3 Atom()
        {
            if (Peek() == '(')
            {
                at++;
                var inner = Sum();
                if (Peek() == ')') at++;
                return inner;
            }
            if (char.IsAsciiDigit(Peek()) || Peek() == '.')
            {
                int start = at;
                while (at < text.Length && (char.IsAsciiLetterOrDigit(text[at]) || text[at] == '.')) at++;
                return new Vector3(float.TryParse(text[start..at].TrimEnd('f', 'F'), NumberStyles.Float, CultureInfo.InvariantCulture, out float n) ? n : Unknown);
            }
            int from = at;
            while (at < text.Length && (char.IsAsciiLetterOrDigit(text[at]) || text[at] == '_')) at++;
            var name = text[from..at];
            if (name.Length == 0) throw new FormatException(text);
            if (Peek() == '(') return Call(name, Arguments());
            return known.TryGetValue(name, out var v) ? v : new Vector3(Unknown);         // UV, Time, текстура — неизвестно
        }

        private List<Vector3> Arguments()
        {
            var list = new List<Vector3>();
            at++;
            while (Peek() != ')' && at < text.Length)
            {
                list.Add(Sum());
                if (Peek() == ',') at++;
            }
            at++;
            return list;
        }

        private static Vector3 Call(string name, List<Vector3> a) => name switch
        {
            "float3" or "half3" or "float4" or "half4" when a.Count >= 3 => new(a[0].X, a[1].X, a[2].X),
            "float3" or "half3" or "float4" or "half4" or "float" or "half" when a.Count >= 1 => a[0],
            "saturate" when a.Count == 1 => Vector3.Clamp(a[0], Vector3.Zero, Vector3.One),
            "lerp" when a.Count == 3 => a[0] + (a[1] - a[0]) * a[2],
            "max" when a.Count == 2 => Vector3.Max(a[0], a[1]),
            "min" when a.Count == 2 => Vector3.Min(a[0], a[1]),
            "abs" when a.Count == 1 => Vector3.Abs(a[0]),
            "pow" when a.Count == 2 => new(MathF.Pow(Math.Max(0, a[0].X), a[1].X), MathF.Pow(Math.Max(0, a[0].Y), a[1].Y), MathF.Pow(Math.Max(0, a[0].Z), a[1].Z)),
            _ => new Vector3(Unknown),                  // Noise, Fresnel, Sample и прочее — в среднем
        };

        /// <summary>.rgb/.xyz — как есть; .r/.x — одна составляющая; .Sample(…) у текстуры — в среднем.</summary>
        private Vector3 Swizzle(Vector3 v)
        {
            while (Peek() == '.')
            {
                at++;
                int from = at;
                while (at < text.Length && char.IsAsciiLetter(text[at])) at++;
                var part = text[from..at];
                if (Peek() == '(') { Arguments(); v = new Vector3(Unknown); continue; }
                v = part.Length == 1 ? new Vector3(part[0] switch { 'r' or 'x' => v.X, 'g' or 'y' => v.Y, _ => v.Z }) : v;
            }
            return v;
        }
    }
}
