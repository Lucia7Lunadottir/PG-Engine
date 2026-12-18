using PG.Core;
using PG.Core.Baking;
using PG.Rendering.Assets;
using Stride.Engine;

namespace PG.Rendering.Views;

/// <summary>Отметка на объекте: здесь запечён свет.</summary>
public sealed class LightProbesMark : EntityComponent;

/// <summary>
/// Компонент LightProbes: коробка, в которой свет запечён. Запечённых коробок может быть несколько (дом и улица вокруг) —
/// каждая своим слоем, меньшая главнее: комната внутри улицы берёт свет комнаты. Живой свет (Realtime) один, и пока он есть,
/// запечённые ждут.
/// </summary>
public sealed class LightProbesView(ProbeLight light, LiveLight live, AssetLibrary assets) : IComponentView
{
    private readonly Dictionary<LightProbesMark, BakedBox> boxes = [];
    private LightProbesMark? realtime;
    private bool bakedChanged;

    /// <summary>Коробка с живым светом: её настройки; null — такой нет.</summary>
    public (Entity Entity, ComponentReader Settings)? Realtime { get; private set; }

    /// <summary>Живой свет надо показать заново.</summary>
    public bool Changed { get; set; }

    public string Component => "LightProbes";

    public void Show(Entity entity, ComponentReader c)
    {
        var mark = new LightProbesMark();
        entity.Add(mark);
        if (c.Text("Mode", "Baked") is "Realtime" or "Plasma" or "Clusters")          // Plasma и Clusters — старые имена живого света Realtime
        {
            (realtime, Realtime, Changed) = (mark, (entity, c), true);
            return;
        }
        var file = c.Text("Baked", "");
        if (file.Length == 0 || assets.Folder is not { } folder || ProbeFile.Read(Path.Combine(folder, file)) is not { } baked)
            return;
        boxes[mark] = new BakedBox(baked.Grid, baked.Probes, Math.Max(0, c.Float("Power", 1)));
        bakedChanged = true;
    }

    /// <summary>Перед кадром: объект убрали — его света больше нет.</summary>
    public void Update()
    {
        foreach (var gone in boxes.Keys.Where(mark => mark.Entity is null).ToList())
        {
            boxes.Remove(gone);
            bakedChanged = true;
        }
        if (realtime is not null && realtime.Entity is null)
        {
            (realtime, Realtime) = (null, null);
            live.Stop();
            light.Clear();
            bakedChanged = true;
        }
        if (!bakedChanged || Realtime is not null) return;
        bakedChanged = false;
        live.Stop();
        if (boxes.Count == 0) light.Clear();
        else light.Show(boxes.Values.OrderBy(box => box.Grid.X * box.Grid.Y * box.Grid.Z * box.Grid.Step * box.Grid.Step * box.Grid.Step).ToList());
    }
}
