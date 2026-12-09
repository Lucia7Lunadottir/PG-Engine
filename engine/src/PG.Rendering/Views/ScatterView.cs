using PG.Core;
using PG.Core.Terrains;
using Stride.Engine;

namespace PG.Rendering.Views;

/// <summary>Компонент Scatter: рассыпка модели по правилам земли. Рисует так же, как лес (видеокарта, тысячи копий).</summary>
public sealed class ScatterView(TreesView trees, TerrainView lands) : IComponentView
{
    public string Component => "Scatter";

    public void Show(Entity entity, ComponentReader c)
    {
        var rule = ScatterRule.Read(c);
        var set = trees.SetFor(c.Text("Model", ""), c.Text("Material", ""), c.Bool("Shadows", true));
        var mark = new TreeMark(set, [], c.Float("Sink", 0))
        {
            Grow = () =>
            {
                var at = entity.Transform.WorldMatrix.TranslationVector;
                return rule.Generate(new(at.X, at.Z), lands.SampleAt);
            },
        };
        entity.Add(mark);
        trees.Adopt(mark);
    }
}
