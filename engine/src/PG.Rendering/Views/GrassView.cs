using PG.Core;
using Stride.Core;
using Stride.Engine;
using Stride.Graphics;

namespace PG.Rendering.Views;

/// <summary>Отметка на объекте: здесь растёт трава.</summary>
public sealed class GrassMark : EntityComponent
{
    /// <summary>Пустой конструктор требует Stride.</summary>
    public GrassMark() { }

    internal GrassMark(GrassField field) => Field = field;

    [DataMemberIgnore] internal GrassField Field { get; } = null!;
}

/// <summary>Компонент Grass: трава на земле этого же объекта.</summary>
public sealed class GrassView(GraphicsDevice device, Scene scene, TerrainView terrains) : IComponentView
{
    private readonly List<GrassMark> live = [];

    public string Component => "Grass";

    public void Show(Entity entity, ComponentReader c)
    {
        if (Quality.Now.Grass <= 0) return;
        var mark = new GrassMark(new GrassField(device, scene, GrassLook.Read(c)));
        entity.Add(mark);
        live.Add(mark);
    }

    /// <summary>Перед кадром.</summary>
    public void Update()
    {
        for (int i = live.Count - 1; i >= 0; i--)
        {
            if (live[i].Entity is not { } entity)
            {
                live[i].Field.Dispose();
                live.RemoveAt(i);
                continue;
            }
            live[i].Field.Place(entity.Scene is null ? null : terrains.GridOf(entity), entity.Transform.WorldMatrix.TranslationVector);
        }
    }
}
