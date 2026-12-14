using PG.Core;
using PG.Rendering.Assets;
using Stride.Core;
using Stride.Engine;
using Stride.Graphics;
using Stride.Rendering;

namespace PG.Rendering.Views;

/// <summary>Отметка на объекте: здесь играет VFX Graph.</summary>
public sealed class VfxMark : ActivableEntityComponent
{
    /// <summary>Пустой конструктор требует Stride.</summary>
    public VfxMark() { }

    internal VfxMark(VfxEffect effect, bool awake) => (Effect, Awake) = (effect, awake);

    [DataMemberIgnore] public VfxEffect Effect { get; } = null!;
    [DataMemberIgnore] internal bool Awake;
    [DataMemberIgnore] internal bool Shown;
}

/// <summary>Компонент VisualEffect.</summary>
public sealed class VfxView(GraphicsDevice device, Scene scene, AssetLibrary assets, Primitives primitives, TerrainView lands) : IComponentView
{
    private readonly List<VfxMark> live = [];

    public string Component => "VisualEffect";

    /// <summary>Игра идёт: кому не велено, тот сам не начинает.</summary>
    public bool InGame { get; set; }

    public void Show(Entity entity, ComponentReader c)
    {
        if (Quality.Now.Particles <= 0 || assets.Vfx.Find(c.Text("Graph", "")) is not { Systems.Count: > 0 } graph)
            return;
        var mark = new VfxMark(new VfxEffect(device, scene, graph, new ComponentReader(c.Json("Values")), new LandHeights(device, lands), Make), c.Bool("PlayOnAwake", true));
        entity.Add(mark);
        live.Add(mark);
    }

    private (ParticleStyle, Mesh, Material) Make(VfxOutput output)
    {
        var style = output.IsMesh ? ParticleStyle.Mesh : output.Horizontal ? ParticleStyle.Horizontal : ParticleStyle.Billboard;
        var mesh = output.IsMesh ? ParticlePart.Copy(device, assets.Model(output.Model)?.Parts.FirstOrDefault()?.Levels[^1] ?? primitives.Get("Cube")) : ParticlePart.Square(device);
        return (style, mesh, ParticlePart.Paint(device, output.Additive, assets.Picture(output.Texture), style));
    }

    public static VfxEffect? EffectOf(Entity? entity) => entity?.Get<VfxMark>()?.Effect;

    /// <summary>Все VFX сцены — сначала: кнопка «Заново» над «Сценой».</summary>
    public void RestartAll() => live.ForEach(mark => mark.Effect.Restart());

    /// <summary>Перед кадром. delta — сколько прошло в игре: на паузе ноль.</summary>
    public void Update(float delta)
    {
        for (int i = live.Count - 1; i >= 0; i--)
        {
            var mark = live[i];
            if (mark.Entity is not { } entity)
            {
                mark.Effect.Dispose();
                live.RemoveAt(i);
                continue;
            }
            bool shown = mark.Enabled && entity.InScene();
            if (shown && !mark.Shown)
            {
                mark.Effect.Restart();
                if (InGame && !mark.Awake) mark.Effect.Stop();
            }
            if (shown)
            {
                entity.Transform.UpdateWorldMatrix();
                mark.Effect.Step(entity.Transform.WorldMatrix, delta);
            }
            else mark.Effect.Hide();
            mark.Shown = shown;
        }
    }
}
