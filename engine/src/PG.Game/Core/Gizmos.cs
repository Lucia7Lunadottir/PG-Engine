using System.Numerics;

namespace PG;

/// <summary>
/// Подсказки для себя прямо в мире, как Gizmos в Unity: линии, лучи, каркасные шары и коробки.
/// Вызывай в <c>Update</c> каждый кадр, пока подсказка нужна. Видны в «Сцене» и в окне игры (кнопка гизмо в его углу).
/// В собранной игре не рисуются. <c>Gizmos.color = Color.yellow; Gizmos.DrawWireSphere(transform.Position, Radius);</c>
/// </summary>
public static class Gizmos
{
    private const int CircleSteps = 32;

    /// <summary>Цвет следующих вызовов. Свой у каждого потока: системы идут параллельно и не мешают друг другу.</summary>
    [ThreadStatic] private static Color? chosen;

    public static Color color
    {
        get => chosen ?? Color.white;
        set => chosen = value;
    }

    /// <summary>Видны сквозь стены. Обычно прячутся за предметами, как всё в мире. Свой у каждого потока.</summary>
    [ThreadStatic] public static bool onTop;

    public static void DrawLine(Vector3 from, Vector3 to) => DebugDraw.Add(from, to, color, 0, onTop);

    public static void DrawRay(Vector3 from, Vector3 direction) => DrawLine(from, from + direction);

    /// <summary>Шар тремя кругами.</summary>
    public static void DrawWireSphere(Vector3 center, float radius)
    {
        Circle(center, Vector3.UnitX * radius, Vector3.UnitZ * radius);
        Circle(center, Vector3.UnitX * radius, Vector3.UnitY * radius);
        Circle(center, Vector3.UnitZ * radius, Vector3.UnitY * radius);
    }

    /// <summary>Коробка рёбрами: size — полный размер, как у BoxCollider.</summary>
    public static void DrawWireCube(Vector3 center, Vector3 size)
    {
        var half = size / 2;
        for (int corner = 0; corner < 8; corner++)
            for (int bit = 1; bit < 8; bit <<= 1)
                if ((corner & bit) == 0) DrawLine(Corner(center, half, corner), Corner(center, half, corner | bit));
    }

    /// <summary>Круг на земле вокруг точки: радиус обзора, зона.</summary>
    public static void DrawWireDisc(Vector3 center, float radius) => Circle(center, Vector3.UnitX * radius, Vector3.UnitZ * radius);

    private static Vector3 Corner(Vector3 center, Vector3 half, int corner)
    {
        float x = (corner & 1) * 2 - 1;
        float y = (corner >> 1 & 1) * 2 - 1;
        float z = (corner >> 2 & 1) * 2 - 1;
        return center + half * new Vector3(x, y, z);
    }

    private static void Circle(Vector3 center, Vector3 across, Vector3 along)
    {
        var previous = center + across;
        for (int step = 1; step <= CircleSteps; step++)
        {
            float angle = MathF.Tau * step / CircleSteps;
            var next = center + across * MathF.Cos(angle) + along * MathF.Sin(angle);
            DrawLine(previous, next);
            previous = next;
        }
    }
}
