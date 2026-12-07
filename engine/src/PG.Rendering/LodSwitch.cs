using Stride.Core.Mathematics;
using Stride.Engine;
using Stride.Rendering;

namespace PG.Rendering;

/// <summary>Чем меньше объект на экране, тем проще его модель.</summary>
public sealed class LodSwitch
{
    private const float FirstSwitch = .35f;     // доля высоты экрана, ниже которой пора упрощать
    private const float NextSwitch = .45f;      // каждый следующий уровень — во столько раз мельче
    private const float Calm = 1.15f;           // обратно — чуть позже: на границе модель не мигает

    private sealed record Entry(ModelComponent Component, Model[] Levels, float Radius) { public int Level; }

    private readonly List<Entry> entries = [];

    public void Add(ModelComponent component, Model[] levels, float radius) => entries.Add(new Entry(component, levels, radius));

    public void Update(Vector3 eye, float fieldOfView)
    {
        float lens = MathF.Tan(MathUtil.DegreesToRadians(fieldOfView) / 2);
        for (int i = entries.Count - 1; i >= 0; i--)
        {
            var entry = entries[i];
            if (entry.Component.Entity is not { } entity)
            {
                entries.RemoveAt(i);            // объект убрали
                continue;
            }
            var world = entity.Transform.WorldMatrix;
            float size = entry.Radius * world.ScaleVector.Length() / MathF.Sqrt(3);
            float part = size / Math.Max(.01f, (world.TranslationVector - eye).Length() * lens);
            int level = Wanted(part, entry);
            if (level == entry.Level) continue;
            entry.Level = level;
            entry.Component.Model = entry.Levels[level];
        }
    }

    private static int Wanted(float part, Entry entry)
    {
        float edge = FirstSwitch;
        for (int level = 0; level < entry.Levels.Length - 1; level++, edge *= NextSwitch)
            if (part > edge * (level < entry.Level ? Calm : 1f)) return level;
        return entry.Levels.Length - 1;
    }
}
