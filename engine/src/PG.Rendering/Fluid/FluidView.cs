using PG.Core;
using PG.Rendering.Views;
using Stride.Core;
using Stride.Core.Mathematics;
using Stride.Engine;
using Stride.Graphics;

namespace PG.Rendering.Fluid;

/// <summary>Отметка на объекте: здесь коробка с водой (её FluidSim).</summary>
public sealed class FluidMark : ActivableEntityComponent
{
    /// <summary>Пустой конструктор требует Stride.</summary>
    public FluidMark() { }

    internal FluidMark(FluidSim sim) => Sim = sim;

    [DataMemberIgnore] internal FluidSim Sim { get; } = null!;
}

/// <summary>
/// Компонент Fluid — настоящая вода в коробке (FluidSim). Поправили поле — вода наливается заново. Убрали компонент или
/// объект — симуляция освобождается в ближайшем Update.
/// </summary>
public sealed class FluidView(GraphicsDevice device, Scene scene) : IComponentView
{
    private readonly List<FluidMark> live = [];

    public string Component => "Fluid";

    public void Show(Entity entity, ComponentReader c)
    {
        var size = c.Vector("Size", new System.Numerics.Vector3(4, 2, 4));
        var setup = new FluidSetup(new Vector3(Math.Max(.2f, size.X), Math.Max(.2f, size.Y), Math.Max(.2f, size.Z)),
            Math.Clamp(c.Float("Spacing", .08f), .03f, .5f), Math.Clamp(c.Float("Fill", .3f), 0, 1), c.Bool("Source", false),
            Math.Clamp(c.Float("SourceWidth", .6f), .05f, 5), c.Bool("Outlet", false),
            Linear(c.Color("Color", new System.Numerics.Vector3(.18f, .56f, .79f))), Linear(c.Color("Foam", new System.Numerics.Vector3(.96f, .98f, 1))),
            (int)Math.Clamp(c.Float("MaxParticles", 60000), 1000, 400000));
        var mark = new FluidMark(new FluidSim(device, scene, setup, ParticlePart.Paint(device, false, null, ParticleStyle.Billboard)));
        entity.Add(mark);
        live.Add(mark);
    }

    /// <summary>Перед кадром: каждая вода шагает; убранная — освобождается.</summary>
    public void Update(SceneView view, float delta)
    {
        var movers = live.Count > 0 ? WaterView.Movers(view).ToList() : [];
        for (int i = live.Count - 1; i >= 0; i--)
        {
            var mark = live[i];
            if (mark.Entity is not { } entity)
            {
                mark.Sim.Dispose();
                live.RemoveAt(i);
                continue;
            }
            entity.Transform.UpdateWorldMatrix();
            mark.Sim.Step(entity.Transform.WorldMatrix, delta, movers);
            if (!entity.InScene()) mark.Sim.Shown = false;          // объект выключен — воды не видно
        }
    }

    /// <summary>Для проверок: все водные коробки.</summary>
    public IEnumerable<FluidSim> All => live.Select(m => m.Sim);

    private static Color3 Linear(System.Numerics.Vector3 srgb) => new Color3(srgb.X, srgb.Y, srgb.Z).ToLinear();
}
