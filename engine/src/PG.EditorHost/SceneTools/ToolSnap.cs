namespace PG.EditorHost.SceneTools;

/// <summary>
/// Привязка (магнит) у ручек: шаг сетки, угла и масштаба. Active — действует сейчас: включена и Ctrl не зажат — или
/// выключена, но Ctrl зажат. Space — режим осей: global (мира), local (объекта), grid (мира, и объект встаёт точно на сетку).
/// Те же правила, что были у редактора (scene/tools/spaces.py).
/// </summary>
public sealed record ToolSnap(bool Enabled, bool Held, float Step, float Angle, float ScaleStep, string Space)
{
    public static readonly ToolSnap None = new(false, false, .5f, 15, .1f, "global");

    public bool Active => Enabled != Held;

    /// <summary>Округлить до шага, если привязка действует.</summary>
    public float Apply(float value, float step) => Active && step > 0 ? MathF.Round(value / step) * step : value;

    /// <summary>На сколько сдвинуть вдоль оси. start — где объект стоял на этой оси.</summary>
    public float Distance(float start, float way)
    {
        if (Space == "grid") return Held || Step <= 0 ? way : MathF.Round((start + way) / Step) * Step - start;
        return Apply(way, Step);
    }

    /// <summary>На сколько градусов повернуть.</summary>
    public float Turn(float degrees)
    {
        if (Space == "grid") return Held || Angle <= 0 ? degrees : MathF.Round(degrees / Angle) * Angle;
        return Apply(degrees, Angle);
    }
}
