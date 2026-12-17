using Stride.Rendering;
using System.Text.RegularExpressions;

namespace PG.Rendering.Assets;

/// <summary>
/// Свои уровни LOD внутри модели, как их понимает LOD Group в Unity: уровень k — все узлы, чьё имя оканчивается на _LODk
/// («Ветки_LOD1», «Billboard_LOD3»), плюс узлы без _LOD (ствол) — они на всех уровнях. Имена до _LOD могут быть любыми.
/// Её 10.12: «LOD я не могу настроить, ибо есть модели с их LOD». Её 17.12: «не могу использовать свои LOD, никак не настроить
/// Billboard» — тогда уровни группировались по имени без _LOD, и деталь с единственным уровнем («Billboard_LOD3»,
/// «AspenLeaves2.009_LOD0») рисовалась на всех уровнях: billboard стоял внутри настоящего дерева.
/// </summary>
public static partial class AuthoredLods
{
    /// <summary>Кусок модели: форма, материал, узел и номер куска в нём.</summary>
    public sealed record Piece(MeshShape Shape, SharpGLTF.Schema2.Material? Material, string Node, int Primitive);

    /// <summary>Деталь по уровням: Levels[k] — что рисовать на уровне k (null — на этом уровне детали нет).</summary>
    public sealed record Group(string Node, IReadOnlyList<Piece?> Levels)
    {
        /// <summary>Первый кусок, который есть: по нему материал и имя.</summary>
        public Piece First => Levels.First(l => l is not null)!;
    }

    [GeneratedRegex(@"^(.*?)[_ .]?LOD(\d+)$", RegexOptions.IgnoreCase)]
    private static partial Regex Suffix();

    /// <summary>Имя узла без _LODn и номер уровня; null — у узла нет уровня.</summary>
    public static (string Base, int Level)? Of(string node) =>
        Suffix().Match(node) is { Success: true } m ? (m.Groups[1].Value, int.Parse(m.Groups[2].Value)) : null;

    public static bool Has(IEnumerable<Piece> pieces) => pieces.Any(p => Of(p.Node) is not null);

    /// <summary>Сколько уровней: наибольший номер _LOD + 1.</summary>
    public static int Count(IEnumerable<Piece> pieces) => pieces.Select(p => Of(p.Node)?.Level ?? 0).DefaultIfEmpty(0).Max() + 1;

    /// <summary>
    /// Каждый кусок — своя деталь. На уровне k он есть, если отмечен в деталях строки k (parts[k], как Renderers у LOD Group);
    /// у строки ничего не отмечено — по имени: «…_LODk» — только на k, без _LOD — на всех уровнях.
    /// </summary>
    public static IEnumerable<Group> Groups(IReadOnlyList<Piece> pieces, string[][]? parts = null)
    {
        int count = Math.Max(Count(pieces), parts?.Length ?? 0);
        bool Here(Piece p, int k) => parts is not null && k < parts.Length && parts[k].Length > 0 ? parts[k].Contains(p.Node)
            : Of(p.Node) is { } own ? own.Level == k : true;
        return pieces.Select(p => new Group(Of(p.Node)?.Base ?? p.Node, [.. Enumerable.Range(0, count).Select(k => Here(p, k) ? p : null)]))
                     .Where(g => g.Levels.Any(l => l is not null));
    }

    /// <summary>
    /// Самый подробный уровень, деталь за деталью в том же порядке, что части модели; детали, которых на нём нет (billboard), —
    /// пустые: impostor и форма для физики — от настоящего дерева.
    /// </summary>
    public static List<MeshShape> Fullest(IReadOnlyList<Piece> pieces, LodScreens lod) =>
        Has(pieces) || lod.HasParts
            ? [.. Groups(pieces, lod.HasParts ? lod.Parts : null).Select(g => g.Levels[0]?.Shape ?? MeshShape.Of(g.First.Shape.Vertices, []))]
            : [.. pieces.Select(p => p.Shape)];

    /// <summary>Сетки детали по уровням: build(кусок, уровень); где куска нет — та же сетка без треугольников (не рисуется).</summary>
    public static Mesh[] Meshes(Group g, Func<Piece, int, Mesh> build)
    {
        var built = g.Levels.Select((l, k) => l is null ? null : build(l, k)).ToArray();
        var any = built.First(m => m is not null)!;
        return [.. built.Select(m => m ?? new Mesh(any) { Draw = new MeshDraw { PrimitiveType = any.Draw.PrimitiveType, VertexBuffers = any.Draw.VertexBuffers,
            IndexBuffer = any.Draw.IndexBuffer, StartLocation = 0, DrawCount = 0 } })];
    }
}
