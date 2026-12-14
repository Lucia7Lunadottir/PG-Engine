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

    /// <summary>В редакторе: эффект без Play On Awake сейчас играет, потому что выделен.</summary>
    [DataMemberIgnore] internal bool Previewed;
    [DataMemberIgnore] internal bool Shown;
}

/// <summary>Компонент VisualEffect.</summary>
public sealed class VfxView(GraphicsDevice device, Scene scene, AssetLibrary assets, Primitives primitives, TerrainView lands) : IComponentView
{
    private readonly List<VfxMark> live = [];

    public string Component => "VisualEffect";

    /// <summary>Игра идёт, а не режим редактирования.</summary>
    public bool InGame { get; set; }

    /// <summary>Режим редактирования: выделен ли объект (или его родитель). Эффект без Play On Awake играет в «Сцене», только пока выделен.</summary>
    public Func<Entity, bool> Chosen { get; set; } = static _ => false;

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
                if (!mark.Awake) mark.Effect.Stop();        // не велено начинать самому: ни в игре, ни в «Сцене» редактора
                mark.Previewed = false;
            }
            if (shown && !InGame && !mark.Awake && Chosen(entity) != mark.Previewed)
            {
                mark.Previewed = !mark.Previewed;
                if (mark.Previewed) mark.Effect.Play();
                else mark.Effect.Stop();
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
