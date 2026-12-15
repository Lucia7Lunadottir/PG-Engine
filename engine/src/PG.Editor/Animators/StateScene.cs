using System.Numerics;
using PG.UIElements;

namespace PG.Editor.Animators;

/// <summary>
/// Поле «Аниматора», каким оно выглядит прямо сейчас: то, что прислал редактор (State, Live), плюс то, чего он не знает, —
/// плашки, которые сейчас тащат, места Entry, Any State и Exit (в файл они не пишутся) и выделение.
/// Здесь же ответы на «что под мышью».
/// </summary>
public sealed class StateScene
{
    public AnimatorState State { get; private set; } = AnimatorState.Empty;
    public AnimatorLive Live { get; set; } = AnimatorLive.Empty;

    /// <summary>Выделенные плашки.</summary>
    public HashSet<string> Boxes { get; } = [];

    /// <summary>Выделенные стрелки.</summary>
    public HashSet<(string From, string To)> Arrows { get; } = [];

    /// <summary>Плашки, которые сейчас тащат: где они, пока редактор не записал.</summary>
    public Dictionary<string, Vector2> Moved { get; } = [];

    /// <summary>Куда человек отодвинул Entry, Any State и Exit: помнится, пока показано то же поле.</summary>
    private readonly Dictionary<string, Vector2> pinned = [];
    private long view = -1;

    /// <summary>Редактор прислал поле заново. Выделение остаётся у тех, кто ещё есть; недотащенное забыто.</summary>
    public void Show(AnimatorState state)
    {
        if (state.View != view)
        {
            pinned.Clear();
            Boxes.Clear();
            Arrows.Clear();
        }
        view = state.View;
        State = state;
        Moved.Clear();
        Boxes.RemoveWhere(id => state.Box(id) is null);
        Arrows.RemoveWhere(pair => !state.Arrows.Any(a => (a.From, a.To) == pair));
    }

    public Vector2 Place(StateBox box)
    {
        if (Moved.TryGetValue(box.Id, out var dragged)) return dragged;
        if (pinned.TryGetValue(box.Id, out var kept)) return kept;
        return new Vector2(box.X, box.Y);
    }

    /// <summary>Постоянную плашку отпустили на новом месте: запомнить его.</summary>
    public void Pin(string id, Vector2 at) => pinned[id] = at;

    public StateArrow? Arrow((string From, string To) pair) => State.Arrows.FirstOrDefault(a => (a.From, a.To) == pair);

    /// <summary>Концы стрелки на поле; null — одной из плашек нет.</summary>
    public (Vector2 A, Vector2 B)? Ends(StateArrow arrow)
    {
        if (State.Box(arrow.From) is not { } from || State.Box(arrow.To) is not { } to) return null;
        return StateLayout.Arrow(Place(from), Place(to));
    }

    /// <summary>Плашка под точкой поля: поздние — раньше ранних (они нарисованы сверху).</summary>
    public StateBox? BoxAt(Vector2 at) => State.Boxes.LastOrDefault(b => StateLayout.Box(Place(b)).Contains(at));

    public StateArrow? ArrowAt(Vector2 at)
    {
        foreach (var arrow in State.Arrows)
            if (Ends(arrow) is { } ends && StateLayout.Away(at, ends.A, ends.B) < StateLayout.Reach) return arrow;
        return null;
    }

    /// <summary>Плашки, задетые прямоугольником на поле (выделение рамкой).</summary>
    public IEnumerable<string> Touched(Rect band)
    {
        foreach (var box in State.Boxes)
        {
            var own = StateLayout.Box(Place(box));
            bool apart = own.x > band.x + band.width || own.x + own.width < band.x || own.y > band.y + band.height || own.y + own.height < band.y;
            if (!apart) yield return box.Id;
        }
    }

    /// <summary>Прямоугольник вокруг всех плашек; null — поле пустое.</summary>
    public Rect? Bounds()
    {
        if (State.Boxes.Count == 0) return null;
        var places = State.Boxes.Select(Place).ToArray();
        float left = places.Min(p => p.X);
        float top = places.Min(p => p.Y);
        float right = places.Max(p => p.X) + StateLayout.Width;
        float bottom = places.Max(p => p.Y) + StateLayout.Height;
        return new Rect(left, top, right - left, bottom - top);
    }

    /// <summary>Выделенные состояния и группы (без постоянных плашек).</summary>
    public List<string> ChosenPlaces => [.. State.Boxes.Where(b => !b.Fixed && Boxes.Contains(b.Id)).Select(b => b.Id)];

    /// <summary>Переходы выделенных стрелок.</summary>
    public List<string> ChosenTransitions => [.. State.Arrows.Where(a => Arrows.Contains((a.From, a.To))).SelectMany(a => a.Ids)];
}
