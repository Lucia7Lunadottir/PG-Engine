using System.Numerics;
using System.Text.Json;
using System.Text.Json.Nodes;
using PG.Core;
using PG.Core.Animation;
using PG.Rendering;
using PG.Rendering.Views;

namespace PG.EditorHost;

/// <summary>Анимирует любые поля: свет, туман, камеру, материал, числа из кода игры. Клип хранит их под именами «Light.Intensity», «Material.Color».</summary>
public sealed class FieldAnimation(SceneView view, MaterialAnimation materials, World? world)
{
    private const string Material = "Material", Mesh = "MeshRenderer";

    private readonly Dictionary<(string Id, string Target), Vector3> last = [];
    private readonly Dictionary<string, EntityRecord> before = [];

    /// <summary>Поле такого компонента изменилось.</summary>
    public event Action<string>? Changed;

    /// <summary>part — доля клипа, от нуля до единицы.</summary>
    public void Apply(string id, Clip clip, float part)
    {
        if (clip.Fields.Count == 0 || !view.Records.All.TryGetValue(id, out var record)) return;
        before.TryAdd(id, record);
        var changed = OwnMaterial(id, clip, record);
        foreach (var (target, frames) in clip.Fields)
        {
            float at = Math.Clamp(part, 0, 1) * (frames.Length - 1);
            int low = (int)at;
            var value = Vector3.Lerp(frames[low], frames[Math.Min(low + 1, frames.Length - 1)], at - low);
            int dot = target.IndexOf('.');
            if (dot <= 0) continue;
            var (component, field) = (target[..dot], target[(dot + 1)..]);
            if (IsMaterial(record, component, field)) materials.Set(id, field, value);
            else if (world is not null && world.SetField(world.Find(id) ?? default, component, field, value)) continue;
            else if (!last.TryGetValue((id, target), out var old) || old != value || !ReferenceEquals(record, view.Records.All[id]))
            {
                last[(id, target)] = value;
                changed = Put(changed ?? record, component, field, value) ?? changed;
            }
        }
        if (changed is null || ReferenceEquals(changed, record)) return;
        view.Change(id, changed);
        foreach (var target in clip.Fields.Keys) Changed?.Invoke(target.Split('.')[0]);
    }

    /// <summary>Объект поправили в редакторе: прежняя запись больше не нужна.</summary>
    public void Forget(string id)
    {
        before.Remove(id);
        foreach (var key in last.Keys.Where(k => k.Id == id).ToList()) last.Remove(key);
    }

    /// <summary>Вернуть объект таким, какой он в сцене.</summary>
    public void Restore(string id)
    {
        if (before.Remove(id, out var record)) view.Change(id, record);
        Forget(id);
    }

    /// <summary>У куба без файла материала цвет лежит прямо в MeshRenderer.</summary>
    private static bool IsMaterial(EntityRecord record, string component, string field) => component == Material
        || component == Mesh && field is "Color" or "Metallic" or "Roughness" && record.Components.TryGetValue(Mesh, out var json) && new ComponentReader(json).Text("Material", "").Length == 0;

    /// <summary>Материал обычно общий на всех; анимированному объекту нужен свой. null — он уже есть или не нужен.</summary>
    private static EntityRecord? OwnMaterial(string id, Clip clip, EntityRecord record)
    {
        var fields = string.Join(',', clip.Fields.Keys.Where(k => k.IndexOf('.') is > 0 and var d && IsMaterial(record, k[..d], k[(d + 1)..])).Select(k => k[(k.IndexOf('.') + 1)..]));
        if (fields.Length == 0 || !record.Components.TryGetValue(Mesh, out var json)) return null;
        var c = new ComponentReader(json);
        if (c.Text(MeshView.Instance, "") == id && c.Text(MeshView.AnimatedFields, "") == fields) return null;
        var node = JsonObject.Create(json)!;
        (node[MeshView.Instance], node[MeshView.AnimatedFields]) = (id, fields);
        return With(record, Mesh, node);
    }

    private static EntityRecord With(EntityRecord record, string component, JsonObject values) =>
        record with { Components = new Dictionary<string, JsonElement>(record.Components) { [component] = JsonSerializer.SerializeToElement(values) } };

    /// <summary>Поле в том же виде, в каком оно лежит в сцене: число, галочка, цвет или три числа.</summary>
    private static EntityRecord? Put(EntityRecord record, string component, string field, Vector3 v)
    {
        if (!record.Components.TryGetValue(component, out var json) || json.ValueKind != JsonValueKind.Object) return null;
        var node = JsonObject.Create(json)!;
        static int Byte(float x) => (int)MathF.Round(Math.Clamp(x, 0, 1) * 255);
        JsonNode? value = json.TryGetProperty(field, out var now) ? now.ValueKind switch
        {
            JsonValueKind.True or JsonValueKind.False => v.X > .5f,
            JsonValueKind.Array => now.GetArrayLength() == 2 ? new JsonArray(v.X, v.Y) : new JsonArray(v.X, v.Y, v.Z),
            JsonValueKind.String when now.GetString()!.StartsWith('#') => $"#{Byte(v.X):x2}{Byte(v.Y):x2}{Byte(v.Z):x2}",
            JsonValueKind.Number => v.X,
            _ => null,
        } : null;
        if (value is null) return null;
        node[field] = value;
        return With(record, component, node);
    }
}
