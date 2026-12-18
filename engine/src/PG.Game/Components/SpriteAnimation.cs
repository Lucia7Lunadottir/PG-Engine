using Friflo.Engine.ECS;
using PG.Core;

namespace PG;

/// <summary>
/// Анимация кадрами: лист спрайтов SpriteRenderer делится на клетки Columns × Rows, кадры идут слева направо в строке Row.
/// Строка — одно движение: 0 — стоит, 1 — бежит… Код меняет Row и Playing прямо в компоненте:
/// <code>ref var frames = ref self.Get&lt;SpriteAnimation&gt;(); frames.Row = running ? 1 : 0;</code>
/// </summary>
[AddComponentMenu("2d")]
[RequireComponent("SpriteRenderer")]
public struct SpriteAnimation : IComponent
{
    [Default(1)]
    [Min(1)]
    public int Columns;

    [Default(1)]
    [Min(1)]
    public int Rows;

    /// <summary>Сколько кадров в строке; 0 — вся строка (Columns).</summary>
    [Min(0)]
    public int Frames;

    /// <summary>Какая строка играет, с нуля сверху.</summary>
    [Min(0)]
    public int Row;

    [Default(12f)]
    [Min(0f)]
    public float FramesPerSecond;

    [Default(true)]
    public bool Loop;

    [Default(true)]
    public bool Playing;

    /// <summary>Какой кадр сейчас на экране (с нуля). Можно поставить из кода.</summary>
    [HideInInspector]
    public int Frame;

    /// <summary>Сколько секунд идёт текущая строка.</summary>
    [HideInInspector]
    public float Time;

    /// <summary>Кадры кончились (Loop выключен).</summary>
    [HideInInspector]
    public bool Finished;

    /// <summary>Какая строка шла в прошлый шаг: сменили Row — движение начинается с первого кадра.</summary>
    [HideInInspector]
    public int PlayedRow;

    /// <summary>Шаг на delta секунд: следующий кадр, когда пришло время.</summary>
    public void Advance(float delta)
    {
        int count = Frames > 0 ? Frames : Columns;
        if (Row != PlayedRow) (PlayedRow, Time, Frame, Finished) = (Row, 0, 0, false);
        if (!Playing || FramesPerSecond <= 0 || count <= 0) return;
        Time += delta;
        int frame = (int)(Time * FramesPerSecond);
        Finished = !Loop && frame >= count;
        Frame = Loop ? frame % count : Math.Min(frame, count - 1);
    }
}

public static class SpriteAnimationComponents
{
    public static void AddTo(GameCode code) =>
        code.Add(new GameComponent(nameof(SpriteAnimation), typeof(SpriteAnimation), (entity, values) =>
        {
            // поправили в «Свойствах» во время игры — идущий кадр не сбрасываем
            var frames = entity.HasComponent<SpriteAnimation>() ? entity.GetComponent<SpriteAnimation>() : new SpriteAnimation();
            frames.Columns = Math.Max(1, (int)values.Float("Columns", 1));
            frames.Rows = Math.Max(1, (int)values.Float("Rows", 1));
            frames.Frames = Math.Max(0, (int)values.Float("Frames", 0));
            frames.Row = Math.Max(0, (int)values.Float("Row", 0));
            frames.FramesPerSecond = values.Float("FramesPerSecond", 12);
            frames.Loop = values.Bool("Loop", true);
            frames.Playing = values.Bool("Playing", true);
            entity.AddComponent(frames);
        }, entity => entity.RemoveComponent<SpriteAnimation>()));
}
