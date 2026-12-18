using PG.Core;
using PG.Pages;
using PG.Rendering.Assets;
using Stride.Engine;
using Stride.Graphics;
using Vector2 = System.Numerics.Vector2;
using Vector3 = System.Numerics.Vector3;
using Vector4 = System.Numerics.Vector4;

namespace PG.Rendering.Views;

/// <summary>Отметка: у объекта связь Edge.</summary>
public sealed class EdgeMark : RibbonMark;

/// <summary>
/// Компонент Edge в сцене: лента от объекта From (или самого) к объекту To — кривая, прямая или ломаная, как у узлов
/// графа (форма — PG.Ui/EdgePath.cs, общая с холстом). Концы перечитываются каждый кадр: потащили карту — связь за ней.
/// Связь внутри Canvas здесь не рисуется: её рисует холст (PG.Ui/UiEdgeLines.cs).
/// </summary>
public sealed class EdgeView(GraphicsDevice device, Scene scene, AssetLibrary assets) : RibbonView(device, scene, assets)
{
    private const float PointsPerMeter = 100;
    private const float Layer = .01f;           // на сколько позади (или впереди) спрайтов

    private sealed class EdgeState
    {
        public readonly List<Vector2> Flat = [];
        public Vector3[] Points = new Vector3[32];
    }

    /// <summary>Объект сцены по id: даёт SceneView.</summary>
    public Func<string, Entity?> Find { get; set; } = _ => null;

    /// <summary>Записи сцены: связь внутри Canvas рисует холст.</summary>
    public SceneRecords? Records { get; set; }

    public override string Component => "Edge";

    protected override RibbonMark NewMark() => new EdgeMark();

    protected override RibbonLook Read(ComponentReader values)
    {
        float width = Math.Max(.5f, values.Float("Width", 4)) / PointsPerMeter;
        var color = new Vector4(values.Color("Color", new Vector3(.79f, .83f, .96f)), Math.Clamp(values.Float("Opacity", 1), 0, 1));
        return new RibbonLook(width, width, color, color, false, false, "");
    }

    protected override void Draw(RibbonMark mark, Entity entity, float delta)
    {
        var values = mark.Values;
        var from = values.Text("From", "") is { Length: > 0 } fromId ? Find(fromId) : entity;
        var to = Find(values.Text("To", ""));
        if (from is null || to is null || from == to || InCanvas(entity))
        {
            mark.Ribbon.Hide();
            return;
        }
        var start = Place(from);
        var end = Place(to);
        float width = mark.Ribbon.Look.StartWidth;
        var look = new EdgeLook(values.Text("Shape", "Curve"), values.Text("Side", "Horizontal") != "Vertical", values.Float("Bend", .5f),
            values.Float("Gap", 0) / PointsPerMeter, values.Bool("Arrow", false), width);
        var state = mark.State as EdgeState ?? (EdgeState)(mark.State = new EdgeState());
        EdgePath.Points(new Vector2(start.X, start.Y), new Vector2(end.X, end.Y), look, state.Flat);
        if (look.Arrow && EdgePath.Head(state.Flat, width) is { } head)
        {
            state.Flat.Add(head.Left);              // крылья стрелки — той же лентой: к крылу и обратно к острию
            state.Flat.Add(head.Tip);
            state.Flat.Add(head.Right);
        }
        if (state.Flat.Count < 2)
        {
            mark.Ribbon.Hide();
            return;
        }
        float depth = values.Bool("Behind", true) ? Math.Min(start.Z, end.Z) - Layer : Math.Max(start.Z, end.Z) + Layer;
        if (state.Points.Length < state.Flat.Count) state.Points = new Vector3[state.Flat.Count * 2];
        for (int i = 0; i < state.Flat.Count; i++) state.Points[i] = new Vector3(state.Flat[i], depth);
        int count = state.Flat.Count;
        mark.Ribbon.Draw(state.Points.AsSpan(0, count), i => (float)i / (count - 1), Eye);
    }

    private bool InCanvas(Entity entity) => Records?.All.TryGetValue(entity.Name, out var record) == true && record.Components.ContainsKey("RectTransform");

    private static Vector3 Place(Entity entity)
    {
        entity.Transform.UpdateWorldMatrix();
        var place = entity.Transform.WorldMatrix.TranslationVector;
        return new Vector3(place.X, place.Y, place.Z);
    }
}
