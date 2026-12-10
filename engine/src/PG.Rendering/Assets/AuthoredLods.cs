using System.Text.RegularExpressions;

namespace PG.Rendering.Assets;

/// <summary>
/// Свои уровни LOD внутри модели, как их делают для Unity: узлы «Ветки_LOD0», «Ветки_LOD1»… — одна часть, разные уровни;
/// узел без _LOD (ствол) — на всех уровнях. Её 10.12: «LOD я не могу настроить, ибо есть модели с их LOD» — у деревьев WWT
/// движок рисовал все уровни разом, друг поверх друга, и ещё упрощал каждый.
/// </summary>
public static partial class AuthoredLods
{
    /// <summary>Кусок модели: форма, материал, узел и номер куска в нём.</summary>
    public sealed record Piece(MeshShape Shape, SharpGLTF.Schema2.Material? Material, string Node, int Primitive);

    /// <summary>Часть: имя узла без _LOD и её уровни по порядку (у общей части — один).</summary>
    public sealed record Group(string Node, IReadOnlyList<Piece> Levels);

    [GeneratedRegex(@"^(.*?)[_ ]?LOD(\d+)$", RegexOptions.IgnoreCase)]
    private static partial Regex Suffix();

    /// <summary>Имя узла без _LODn и номер уровня; null — у узла нет уровня.</summary>
    public static (string Base, int Level)? Of(string node) =>
        Suffix().Match(node) is { Success: true } m ? (m.Groups[1].Value, int.Parse(m.Groups[2].Value)) : null;

    public static bool Has(IEnumerable<Piece> pieces) => pieces.Any(p => Of(p.Node) is not null);

    public static IEnumerable<Group> Groups(IEnumerable<Piece> pieces) =>
        pieces.GroupBy(p => (Of(p.Node)?.Base ?? p.Node, p.Primitive))
              .Select(g => new Group(g.Key.Item1, [.. g.OrderBy(p => Of(p.Node)?.Level ?? 0)]));
}
