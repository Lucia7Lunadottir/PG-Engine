using System.Collections.Concurrent;
using System.Numerics;

namespace PG.EditorHost;

/// <summary>Материалы идущей игры слушаются кода (Renderer.Set). Системы идут в нескольких потоках, поэтому правки копятся и применяются раз в кадр.</summary>
public sealed class PlayRenderer : IRenderControl
{
    private readonly FieldAnimation fields;
    private readonly ConcurrentQueue<(string Id, string Field, Vector3 Value, string? Material, string? Component, string Kind)> asked = new();

    private readonly Func<string, PG.Core.Meshes.RuntimePicture?> load;

    /// <summary>load — пиксели файла картинки (их читает библиотека ассетов).</summary>
    public PlayRenderer(World world, FieldAnimation fields, Func<string, PG.Core.Meshes.RuntimePicture?> load)
    {
        (this.fields, this.load) = (fields, load);
        world.Renderer = this;
        PG.Core.Meshes.RuntimeMeshes.Clear();          // меши прошлого запуска игры не нужны
        PG.Core.Meshes.RuntimeLines.Clear();           // и точки линий
        PG.Core.Meshes.RuntimeTextures.Clear();        // и картинки из кода
        PG.Core.Graphs.ShaderGlobals.Clear();          // и общие числа шейдеров
        PG.Core.Meshes.RuntimeCompute.Clear();         // и вычисления
    }

    public void Set(string id, string field, Vector3 value) => asked.Enqueue((id, field, value, null, null, ""));

    public void SetMaterial(string id, string material) => asked.Enqueue((id, "", default, material, null, ""));

    public void SetField(string id, string component, string field, Vector3 value, string kind) => asked.Enqueue((id, field, value, null, component, kind));

    private readonly ConcurrentQueue<(string Id, string Component, string Field, string Value)> texts = new();

    public void SetText(string id, string component, string field, string value) => texts.Enqueue((id, component, field, value));

    private readonly ConcurrentQueue<(string Id, PG.Core.Meshes.RuntimeMesh Mesh)> meshes = new();
    private readonly ConcurrentQueue<(string Id, string Texture)> textures = new();

    public void SetTexture(string id, string texture) => textures.Enqueue((id, texture));

    public PG.Core.Meshes.RuntimePicture? LoadPicture(string file) => file.Length == 0 ? null : load(file);

    public void SetMesh(string id, PG.Core.Meshes.RuntimeMesh mesh) => meshes.Enqueue((id, mesh));

    /// <summary>Раз в кадр, после систем.</summary>
    public void Step()
    {
        while (meshes.TryDequeue(out var m))
            if (m.Id.Length > 0) fields.SetMeshFromCode(m.Id, PG.Core.Meshes.RuntimeMeshes.Put(m.Id, m.Mesh));
        while (textures.TryDequeue(out var t))
            if (t.Id.Length > 0) fields.SetTextureFromCode(t.Id, t.Texture);
        while (texts.TryDequeue(out var text))
            if (text.Id.Length > 0) fields.SetTextFromCode(text.Id, text.Component, text.Field, text.Value);
        while (asked.TryDequeue(out var a))
            if (a.Id.Length == 0) continue;
            else if (a.Material is { } material) fields.SetMaterialFromCode(a.Id, material);
            else if (a.Component is { } component)
                fields.SetFieldFromCode(a.Id, component, a.Field, a.Value, a.Kind);
            else fields.SetFromCode(a.Id, a.Field, a.Value);
    }
}
