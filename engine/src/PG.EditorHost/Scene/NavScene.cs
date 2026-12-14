using System.Numerics;
using PG.Core;
using PG.Navigation;
using PG.Rendering;
using PG.Simulation;

namespace PG.EditorHost;

/// <summary>Собирает пол и стены для навигации: всё неподвижное с Collider и земля.</summary>
public static class NavScene
{
    public const string Settings = "NavMesh";

    public static NavSettings SettingsOf(SceneRecords scene) => scene.First(Settings) is { } c ? NavSettings.Read(c) : new NavSettings();

    /// <remarks>dug — земля, какой она стала в игре; null — как в сцене.</remarks>
    public static NavGeometry Collect(SceneView view, Func<string, float[]?>? dug = null)
    {
        var result = new NavGeometry();
        foreach (var (id, record) in view.Records.All)
        {
            if (!view.Records.IsActive(id) || !(record.Components.ContainsKey("Collider") || record.Components.ContainsKey("Terrain")) || record.Components.ContainsKey("Door") || Characters.Bodies.Any(record.Components.ContainsKey))
                continue;
            if (BodyReader.Read(view.Records, id, i => ScenePhysics.BoxOf(view, i)) is { Motion: Motion.Static, Sensor: false } body)
                Add(result, body.Shape == Shape.Land && dug?.Invoke(id) is { } heights ? body with { Heights = heights } : body);
        }
        return result;
    }

    private static void Add(NavGeometry to, BodySetup b)
    {
        Vector3 Place(Vector3 p) => b.Position + Vector3.Transform(p + b.Center, b.Rotation);
        switch (b.Shape)
        {
            case Shape.Land when b.Heights is { } heights: to.AddLand(heights, b.Size, p => p + b.Position + b.Offset); break;
            case Shape.Mesh when b.Solid is { } solid: to.Add(solid.Points, solid.Indices, p => b.Position + Vector3.Transform(p * b.SolidScale, b.Rotation)); break;
            case Shape.Sphere or Shape.Capsule or Shape.Cylinder: to.AddColumn(b.Size, Place); break;
            default: to.AddBox(b.Size, Place); break;
        }
    }
}
