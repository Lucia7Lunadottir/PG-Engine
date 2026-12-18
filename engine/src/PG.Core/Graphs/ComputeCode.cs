using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace PG.Core;

/// <summary>Число или вектор вычисления: имя и значение по умолчанию.</summary>
public sealed record ComputeValue(string Name, bool IsVector, Vector4 Usual);

/// <summary>Переведённое вычисление: имя шейдера для движка, его код, числа, буферы, размер группы.</summary>
public sealed record ComputeProgram(string Id, string Source, IReadOnlyList<ComputeValue> Values, IReadOnlyList<string> Buffers, int Group);

/// <summary>
/// Вычисление на видеокарте: файл .pgcompute, как ComputeShader в Unity. Блоки:
/// <code>
/// Properties { Buffer Points; Float Speed = 1; Vector Wind = 1, 0, 0; }
/// Options    { Group = 64; }
/// Kernel     { float4 p = Points[Id.x]; p.y += Speed * DeltaTime; Points[Id.x] = p; }
/// </code>
/// Внутри Kernel — обычный HLSL. Id — номер потока (uint3), Count — сколько потоков просили, Time и DeltaTime.
/// Buffer — массив float4, его можно и читать, и писать. Float — число, Vector — float3.
/// Потоков больше, чем просили (группами по Group): лишние сами выходят, если Id.x ≥ Count.
/// </summary>
public static partial class ComputeCode
{
    public const string Suffix = ".pgcompute";

    /// <summary>Сколько потоков в группе, если не сказано.</summary>
    public const int UsualGroup = 64;

    /// <summary>Перевести; problems — что не понято, со строкой файла. null — нет блока Kernel.</summary>
    public static ComputeProgram? Read(string text, List<string> problems)
    {
        var blocks = ShaderCode.Blocks(text, problems);
        var values = new List<ComputeValue>();
        var buffers = new List<string>();
        if (blocks.TryGetValue("Properties", out var list)) ReadProperties(list, values, buffers, problems);
        int group = UsualGroup;
        if (blocks.TryGetValue("Options", out var options))
        {
            var m = GroupLine().Match(ShaderCode.Uncomment(options.Body));
            if (m.Success) group = Math.Clamp((int)ShaderCode.Number(m.Groups[1].Value, UsualGroup), 1, 1024);
        }
        foreach (var unknown in blocks.Keys.Except(["Properties", "Options", "Kernel"]))
            problems.Add($"{blocks[unknown].Line}: {unknown}?");
        if (!blocks.TryGetValue("Kernel", out var kernel)) return null;
        var id = "PgCompute" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)))[..12];
        return new ComputeProgram(id, Source(id, kernel.Body, values, buffers), values, buffers, group);
    }

    /// <summary>Поле числа в шейдере: своё имя, чтобы в Kernel имя свойства было обычной переменной.</summary>
    public static string ValueField(string name) => "PgValue_" + name;

    private static string Source(string id, string kernel, List<ComputeValue> values, List<string> buffers)
    {
        var text = new StringBuilder();
        text.Append($"shader {id} : ComputeShaderBase\n{{\n");
        text.Append("    stage float4 PgClock;      // время, шаг кадра, сколько потоков просили\n");
        foreach (var value in values) text.Append($"    stage float4 {ValueField(value.Name)};\n");
        foreach (var buffer in buffers) text.Append($"    stage RWStructuredBuffer<float4> {buffer};\n");
        text.Append("    override void Compute()\n    {\n");
        text.Append("        uint3 Id = streams.DispatchThreadId;\n");
        text.Append("        uint Count = (uint)(PgClock.z + 0.5f);\n");
        text.Append("        if (Id.x >= Count) return;\n");
        text.Append("        float Time = PgClock.x;\n        float DeltaTime = PgClock.y;\n");
        foreach (var value in values)
            text.Append(value.IsVector ? $"        float3 {value.Name} = {ValueField(value.Name)}.xyz;\n" : $"        float {value.Name} = {ValueField(value.Name)}.x;\n");
        text.Append("        {\n").Append(kernel).Append("\n        }\n    }\n};\n");
        return text.ToString();
    }

    private static void ReadProperties(ShaderCode.Block block, List<ComputeValue> values, List<string> buffers, List<string> problems)
    {
        var lines = ShaderCode.Uncomment(block.Body).Split('\n');
        for (int i = 0; i < lines.Length; i++)
            foreach (var one in lines[i].Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                var m = PropertyLine().Match(one);
                if (!m.Success)
                {
                    problems.Add($"{block.Line + i}: {one}");
                    continue;
                }
                var kind = m.Groups[1].Value;
                var name = m.Groups[2].Value;
                var usual = m.Groups[3].Value.Trim();
                if (kind == "Buffer") buffers.Add(name);
                else values.Add(new ComputeValue(name, kind == "Vector", kind == "Vector" ? Vector(usual) : new Vector4(ShaderCode.Number(usual, 0), 0, 0, 0)));
            }
    }

    /// <summary>«1, 0, 0» → вектор; чего нет — ноль.</summary>
    private static Vector4 Vector(string text)
    {
        var parts = text.Trim('(', ')').Split(',', StringSplitOptions.TrimEntries);
        float At(int i) => i < parts.Length ? ShaderCode.Number(parts[i], 0) : 0;
        return new Vector4(At(0), At(1), At(2), 0);
    }

    [GeneratedRegex(@"^(Buffer|Float|Vector)\s+([A-Za-z_]\w*)\s*(?:=\s*(.+))?$")]
    private static partial Regex PropertyLine();

    [GeneratedRegex(@"Group\s*=\s*([0-9]+)")]
    private static partial Regex GroupLine();
}
