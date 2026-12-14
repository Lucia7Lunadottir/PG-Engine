using PG.Core;
using PG.Core.Baking;
using PG.Rendering.Assets;
using Stride.Engine;

namespace PG.Rendering.Views;

/// <summary>Отметка на объекте: здесь запечён свет.</summary>
public sealed class LightProbesMark : EntityComponent;

/// <summary>Компонент LightProbes: коробка, в которой свет запечён. Если их несколько, действует последняя показанная.</summary>
public sealed class LightProbesView(ProbeLight light, LiveLight live, AssetLibrary assets) : IComponentView
{
    private LightProbesMark? shown;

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
            (shown, Realtime, Changed) = (mark, (entity, c), true);
            return;
        }
        var file = c.Text("Baked", "");
        if (file.Length == 0 || assets.Folder is not { } folder || ProbeFile.Read(Path.Combine(folder, file)) is not { } baked)
            return;
        light.Show(baked.Grid, baked.Probes, Math.Max(0, c.Float("Power", 1)));
        (shown, Realtime) = (mark, null);
        live.Stop();
    }

    /// <summary>Перед кадром: объект убрали — света больше нет.</summary>
    public void Update()
    {
        if (shown is null || shown.Entity is not null) return;
        (shown, Realtime) = (null, null);
        live.Stop();
        light.Clear();
    }
}
