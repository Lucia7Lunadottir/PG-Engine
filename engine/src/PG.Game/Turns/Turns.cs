using PG.Core;

namespace PG;

public enum TurnOrder
{
    /// <summary>Ходит вся команда, потом следующая (как в Advance Wars, шахматах).</summary>
    Teams,
    /// <summary>Каждый по очереди, у кого инициатива больше — раньше (как в Heroes, Divinity).</summary>
    Initiative,
}

/// <summary>
/// Кто сейчас ходит. Один на сцену. Команды — по порядку списка Teams. Ход меняет Turns.End(); с AutoEnd — сам, когда у всех
/// ходящих кончились очки действий. В начале хода TurnUnit получают свои очки обратно, а у их логик и скриптов
/// вызывается OnTurnStart(ObjectLink self) (в «Логике» — событие OnTurnStart), в конце — OnTurnEnd.
/// </summary>
[AddComponentMenu("turns")]
public struct TurnManager : IComponent
{
    [DefaultList("Player", "Enemy")]
    [Tooltip("команды по порядку ходов; у участника (TurnUnit) в поле Team — одна из них")]
    public string[] Teams;
    [Tooltip("Teams — ходит вся команда, потом следующая; Initiative — каждый по очереди, у кого Initiative больше — раньше")]
    public TurnOrder Order;
    [Tooltip("ход сам переходит дальше, когда у всех ходящих кончились действия (Actions)")]
    public bool AutoEnd;
    /// <summary>Ход начался (номер раунда — Turns.Round): для интерфейса — «Ход игрока», «Раунд 3».</summary>
    [Tooltip("ход начался — например, показать «Ход игрока»")]
    public GameEvent OnTurnStart;

    internal int Round, Team, Unit;
    internal bool Started, EndAsked;
    internal ObjectLink Active;

    internal static TurnManager Read(ComponentReader c)
    {
        var teams = c.List("Teams", v => v.Text("Value", ""));
        return new()
        {
            Teams = teams.Length > 0 ? teams : ["Player", "Enemy"],
            Order = c.Enum("Order", TurnOrder.Teams),
            AutoEnd = c.Bool("AutoEnd", false),
            OnTurnStart = GameEvent.Read(c.Json("OnTurnStart")),
        };
    }
}

/// <summary>
/// Участник пошаговой игры: команда, инициатива, сколько действий и шагов за ход. Его клетка занята для чужих путей.
/// Сколько осталось сейчас — Turns.ActionsLeft / MovesLeft, потратить — Turns.Spend / SpendMoves.
/// </summary>
[AddComponentMenu("turns")]
public struct TurnUnit : IComponent
{
    [Default("Player")]
    public string Team;
    [Default(10f)]
    [Min(-1000f)]
    [Max(1000f)]
    public float Initiative;
    [Default(1)]
    [Min(0f)]
    [Max(100f)]
    [Tooltip("действий за ход: атака, умение")]
    public int Actions;

    [Default(4)]
    [Min(0f)]
    [Max(100f)]
    [Tooltip("шагов по клеткам за ход")]
    public int Moves;

    internal int ActionsLeft, MovesLeft;

    internal static TurnUnit Read(ComponentReader c) => new()
    {
        Team = c.Text("Team", "Player"),
        Initiative = c.Float("Initiative", 10),
        Actions = (int)c.Float("Actions", 1),
        Moves = (int)c.Float("Moves", 4),
    };
}

/// <summary>
/// Пошаговая игра из кода и «Логики»: <c>Turns.IsTurnOf(self)</c>, <c>Turns.End()</c>, <c>Turns.Spend(self)</c>.
/// Нет TurnManager на сцене — ходят все и всегда, End ничего не делает.
/// </summary>
public static class Turns
{
    private static bool Manager(out TurnManager manager)
    {
        manager = default;
        if (World.Current is not { } world) return false;
        foreach (var e in world.Store.Query<TurnManager>().Entities)
        {
            manager = e.GetComponent<TurnManager>();
            return true;
        }
        return false;
    }

    /// <summary>Чья команда ходит.</summary>
    public static string Team => Manager(out var m) && m.Teams is { Length: > 0 } t ? t[Math.Clamp(m.Team, 0, t.Length - 1)] : "";

    /// <summary>Какой по счёту круг (с 1).</summary>
    public static int Round => Manager(out var m) ? m.Round : 0;

    /// <summary>Кто ходит при порядке по инициативе; при порядке по командам — пусто.</summary>
    public static ObjectLink Active => Manager(out var m) ? m.Active : default;

    /// <summary>Сейчас ли его ход.</summary>
    public static bool IsTurnOf(ObjectLink unit)
    {
        if (!Manager(out var m)) return true;
        if (m.Order == TurnOrder.Initiative) return m.Active.Exists && m.Active.Entity == unit.Entity;
        return unit.Has<TurnUnit>() && unit.Get<TurnUnit>().Team == Team;
    }

    /// <summary>Закончить ход: следующая команда или следующий по инициативе. Сработает в конце кадра.</summary>
    public static void End() => World.Current?.Later(static () =>
    {
        if (World.Current is not { } world) return;
        foreach (var e in world.Store.Query<TurnManager>().Entities)
            e.GetComponent<TurnManager>().EndAsked = true;
    });

    public static int ActionsLeft(ObjectLink unit) => unit.Has<TurnUnit>() ? unit.Get<TurnUnit>().ActionsLeft : 0;

    public static int MovesLeft(ObjectLink unit) => unit.Has<TurnUnit>() ? unit.Get<TurnUnit>().MovesLeft : 0;

    /// <summary>Потратить действия, если хватает и сейчас его ход: true — потрачено (атаковать можно), false — нельзя.</summary>
    public static bool Spend(ObjectLink unit, int actions = 1) => Take(unit, actions, moves: false);

    /// <summary>Потратить шаги (обычно — длину пути).</summary>
    public static bool SpendMoves(ObjectLink unit, int moves) => Take(unit, moves, moves: true);

    private static bool Take(ObjectLink unit, int count, bool moves)
    {
        if (!unit.Has<TurnUnit>() || !IsTurnOf(unit)) return false;
        var u = unit.Get<TurnUnit>();
        ref int left = ref moves ? ref u.MovesLeft : ref u.ActionsLeft;
        if (left < count) return false;
        left -= count;
        unit.Set(u);
        return true;
    }
}
