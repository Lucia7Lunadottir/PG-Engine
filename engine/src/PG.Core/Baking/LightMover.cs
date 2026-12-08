using System.Numerics;

namespace PG.Core.Baking;

/// <summary>
/// Движущийся предмет для Plasma: коробка, которая загораживает и отражает свет. Place ставит куб от −1 до 1 туда, где предмет сейчас.
/// В кубики сцены такие не идут: их пришлось бы перекладывать каждый кадр.
/// </summary>
public readonly record struct LightMover(Matrix4x4 Place, Vector3 Color, Vector3 Glow)
{
    public const int Rows = 5;

    /// <summary>Строки для видеокарты: как перевести точку мира в этот куб, цвет, свечение. false — предмет расплющен.</summary>
    public bool Write(Span<Vector4> to)
    {
        if (!Matrix4x4.Invert(Place, out var m)) return false;
        to[0] = new(m.M11, m.M21, m.M31, m.M41);
        to[1] = new(m.M12, m.M22, m.M32, m.M42);
        to[2] = new(m.M13, m.M23, m.M33, m.M43);
        to[3] = new(Color, 0);
        to[4] = new(Glow, 0);
        return true;
    }
}
