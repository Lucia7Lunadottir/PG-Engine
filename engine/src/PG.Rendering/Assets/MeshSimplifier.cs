using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Stride.Graphics;

namespace PG.Rendering.Assets;

/// <summary>Упрощает модель для дальних расстояний (meshoptimizer).</summary>
public static unsafe partial class MeshSimplifier
{
    private const float WorthIt = .85f;         // уровень, который почти не проще прежнего, не нужен
    private const float FirstError = .01f;      // насколько можно исказить форму: доля размера модели

    [LibraryImport("pgmesh")]
    private static partial nuint meshopt_simplify(uint* result, uint* indices, nuint count, float* positions, nuint vertices, nuint stride,
                                                  nuint target, float error, uint options, float* resultError);

    /// <summary>Наборы треугольников от почти полного к самому простому. Самого полного среди них нет.</summary>
    public static List<int[]> Levels(VertexPositionNormalTexture[] vertices, int[] indices, int levels, float quality)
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
        return result;
    }
}
