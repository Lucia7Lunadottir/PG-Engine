using System.Numerics;

namespace PG.Pages;

/// <summary>Выбор с геймпада и стрелок: от одной кнопки к ближайшей в эту сторону.</summary>
internal sealed class UiFocus(UiElement root)
{
    public UiElement? Now { get; private set; }

    public void Set(UiElement? e)
    {
        if (Now == e) return;
        if (Now is { } old)
        {
            old.Focused = false;
            old.Touch();
        }
        Now = e;
        if (e is null) return;
        e.Focused = true;
        e.Caret = e.Get("value").Length;
        e.Touch();
        UiScroll.Reveal(e);
    }

    private IEnumerable<UiElement> Choices(UiElement from)
    {
        if (from.Style.Hidden) yield break;
        if (UiControls.CanFocus(from) && from.Box is { Width: > 0, Height: > 0 }) yield return from;
        foreach (var child in from.Children)
            foreach (var one in Choices(child)) yield return one;
    }

    public bool Any => Choices(root).Any();

    /// <summary>Выбранного уже не видно — выбора нет.</summary>
    public void Check()
    {
        if (Now is { } e && !Choices(root).Contains(e)) Set(null);
    }

    private static Vector2 Middle(UiElement e) => new(e.Box.X + e.Box.Width / 2, e.Box.Y + e.Box.Height / 2);

    public void First()
    {
        var all = Choices(root).ToList();
        if (all.Count > 0) Set(all.Find(e => e.Attributes.ContainsKey("autofocus")) ?? all[0]);
    }

    public void Move(Vector2 way)
    {
        if (Now is null)
        {
            First();
            return;
        }
        var from = Middle(Now);
        UiElement? best = null;
        float least = float.MaxValue;
        foreach (var e in Choices(root))
        {
            var to = Middle(e) - from;
            float along = Vector2.Dot(to, way), side = (to - way * along).Length();
            if (e == Now || along <= 1) continue;
            float cost = along + side * 3;
            if (cost < least) (best, least) = (e, cost);
        }
        if (best is not null) Set(best);
    }
}
