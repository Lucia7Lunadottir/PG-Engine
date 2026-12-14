using System.Collections.Concurrent;
using System.Numerics;

namespace PG.EditorHost;

/// <summary>Материалы идущей игры слушаются кода (Renderer.Set). Системы идут в нескольких потоках, поэтому правки копятся и применяются раз в кадр.</summary>
public sealed class PlayRenderer : IRenderControl
{
    private readonly FieldAnimation fields;
    private readonly ConcurrentQueue<(string Id, string Field, Vector3 Value, string? Material, string? Component, string Kind)> asked = new();

    public PlayRenderer(World world, FieldAnimation fields)
    {
        this.fields = fields;
        world.Renderer = this;
    }

    public void Set(string id, string field, Vector3 value) => asked.Enqueue((id, field, value, null, null, ""));

    public void SetMaterial(string id, string material) => asked.Enqueue((id, "", default, material, null, ""));

    public void SetField(string id, string component, string field, Vector3 value, string kind) => asked.Enqueue((id, field, value, null, component, kind));

    /// <summary>Раз в кадр, после систем.</summary>
    public void Step()
    {
        while (asked.TryDequeue(out var a))
            if (a.Id.Length == 0) continue;
            else if (a.Material is { } material) fields.SetMaterialFromCode(a.Id, material);
            else if (a.Component is { } component)
                fields.SetFieldFromCode(a.Id, component, a.Field, a.Value, a.Kind);
            else fields.SetFromCode(a.Id, a.Field, a.Value);
    }
}
