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
    private readonly Dictionary<string, Dictionary<string, Vector3>> fromCode = [];

    /// <summary>Поле такого компонента изменилось.</summary>
    public event Action<string>? Changed;

    /// <summary>У объекта (id) новый меш из кода: физике пора пересобрать его тело.</summary>
    public event Action<string>? MeshChanged;

    /// <summary>Дорожка «Object.Active»: объект включили или выключили. Только в игре: в редакторе включение — правка сцены.</summary>
    public event Action<string, bool>? Activated;

    public const string Active = "Object.Active";

    /// <summary>Дорожка «Light.Enabled»: компонент включили или выключили (галочка карточки). Только в игре.</summary>
    public event Action<string, string, bool>? Switched;

    public const string Enabled = "Enabled";

    /// <summary>part — доля клипа, от нуля до единицы. Поле ребёнка — «Lamp/Light.Intensity»: путь по именам детей, потом поле.</summary>
    public void Apply(string id, Clip clip, float part)
    {
        if (clip.Fields.Count + clip.Texts.Count == 0) return;
        if (clip.Fields.Keys.Concat(clip.Texts.Keys).Any(k => k.Contains('/')))
        {
            foreach (var (path, own) in ByChild(clip))
                if (path.Length == 0) Apply(id, own, part);
                else if (Child(id, path) is { } child)
                {
                    if (!borrowed.TryGetValue(id, out var lent)) borrowed[id] = lent = [];
                    lent.Add(child);                // вернуть вместе с родителем
                    Apply(child, own, part);
                }
            return;
        }
        if (!view.Records.All.TryGetValue(id, out var record)) return;
        before.TryAdd(id, record);
        var animated = clip.Fields.Keys.Where(k => k.IndexOf('.') is > 0 and var d && IsMaterial(record, k[..d], k[(d + 1)..])).Select(k => k[(k.IndexOf('.') + 1)..]);
        var mine = fromCode.TryGetValue(id, out var coded) ? coded.Keys : Enumerable.Empty<string>();     // поля, которые меняет код, тоже остаются живыми
        var changed = OwnMaterial(id, animated.Concat(mine).Distinct(), record);
        foreach (var (target, frames) in clip.Fields)
        {
            float at = Math.Clamp(part, 0, 1) * (frames.Length - 1);
            int low = (int)at;
            var value = Vector3.Lerp(frames[low], frames[Math.Min(low + 1, frames.Length - 1)], at - low);
            int dot = target.IndexOf('.');
            if (dot <= 0) continue;
            var (component, field) = (target[..dot], target[(dot + 1)..]);
            if (target == Active)
            {
                bool on = value.X > .5f;
                if (!last.TryGetValue((id, target), out var was) || was.X > .5f != on)
                    Activated?.Invoke(id, on);
                last[(id, target)] = value;
                continue;
            }
            if (field == Enabled && !HasOwnField(record, component, field))
            {
                bool on = value.X > .5f;
                if (!last.TryGetValue((id, target), out var was) || was.X > .5f != on)
                    Switched?.Invoke(id, component, on);
                last[(id, target)] = value;
                continue;
            }
            if (IsMaterial(record, component, field)) materials.Set(id, field, value);
            else if (world is not null && world.SetField(world.Find(id) ?? default, component, field, value))
                continue;
            else if (!last.TryGetValue((id, target), out var old) || old != value || !ReferenceEquals(record, view.Records.All[id]))
            {
                last[(id, target)] = value;
                changed = Put(changed ?? record, component, field, value) ?? changed;
            }
        }
        foreach (var (target, frames) in clip.Texts)
        {
            var text = frames[Math.Clamp((int)(Math.Clamp(part, 0, 1) * (frames.Length - 1) + 1e-4f), 0, frames.Length - 1)];
            int dot = target.IndexOf('.');
            if (dot <= 0 || lastText.TryGetValue((id, target), out var old) && old == text && ReferenceEquals(record, view.Records.All[id]))
                continue;
            lastText[(id, target)] = text;
            changed = PutText(changed ?? record, target[..dot], target[(dot + 1)..], text) ?? changed;
        }
        if (changed is null || ReferenceEquals(changed, record)) return;
        view.Change(id, changed);
        foreach (var target in clip.Fields.Keys.Concat(clip.Texts.Keys))
            Changed?.Invoke(target.Split('.')[0]);
    }

    private readonly Dictionary<(string Id, string Target), string> lastText = [];

    /// <summary>У компонента своё поле с таким именем (тогда «Enabled» — обычное поле, а не галочка карточки).</summary>
    private static bool HasOwnField(EntityRecord record, string component, string field) =>
        (record.Components.TryGetValue(component, out var json) || record.Off.TryGetValue(component, out json))
        && json.ValueKind == JsonValueKind.Object && json.TryGetProperty(field, out _);
    private readonly System.Runtime.CompilerServices.ConditionalWeakTable<Clip, Dictionary<string, Clip>> split = [];

    /// <summary>Клип по детям: путь → поля этого ребёнка без пути. Считается один раз на клип.</summary>
    private Dictionary<string, Clip> ByChild(Clip clip) => split.GetValue(clip, c =>
    {
        static string PathOf(string key) => key.LastIndexOf('/') is var cut and >= 0 ? key[..cut] : "";
        static string FieldOf(string key) => key[(key.LastIndexOf('/') + 1)..];
        return c.Fields.Keys.Concat(c.Texts.Keys).Select(PathOf).Distinct().ToDictionary(path => path, path => new Clip(c.Name, c.Length, c.Loop, [])
        {
            Fields = c.Fields.Where(f => PathOf(f.Key) == path).ToDictionary(f => FieldOf(f.Key), f => f.Value),
            Texts = c.Texts.Where(f => PathOf(f.Key) == path).ToDictionary(f => FieldOf(f.Key), f => f.Value),
        });
    });

    private readonly Dictionary<(string Id, string Path), string> children = [];
    private readonly Dictionary<string, HashSet<string>> borrowed = [];

    /// <summary>Ребёнок по пути имён «Arm/Lamp»; null — такого нет. Им же клип двигает детей (ClipMotion).</summary>
    public string? Child(string id, string path)
    {
        if (children.TryGetValue((id, path), out var known) && view.Records.All.ContainsKey(known))
            return known;
        string? now = id;
        foreach (var name in path.Split('/'))
        {
            now = view.Records.All.FirstOrDefault(r => r.Value.Parent == now && r.Value.Name == name).Key;
            if (now is null) return null;
        }
        return children[(id, path)] = now;
    }

    /// <summary>Строка — в поле компонента: выбор из списка, файл, ссылка.</summary>
    private static EntityRecord? PutText(EntityRecord record, string component, string field, string text)
    {
        if (!record.Components.TryGetValue(component, out var json) || json.ValueKind != JsonValueKind.Object)
            return null;
        var node = JsonObject.Create(json)!;
        node[field] = text;
        return With(record, component, node);
    }

    /// <summary>Код игры меняет поле материала объекта (Renderer.Set). Значения помнятся: новый личный материал получает их все.</summary>
    public void SetFromCode(string id, string field, Vector3 value)
    {
        if (!view.Records.All.TryGetValue(id, out var record)) return;
        if (!fromCode.TryGetValue(id, out var mine)) fromCode[id] = mine = [];
        mine[field] = value;
        before.TryAdd(id, record);
        if (OwnMaterial(id, mine.Keys.Concat(Animated(record)).Distinct(), record) is { } changed)
        {
            view.Change(id, changed);
            foreach (var (name, v) in mine) materials.Set(id, name, v);      // материал новый: в нём только то, что в файле
        }
        else materials.Set(id, field, value);
    }

    /// <summary>Код игры надел другой материал: личные правки пропадают.</summary>
    public void SetMaterialFromCode(string id, string material)
    {
        if (!view.Records.All.TryGetValue(id, out var record) || !record.Components.TryGetValue(Mesh, out var json))
            return;
        before.TryAdd(id, record);
        fromCode.Remove(id);
        var node = JsonObject.Create(json)!;
        node["Material"] = material;
        node.Remove(MeshView.Instance);
        node.Remove(MeshView.AnimatedFields);
        view.Change(id, With(record, Mesh, node));
    }

    /// <summary>Код игры дал объекту свою картинку (Texture2D или файл): материал объекта берёт её вместо своей.</summary>
    public void SetTextureFromCode(string id, string texture)
    {
        if (!view.Records.All.TryGetValue(id, out var record) || !record.Components.TryGetValue(Mesh, out var json))
            return;
        if (new ComponentReader(json).Text(MeshView.CodeTexture, "") == texture) return;
        before.TryAdd(id, record);
        var node = JsonObject.Create(json)!;
        node[MeshView.CodeTexture] = texture;
        view.Change(id, With(record, Mesh, node));
    }

    /// <summary>Код игры дал объекту свой меш (MeshData): в поле Mesh — его ключ, модель из файла снимается. Нет MeshRenderer — появится.</summary>
    public void SetMeshFromCode(string id, string key)
    {
        if (!view.Records.All.TryGetValue(id, out var record)) return;
        before.TryAdd(id, record);
        var node = record.Components.TryGetValue(Mesh, out var json) ? JsonObject.Create(json)! : new JsonObject { ["Color"] = "#ffffff" };
        node["Mesh"] = key;
        node["Model"] = "";
        view.Change(id, With(record, Mesh, node));
        Changed?.Invoke(Mesh);
        MeshChanged?.Invoke(id);
    }

    /// <summary>Код игры меняет текстовое поле компонента сцены (self.SpriteRenderer.Sprite). То же значение — ничего не делает.</summary>
    public void SetTextFromCode(string id, string component, string field, string text)
    {
        if (!view.Records.All.TryGetValue(id, out var record) || !record.Components.TryGetValue(component, out var json) || json.ValueKind != JsonValueKind.Object)
            return;
        if (new ComponentReader(json).Text(field, "") == text) return;
        before.TryAdd(id, record);
        var node = JsonObject.Create(json)!;
        node[field] = text;
        view.Change(id, With(record, component, node));
        Changed?.Invoke(component);
    }

    /// <summary>Код игры меняет поле компонента сцены (self.Light.Intensity). kind — на случай, если в сцене поля ещё нет.</summary>
    public void SetFieldFromCode(string id, string component, string field, Vector3 value, string kind)
    {
        if (!view.Records.All.TryGetValue(id, out var record)) return;
        before.TryAdd(id, record);
        if (Put(record, component, field, value, kind) is not { } changed) return;
        view.Change(id, changed);
        Changed?.Invoke(component);
    }

    private static string[] Animated(EntityRecord record) =>
        record.Components.TryGetValue(Mesh, out var json) && new ComponentReader(json).Text(MeshView.AnimatedFields, "") is { Length: > 0 } fields ? fields.Split(',') : [];

    /// <summary>Объект поправили в редакторе: прежняя запись больше не нужна.</summary>
    public void Forget(string id)
    {
        before.Remove(id);
        fromCode.Remove(id);
        foreach (var key in last.Keys.Where(k => k.Id == id).ToList()) last.Remove(key);
        foreach (var key in lastText.Keys.Where(k => k.Id == id).ToList()) lastText.Remove(key);
    }

    /// <summary>Вернуть объект таким, какой он в сцене.</summary>
    public void Restore(string id)
    {
        if (borrowed.Remove(id, out var kids))
            foreach (var kid in kids) Restore(kid);
        if (before.Remove(id, out var record)) view.Change(id, record);
        Forget(id);
    }

    /// <summary>У куба без файла материала цвет лежит прямо в MeshRenderer.</summary>
    private static bool IsMaterial(EntityRecord record, string component, string field) => component == Material
        || component == Mesh && field is "Color" or "Metallic" or "Roughness" && record.Components.TryGetValue(Mesh, out var json) && new ComponentReader(json).Text("Material", "").Length == 0;

    /// <summary>Материал обычно общий на всех; анимированному объекту нужен свой. null — он уже есть или не нужен.</summary>
    private static EntityRecord? OwnMaterial(string id, IEnumerable<string> wanted, EntityRecord record)
    {
        var fields = string.Join(',', wanted.Order(StringComparer.Ordinal));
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
    private static EntityRecord? Put(EntityRecord record, string component, string field, Vector3 v, string kind = "")
    {
        if (!record.Components.TryGetValue(component, out var json) || json.ValueKind != JsonValueKind.Object)
            return null;
        var node = JsonObject.Create(json)!;
        static int Byte(float x) => (int)MathF.Round(Math.Clamp(x, 0, 1) * 255);
        JsonNode? value = json.TryGetProperty(field, out var now) ? now.ValueKind switch
        {
            JsonValueKind.True or JsonValueKind.False => v.X > .5f,
            JsonValueKind.Array => now.GetArrayLength() == 2 ? new JsonArray(v.X, v.Y) : new JsonArray(v.X, v.Y, v.Z),
            JsonValueKind.String when now.GetString()!.StartsWith('#') => $"#{Byte(v.X):x2}{Byte(v.Y):x2}{Byte(v.Z):x2}",
            JsonValueKind.Number => v.X,
            _ => null,
        } : kind switch
        {
            "color" => $"#{Byte(v.X):x2}{Byte(v.Y):x2}{Byte(v.Z):x2}",
            "bool" => v.X > .5f,
            "number" => v.X,
            _ => null,
        };
        if (value is null) return null;
        node[field] = value;
        return With(record, component, node);
    }
}
