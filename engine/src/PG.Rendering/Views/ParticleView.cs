using PG.Core;
using Stride.Core;
using Stride.Engine;
using Stride.Graphics;

namespace PG.Rendering.Views;

/// <summary>Отметка на объекте: отсюда летят частицы.</summary>
public sealed class ParticleMark : ActivableEntityComponent
{
    /// <summary>Пустой конструктор требует Stride.</summary>
    public ParticleMark() { }

    internal ParticleMark(ParticleField field) => Field = field;

    [DataMemberIgnore] internal ParticleField Field { get; } = null!;
    [DataMemberIgnore] internal bool Shown;
}

/// <summary>Компонент ParticleSystem.</summary>
public sealed class ParticleView(GraphicsDevice device, Scene scene, Func<string, Texture?> picture) : IComponentView
{
    private readonly List<ParticleMark> live = [];

    public string Component => "ParticleSystem";

    public void Show(Entity entity, ComponentReader c)
    {
        if (Quality.Now.Particles <= 0) return;
        var look = ParticleLook.Read(c);
        var mark = new ParticleMark(new ParticleField(device, scene, look, picture(look.Texture)));
        entity.Add(mark);
        live.Add(mark);
    }

    /// <summary>Перед кадром. delta — сколько прошло в игре: на паузе ноль.</summary>
    public void Update(float delta)
    {
        for (int i = live.Count - 1; i >= 0; i--)
        {
            var mark = live[i];
            if (mark.Entity is not { } entity)
            {
                mark.Field.Dispose();
                live.RemoveAt(i);
                continue;
            }
            bool shown = mark.Enabled && InScene(entity);
            if (!shown) mark.Field.Hide();
            else
            {
                if (!mark.Shown) mark.Field.Restart();      // копия префаба появилась снова
                entity.Transform.UpdateWorldMatrix();
                mark.Field.Step(entity.Transform.WorldMatrix, delta);
            }
            mark.Shown = shown;
        }
    }

    private static bool InScene(Entity entity)
    {
        for (var e = entity; e is not null; e = e.Transform.Parent?.Entity)
            if (e.Scene is not null) return true;
        return false;
    }
}
