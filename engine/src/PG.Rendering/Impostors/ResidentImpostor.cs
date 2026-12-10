using PG.Rendering.Animation;
using Stride.Rendering;

namespace PG.Rendering.Impostors;

/// <summary>
/// Последний уровень осевших копий — impostor. Места под него в списках видеокарты заведены сразу (квадрат известен заранее),
/// а рисовать его начинают, когда запекание готово: до того видеокарта выбирает только настоящие уровни (Part = 0).
/// </summary>
public sealed class ResidentImpostor(ImpostorJob job, int level)
{
    private Impostor? shown;

    /// <summary>Номер уровня: после всех уровней модели.</summary>
    public int Level => level;

    public ImpostorJob Job => job;

    /// <summary>Меньше этого — квадрат; 0 — пока не готов.</summary>
    public float Part => shown is null ? 0 : Impostors.Part;

    public float Radius => shown?.Radius ?? job.Radius;

    /// <summary>Перед кадром: готов — показать уровень (show: модель, уровень, тень ли).</summary>
    public void Attach(Action<Model, int, bool> show, bool shadows)
    {
        if (shown is not null || job.Ready is not { } ready) return;
        shown = ready;
        show(Model(ready), level, false);
        if (shadows) show(Model(ready), level, true);
    }

    private static Model Model(Impostor impostor)
    {
        var mesh = new Mesh(impostor.Quad) { MaterialIndex = 0 };
        mesh.Draw = ResidentSet.Indirect(mesh.Draw);
        return new Model { mesh, impostor.Material };
    }
}
