using Friflo.Engine.ECS;

namespace PG;

/// <summary>
/// Ведёт ходы (TurnManager): в начале игры — первый ход, по Turns.End или AutoEnd — следующий. В начале хода ходящим
/// возвращаются очки и зовётся их OnTurnStart, в конце — OnTurnEnd (события — в конце кадра, как все вызовы).
/// Команда без участников пропускается.
/// </summary>
public sealed class TurnSystem : ISystem
{
    private World world = null!;

    public string Name => nameof(TurnSystem);
    public int Order => -1000;      // раньше твоих систем: в Update уже видно, чей ход

    public void Start(World w) => world = w;

    public void Run()
    {
        foreach (var e in world.Store.Query<TurnManager>().Entities)
        {
            ref var m = ref e.GetComponent<TurnManager>();
            if (!m.Started)
            {
                (m.Started, m.Round, m.Team, m.Unit) = (true, 1, 0, 0);
                Begin(ref m);
                continue;
            }
            var now = Moving(m);
            if (m.AutoEnd && now.Count > 0 && now.All(u => u.GetComponent<TurnUnit>().ActionsLeft <= 0))
                m.EndAsked = true;
            for (int skipped = 0; m.EndAsked && skipped <= Math.Max(1, m.Teams.Length) + All().Count; skipped++)    // пустые команды — мимо, но не по кругу
            {
                m.EndAsked = false;
                foreach (var u in Moving(m)) world.CallAll(u, "OnTurnEnd");
                Advance(ref m);
                Begin(ref m);
            }
        }
    }

    private List<Entity> All() => [.. world.Store.Query<TurnUnit>().Entities];

    /// <summary>Кто ходит сейчас: вся команда или один по инициативе.</summary>
    private List<Entity> Moving(TurnManager m)
    {
        if (m.Order == TurnOrder.Initiative) return m.Active.Exists ? [m.Active.Entity] : [];
        var team = m.Teams.Length > 0 ? m.Teams[Math.Clamp(m.Team, 0, m.Teams.Length - 1)] : "";
        return [.. All().Where(u => u.GetComponent<TurnUnit>().Team == team)];
    }

    private List<Entity> ByInitiative() =>
        [.. All().OrderByDescending(u => u.GetComponent<TurnUnit>().Initiative).ThenBy(u => u.Id)];

    private void Advance(ref TurnManager m)
    {
        if (m.Order == TurnOrder.Initiative)
        {
            if (++m.Unit >= ByInitiative().Count) (m.Unit, m.Round) = (0, m.Round + 1);
            return;
        }
        if (++m.Team >= m.Teams.Length) (m.Team, m.Round) = (0, m.Round + 1);
    }

    private void Begin(ref TurnManager m)
    {
        if (m.Order == TurnOrder.Initiative)
        {
            var order = ByInitiative();
            m.Active = order.Count > 0 ? new ObjectLink(order[Math.Min(m.Unit, order.Count - 1)]) : default;
        }
        var moving = Moving(m);
        foreach (var u in moving)
        {
            ref var unit = ref u.GetComponent<TurnUnit>();
            (unit.ActionsLeft, unit.MovesLeft) = (unit.Actions, unit.Moves);
            world.CallAll(u, "OnTurnStart");
        }
        if (moving.Count == 0 && All().Count > 0) m.EndAsked = true;          // у команды никого — ход сразу дальше
        else m.OnTurnStart.Invoke();
    }
}

/// <summary>Подключает пошаговую игру к движку: компоненты и систему.</summary>
public static class TurnComponents
{
    public static void AddTo(GameCode code)
    {
        code.AddComponent(nameof(TurnManager), TurnManager.Read);
        code.AddComponent(nameof(TurnUnit), TurnUnit.Read);
        code.AddComponent(nameof(GridMap), GridMap.Read);
        code.AddComponent(nameof(GridBlocker), GridBlocker.Read);
        code.AddComponent(nameof(GridCost), GridCost.Read);
        code.AddSystem<TurnSystem>();
    }
}
