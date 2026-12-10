using System.Diagnostics;

namespace PG.EditorHost;

/// <summary>
/// Время сцены: им живут частицы, VFX и Time в шейдерах (вода, ветер). В «Сцене» его можно остановить кнопкой «Пауза»
/// (её просьба 10.12: «обновлять сцену постоянно… кнопка включения и выключения, и паузы особенно»). Идёт само по себе,
/// а не по числу кадров: кадры в «Сцене» редкие, и без этого вода прыгала бы.
/// </summary>
public sealed class SceneTime
{
    private readonly Stopwatch watch = Stopwatch.StartNew();
    private double last;

    /// <summary>Стоит: кадры рисуются, но частицы и шейдеры замерли.</summary>
    public bool Paused { get; set; }

    /// <summary>Сколько секунд сцена прожила, без пауз.</summary>
    public double Now { get; private set; }

    /// <summary>Сколько прошло с прошлого кадра; на паузе ноль. Не больше 0,1 с: после долгого простоя частицы не прыгают.</summary>
    public float Delta { get; private set; }

    /// <summary>Кнопки над «Сценой» (сообщение scene_time): paused — пауза, restart — частицы и VFX сначала.</summary>
    public void AddTo(Commands commands, Action restart) => commands.On("scene_time", m =>
    {
        var message = new PG.Core.ComponentReader(m);
        Paused = message.Bool("paused", Paused);
        if (message.Bool("restart", false)) restart();
    });

    /// <summary>Перед каждым кадром.</summary>
    public void Step()
    {
        double real = watch.Elapsed.TotalSeconds;
        float passed = (float)Math.Min(.1, real - last);
        last = real;
        Delta = Paused ? 0 : passed;
        Now += Delta;
    }
}
