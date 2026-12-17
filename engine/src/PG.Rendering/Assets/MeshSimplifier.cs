using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Stride.Graphics;

namespace PG.Rendering.Assets;

/// <summary>Упрощает модель для дальних расстояний (meshoptimizer).</summary>
public static unsafe partial class MeshSimplifier
{
    private const float WorthIt = .85f;         // уровень, который почти не проще прежнего, не нужен
    private static readonly float[] CrowdParts = [.06f, .02f, .006f];    // доли от полной модели
    private const float FirstError = .01f;      // насколько можно исказить форму: доля размера модели

    /// <summary>
    /// Грубым уровням для толпы — тоже предел искажения, доля размера модели. Без него (было float.MaxValue) сосна её проекта
    /// сжималась до 16 треугольников — косые плоскости на палке (её 17.12: «LOD у деревьев кривые»). Не выходит в пределе —
    /// уровня не будет, дальше дерево сменит импостор.
    /// </summary>
    private const float RoughError = .03f;

    [LibraryImport("pgmesh")]
    private static partial nuint meshopt_simplify(uint* result, uint* indices, nuint count, float* positions, nuint vertices, nuint stride,
                                                  nuint target, float error, uint options, float* resultError);

    [LibraryImport("pgmesh")]
    private static partial nuint meshopt_simplifySloppy(uint* result, uint* indices, nuint count, float* positions, nuint vertices, nuint stride,
                                                        byte* locked, nuint target, float error, float* resultError);

    /// <summary>
    /// Уровни по списку из настроек модели: каждый — своя доля треугольников от полной модели (0,5 — половина). Ровно столько
    /// уровней, сколько долей: пороги экрана строк ложатся на них один к одному. Упрощение сохраняет края сетки; не выходит
    /// до нужной доли — сколько вышло (это видно в полосе уровней «Свойств»).
    /// </summary>
    public static List<int[]> Shares(VertexPositionNormalTexture[] vertices, int[] indices, IReadOnlyList<float> shares)
    {
        var result = new List<int[]>();
        foreach (float share in shares)
        {
            var buffer = new int[indices.Length];
            nuint count;
            fixed (VertexPositionNormalTexture* v = vertices)
            fixed (int* from = indices, to = buffer)
                count = meshopt_simplify((uint*)to, (uint*)from, (nuint)indices.Length, (float*)v, (nuint)vertices.Length,
                    (nuint)Unsafe.SizeOf<VertexPositionNormalTexture>(), (nuint)(indices.Length * share / 3) * 3, 1f, 0, null);
            int target = (int)(indices.Length * share / 3) * 3;
            var made = count == 0 ? (result.Count > 0 ? result[^1] : indices) : buffer[..(int)count];
            // вершины разрезаны по швам — обычное упрощение их не стянет: грубое, но в пределе формы (RoughError)
            if (made.Length > target * 3 / 2 && Rough(vertices, indices, target) is { } rough && rough.Length < made.Length) made = rough;
            result.Add(made);
        }
        return result;
    }

    /// <summary>Наборы треугольников от почти полного к самому простому. Самого полного среди них нет.</summary>
    public static List<int[]> Levels(VertexPositionNormalTexture[] vertices, int[] indices, int levels, float quality, bool crowd = false)
    {
        var result = new List<int[]>();
        var current = indices;
        float error = FirstError;
        for (int i = 0; i < levels; i++, error *= 2)
        {
            var buffer = new int[current.Length];
            nuint count;
            fixed (VertexPositionNormalTexture* v = vertices)
            fixed (int* from = current, to = buffer)
                count = meshopt_simplify((uint*)to, (uint*)from, (nuint)current.Length, (float*)v, (nuint)vertices.Length,
                    (nuint)Unsafe.SizeOf<VertexPositionNormalTexture>(), (nuint)(current.Length * quality / 3) * 3, error, 0, null);
            if (count == 0 || (int)count > current.Length * WorthIt) break;
            current = buffer[..(int)count];
            result.Add(current);
        }
        if (crowd && levels > 0)
            foreach (float part in CrowdParts)
                if (Rough(vertices, indices, (int)(indices.Length * part / 3) * 3) is { } rough && rough.Length < (result.Count == 0 ? indices : result[^1]).Length * WorthIt)
                    result.Add(rough);
        return result;
    }

    /// <summary>Для толпы вдали: важен только силуэт.</summary>
    private static int[]? Rough(VertexPositionNormalTexture[] vertices, int[] indices, int target)
    {
        var buffer = new int[indices.Length];
        nuint count;
        fixed (VertexPositionNormalTexture* v = vertices)
        fixed (int* from = indices, to = buffer)
            count = meshopt_simplifySloppy((uint*)to, (uint*)from, (nuint)indices.Length, (float*)v, (nuint)vertices.Length,
                (nuint)Unsafe.SizeOf<VertexPositionNormalTexture>(), null, (nuint)Math.Max(target, 12), RoughError, null);
        return count == 0 ? null : buffer[..(int)count];
    }
}
