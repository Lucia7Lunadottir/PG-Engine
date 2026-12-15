using System.Text.Json;
using PG.Rendering;

namespace PG.EditorHost;

/// <summary>
/// Свет режима префаба, как Prefab Editing Environment в Unity: в префабе нет ни солнца, ни неба, и он был чёрным
/// (её 16.12). Пока редактор говорит «stage_light: on», движок держит в сцене своё солнце и небо — их нет ни в
/// «Иерархии», ни в файле префаба (ids начинаются с <see cref="Prefix"/>; значки «Сцены» их пропускают).
/// </summary>
public sealed class StageLight(Func<SceneView> view)
{
    /// <summary>Начало id своих записей.</summary>
    public const string Prefix = "__stage";

    private const string Records = """
        {
          "__stage_sun": {"name": "Stage Sun", "parent": null, "active": true, "folder": false, "order": 0,
            "components": {"Transform": {"Position": [0, 0, 0], "Rotation": [50, -30, 0], "Scale": [1, 1, 1]},
                           "Light": {"Type": "Directional", "Color": "#fff2cc", "Intensity": 1, "CastShadows": true}}},
          "__stage_sky": {"name": "Stage Sky", "parent": null, "active": true, "folder": false, "order": 0,
            "components": {"Transform": {"Position": [0, 0, 0], "Rotation": [0, 0, 0], "Scale": [1, 1, 1]},
                           "Sky": {"Type": "Gradient", "TopColor": "#3d7fe0", "HorizonColor": "#cfe4f5", "GroundColor": "#7a7f86"}}}
        }
        """;

    private const string Gone = """{"__stage_sun": null, "__stage_sky": null}""";

    public bool On { get; private set; }

    /// <summary>Сообщение stage_light: {"on": true|false}.</summary>
    public void Set(JsonElement m)
    {
        On = m.TryGetProperty("on", out var on) && on.ValueKind == JsonValueKind.True;
        Put();
    }

    /// <summary>Сцену прислали заново (reset): свои записи стёрлись — поставить снова, если режим префаба.</summary>
    public void AfterReset()
    {
        if (On) Put();
    }

    private void Put()
    {
        using var json = JsonDocument.Parse(On ? Records : Gone);
        view().Apply(json.RootElement);
    }

    public static bool IsOwn(string id) => id.StartsWith(Prefix, StringComparison.Ordinal);
}
