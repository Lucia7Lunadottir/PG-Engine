using System.Numerics;
using PG.Core;
using PG.Core.Animation;
using PG.Rendering;
using PG.Rendering.Animation;
using PG.Simulation;
using Stride.Engine;
using Stride.Graphics;
using Color4 = Stride.Core.Mathematics.Color4;

namespace PG.EditorHost;

/// <summary>Что настраивают у костей выделенного персонажа: голубые цепочки SpringBone и оранжевые шары SpringCollider. Модель стоит в исходной позе.</summary>
public sealed class RigPreview(GraphicsDevice device, Scene scene, SceneView view)
{
    private static readonly string[] Parts = ["SpringBone", "SpringCollider"];

    private readonly Stride.Rendering.Material blue = GizmoLines.Paint(device, new Color4(.3f, .8f, 1, 1)), orange = GizmoLines.Paint(device, new Color4(1, .5f, .1f, 1));
    private readonly List<(string Component, List<Vector3> Points, GizmoLines Lines)> shown = [];

    /// <summary>Перед кадром.</summary>
    public void Update(IEnumerable<string> selected, bool visible)
    {
        var wanted = visible ? Collect(selected) : [];
        if (wanted.Count == shown.Count && wanted.Zip(shown).All(p => p.First.Component == p.Second.Component && p.First.Points.SequenceEqual(p.Second.Points)))
            return;
        foreach (var old in shown) old.Lines.Dispose();
        shown.Clear();
        foreach (var (component, points) in wanted)
            shown.Add((component, points, new GizmoLines(device, scene, component == "SpringBone" ? blue : orange, points)));
    }

    private List<(string Component, List<Vector3> Points)> Collect(IEnumerable<string> selected)
    {
        var result = new List<(string, List<Vector3>)>();
        foreach (var id in selected.SelectMany(id => view.Below(id).Prepend(id)).Distinct())
        {
            if (!view.Records.All.TryGetValue(id, out var record) || !view.Records.IsActive(id) || ModelOf(id) is not { } model)
                continue;
            foreach (var part in Parts)
                if (record.Components.TryGetValue(part, out var json) && Draw(part, new ComponentReader(json), id, model) is { Count: > 0 } lines)
                    result.Add((part, lines));
        }
        return result;
    }

    /// <summary>Модель объекта, а если её нет — ближайшего родителя.</summary>
    private BatchedModel? ModelOf(string? id)
    {
        for (int depth = 0; id is not null && depth < 64; depth++, id = view.Records.All.GetValueOrDefault(id)?.Parent)
            if (view.Find(id)?.Get<BatchedModel>() is { } model) return model;
        return null;
    }

    private List<Vector3> Draw(string part, ComponentReader c, string id, BatchedModel model)
    {
        model.Entity.Transform.UpdateWorldMatrix();
        var place = model.Entity.Transform.WorldMatrix.ToNumerics();
        var lines = new List<Vector3>();
        var bank = model.Pose.Bank;
        bank.Rig.Mix([new MixLayer()], new Matrix4x4[bank.Bones], pose =>
        {
            if (part == "SpringBone")
                lines.AddRange(new SpringChain(RigComponents.Read(c)).Lines(pose).Select(p => Vector3.Transform(p, place)));
            else lines.AddRange(Ball(RigComponents.ShapeOf(RigComponents.ReadCollider(c), pose, place, PlaceOf(id))));
        });
        return lines;
    }

    private Matrix4x4 PlaceOf(string id)
    {
        if (view.Find(id) is not { } entity) return Matrix4x4.Identity;
        entity.Transform.UpdateWorldMatrix();
        return entity.Transform.WorldMatrix.ToNumerics();
    }

    private static IEnumerable<Vector3> Ball(SpringShape shape)
    {
        var along = shape.To - shape.From;
        float length = along.Length(), wide = shape.Radius * 2;
        var body = new BodySetup { Shape = length < 1e-4f ? Shape.Sphere : Shape.Capsule, Size = new Vector3(wide, wide + length, wide) };
        var turn = Rotations.Between(Vector3.UnitY, along);
        return BodyLines.Of(body).Select(p => (shape.From + shape.To) / 2 + Vector3.Transform(p, turn));
    }
}
