using System.Numerics;

namespace PG.Core.Baking;

/// <summary>Прямой свет ламп в точке поверхности, с тенями по дереву треугольников. Общий для запекания и кластеров.</summary>
public static class LampShine
{
    private const float Infinity = 1e5f, Skin = 1e-3f;

    public static Vector3 Direct(RayTree tree, IReadOnlyList<BakeLamp> lamps, Vector3 at, Vector3 normal)
    {
        var sum = Vector3.Zero;
        // по номеру, а не foreach: foreach по IReadOnlyList создаёт объект-перечислитель на каждый вызов, а зовут нас
        // на каждую точку каждого кластера — 70–80 МБ мусора в секунду и рывки (её профайлер 14.12, «Кто сорит»)
        for (int i = 0; i < lamps.Count; i++)
        {
            var lamp = lamps[i];
            Vector3 way = -lamp.Way;
            float far = Infinity, power = 1;
            if (lamp.Range > 0)
            {
                way = lamp.Place - at;
                far = way.Length();
                if (far >= lamp.Range || far < 1e-4f) continue;
                way /= far;
                power = LightBaker.Fading(far, lamp.Range);
                if (lamp.CosOuter > -1)
                {
                    float edge = Math.Clamp((Vector3.Dot(-way, lamp.Way) - lamp.CosOuter) / Math.Max(1e-4f, lamp.CosInner - lamp.CosOuter), 0, 1);
                    power *= edge * edge;
                }
            }
            float facing = Vector3.Dot(way, normal);
            if (facing <= 0 || power <= 0 || tree.Blocked(at, way, far - Skin)) continue;
            sum += lamp.Color * (power * facing);
        }
        return sum;
    }
}
