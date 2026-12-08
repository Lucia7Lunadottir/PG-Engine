using System.Text.Json;
using PG.Core;

namespace PG.Rendering.Animation;

/// <summary>Компонент BlendShapes: мимика, выставленная в «Свойствах».</summary>
public sealed class SceneFaces(SceneView view)
{
    public const string Component = "BlendShapes";
    private readonly Dictionary<string, (BatchedModel? Model, string Values)> shown = [];

    /// <summary>Перед кадром. Делает что-то, только если мимику поменяли или модель загрузилась заново.</summary>
    public void Update()
    {
        foreach (var id in shown.Keys)          // убирать из словаря во время обхода можно
        {
            if (Has(id)) continue;
            view.Find(id)?.Get<BatchedModel>()?.SetFace(new Dictionary<string, float>());
            shown.Remove(id);
        }
        var all = view.Records.With(Component);
        for (int i = 0; i < all.Count; i++)
        {
            var (id, record) = all[i];
            var model = view.Find(id)?.Get<BatchedModel>();
            var text = record.Components[Component].GetRawText();
            if (shown.TryGetValue(id, out var old) && old.Model == model && old.Values == text) continue;
            shown[id] = (model, text);
            model?.SetFace(Read(record.Components[Component]));
        }
    }

    private bool Has(string id) => view.Records.All.TryGetValue(id, out var r) && r.Components.ContainsKey(Component);

    private static Dictionary<string, float> Read(JsonElement json) =>
        json.ValueKind == JsonValueKind.Object && json.TryGetProperty("Weights", out var all) && all.ValueKind == JsonValueKind.Object
            ? all.EnumerateObject().Where(p => p.Value.ValueKind == JsonValueKind.Number).ToDictionary(p => p.Name, p => p.Value.GetSingle())
            : [];
}
