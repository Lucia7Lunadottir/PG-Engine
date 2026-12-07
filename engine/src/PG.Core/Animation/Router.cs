namespace PG.Core.Animation;

/// <summary>Куда на самом деле приведёт стрелка: в группу входят через Entry, выходят по стрелкам самой группы.</summary>
internal sealed class Router(Func<Condition, bool> holds)
{
    private const int MaxSteps = 32;        // группы, которые ведут друг в друга по кругу

    private readonly List<Condition> passed = [];
    private int steps;

    /// <summary>Условия, сработавшие по дороге в последний раз: их триггеры надо погасить.</summary>
    public IReadOnlyList<Condition> Passed => passed;

    /// <summary>Номер состояния или −1, если дороги нет. group — откуда выходят по Exit.</summary>
    public int Find(ControllerLayer layer, int target, int group)
    {
        steps = 0;
        passed.Clear();
        return Go(layer, target, group);
    }

    /// <summary>С чего начинается группа.</summary>
    public int Enter(ControllerLayer layer, int group) => Find(layer, Target.Group(group), 0);

    /// <summary>Группа и все, внутри которых она лежит, кроме самого слоя.</summary>
    public static IReadOnlyList<int> Around(ControllerLayer layer, int group)
    {
        var list = new List<int>();
        for (; group > 0 && !list.Contains(group); group = layer.Groups[group].Parent) list.Add(group);
        return list;
    }

    private int Go(ControllerLayer layer, int target, int group)
    {
        if (target >= 0) return target;
        if (++steps > MaxSteps) return -1;
        if (target == Target.Exit)
        {
            if (group <= 0) return Go(layer, Target.Group(0), 0);
            int parent = Math.Max(0, layer.Groups[group].Parent);
            return Go(layer, Choose(layer.Groups[group].Out) ?? Target.Group(parent), parent);
        }
        int inside = Target.GroupOf(target);
        return Go(layer, Choose(layer.Groups[inside].Entry) ?? layer.Groups[inside].Start, inside);
    }

    /// <summary>Первая стрелка, чьи условия выполнены; без условий — всегда.</summary>
    private int? Choose(IReadOnlyList<Transition> list)
    {
        foreach (var t in list)
        {
            if (!t.Conditions.All(holds)) continue;
            passed.AddRange(t.Conditions);
            return t.To;
        }
        return null;
    }
}
