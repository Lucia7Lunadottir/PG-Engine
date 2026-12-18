using PG.Core;
using PG.Rendering.Assets;
using Stride.Core;
using Stride.Engine;
using Stride.Graphics;
using Vector3 = System.Numerics.Vector3;

namespace PG.Rendering.Views;

/// <summary>Отметка на объекте: у него лента. У линии и следа свои отметки: Stride не вешает на объект две одинаковые.</summary>
public abstract class RibbonMark : ActivableEntityComponent
{
    [DataMemberIgnore] internal Ribbon Ribbon { get; set; } = null!;
    [DataMemberIgnore] internal ComponentReader Values { get; set; }

    /// <summary>Свои данные вида: точки следа.</summary>
    [DataMemberIgnore] internal object? State;
}

/// <summary>
/// Общее у LineRenderer и TrailRenderer: завести ленту объекту, каждый кадр дать подклассу её нарисовать, убрать за ушедшими.
/// Подкласс решает только, через какие точки идёт лента.
/// </summary>
public abstract class RibbonView(GraphicsDevice device, Scene scene, AssetLibrary assets) : IComponentView
{
    private readonly List<RibbonMark> live = [];

    public abstract string Component { get; }

    /// <summary>Где камера: полупрозрачные отрезки рисуются от дальних к ближним.</summary>
    public Vector3 Eye { get; set; }

    /// <summary>Пустая отметка своего вида.</summary>
    protected abstract RibbonMark NewMark();

    /// <summary>Как выглядит лента по полям компонента.</summary>
    protected abstract RibbonLook Read(ComponentReader values);

    /// <summary>Нарисовать ленту объекта; delta — сколько прошло секунд.</summary>
    protected abstract void Draw(RibbonMark mark, Entity entity, float delta);

    public void Show(Entity entity, ComponentReader values)
    {
        var look = Read(values);
        var ribbon = new Ribbon(device, scene, look, assets.Picture(look.Texture));
        var mark = NewMark();
        mark.Ribbon = ribbon;
        mark.Values = values;
        entity.Add(mark);
        live.Add(mark);
    }

    /// <summary>Перед кадром.</summary>
    public void Update(float delta)
    {
        for (int i = live.Count - 1; i >= 0; i--)
        {
            var mark = live[i];
            if (mark.Entity is not { } entity)
            {
                mark.Ribbon.Dispose();
                live.RemoveAt(i);
                continue;
            }
            if (!mark.Enabled || !entity.InScene())
            {
                mark.Ribbon.Hide();
                continue;
            }
            entity.Transform.UpdateWorldMatrix();
            Draw(mark, entity, delta);
        }
    }
}
