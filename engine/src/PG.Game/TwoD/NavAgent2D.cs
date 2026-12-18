using System.Numerics;
using PG.Core;

namespace PG;

/// <summary>
/// Враг или спутник 2D, который сам находит дорогу. Ставится на готового героя 2D: с PlatformerMovement2D он ходит
/// как в игре сбоку (бег, прыжки по дуге, спрыгивает с краёв), с TopDownMovement2D — как в игре с видом сверху (обходит
/// стены и других). Скорость и прыжок берёт у героя. Без кода: выбери, за кем идти (Follow).
/// Из кода: <c>ref NavAgent2D agent</c>, затем <c>agent.SetDestination(место)</c>.
/// </summary>
[AddComponentMenu("2d")]
[RequireComponent("Rigidbody2D")]
public struct NavAgent2D : IComponent
{
    /// <summary>Остановиться, не доходя столько метров.</summary>
    [Default(0.5f)]
    [Min(0f)]
    public float StoppingDistance;

    /// <summary>За кем идти.</summary>
    public ObjectLink Follow;

    /// <summary>Follow дальше этого — не идёт. 0 — видит всегда.</summary>
    [Min(0f)]
    public float FollowRange;

    /// <summary>Вид сверху: расходиться с другими агентами и NavObstacle.</summary>
    [Default(true)]
    public bool Avoid;

    /// <summary>Рисовать путь в окне игры: ходьба — зелёным, прыжок — жёлтым, падение — синим.</summary>
    public bool ShowPath;

    // --- что происходит сейчас -------------------------------------------------------------------

    /// <summary>Идёт: путь есть и ещё не пройден.</summary>
    [HideInInspector]
    public bool HasPath;

    /// <summary>До места дойти нельзя, идёт как можно ближе.</summary>
    [HideInInspector]
    public bool Partial;

    /// <summary>Сколько метров осталось по пути.</summary>
    [HideInInspector]
    public float RemainingDistance;

    /// <summary>Замер: путь помнит, но не идёт.</summary>
    [HideInInspector]
    public bool IsStopped;

    [HideInInspector]
    public Vector3 Destination;

    /// <summary>Куда его ведёт навигация: так же, как игрок стиком (−1…1).</summary>
    [HideInInspector]
    public Vector2 Move;

    /// <summary>Навигация держит «прыжок».</summary>
    [HideInInspector]
    public bool Jump;

    [HideInInspector]
    public bool JumpWasHeld;

    [HideInInspector]
    public bool Asked;

    [HideInInspector]
    public bool HasGoal;

    /// <summary>Дошёл. Или стоит и никуда не собирался.</summary>
    public readonly bool Arrived => !HasPath && !Asked;

    /// <summary>Идти сюда. Можно звать каждый кадр: путь пересчитается, только если место заметно изменилось.</summary>
    public void SetDestination(Vector3 to)
    {
        if (HasGoal && Vector3.DistanceSquared(to, Destination) < .04f) return;
        (Destination, HasGoal, Asked) = (to, true, true);
    }

    /// <summary>Больше никуда не идти.</summary>
    public void ResetPath() => (HasGoal, Asked, HasPath, Move, Jump) = (false, false, false, Vector2.Zero, false);

    /// <summary>Кнопка прыжка для героя: нажата, держится, отпущена — как у игрока.</summary>
    internal ButtonControl JumpButton()
    {
        var button = new ButtonControl { Held = Jump, Pressed = Jump && !JumpWasHeld, Released = !Jump && JumpWasHeld };
        JumpWasHeld = Jump;
        return button;
    }

    internal void Read(ComponentReader values)
    {
        StoppingDistance = Math.Max(0, values.Float("StoppingDistance", .5f));
        Follow = new ObjectLink(values.Text("Follow", ""));
        FollowRange = values.Float("FollowRange", 0);
        Avoid = values.Bool("Avoid", true);
        ShowPath = values.Bool("ShowPath", false);
    }
}

/// <summary>Проходимые места 2D-мира. Мир о том, как они посчитаны, ничего не знает.</summary>
public interface INavigation2D
{
    bool Ready { get; }

    Vector3? Nearest(Vector3 at, float radius, float reach);

    bool Path(Vector3 from, Vector3 to, float radius, List<Vector3> into);

    Vector3? Random(Vector3 center, float radius, float agentRadius);
}

/// <summary>2D-навигация из кода (вид сверху): путь, ближайшее свободное место, случайное место.</summary>
public static class Nav2D
{
    private static INavigation2D? Now => World.Current?.Navigation2D;

    /// <summary>Карта готова. Считается в фоне, когда в сцене появился NavAgent2D.</summary>
    public static bool Ready => Now?.Ready ?? false;

    /// <summary>Ближайшее место, где пройдёт тело радиусом radius. null — рядом такого нет.</summary>
    public static Vector3? Nearest(Vector3 at, float radius = .4f, float reach = 2) => Now?.Nearest(at, radius, reach);

    /// <summary>Путь точками в обход стен. false — дойти нельзя; тогда в into путь до самого близкого места.</summary>
    public static bool Path(Vector3 from, Vector3 to, List<Vector3> into, float radius = .4f)
    {
        into.Clear();
        return Now?.Path(from, to, radius, into) ?? false;
    }

    /// <summary>Случайное место, куда отсюда можно дойти: для прогулок.</summary>
    public static Vector3? Random(Vector3 center, float radius, float agentRadius = .4f) => Now?.Random(center, radius, agentRadius);
}

public static class NavAgent2DComponents
{
    public static void AddTo(GameCode code)
    {
        code.Add(new GameComponent(nameof(NavAgent2D), typeof(NavAgent2D), (entity, values) =>
        {
            var agent = entity.HasComponent<NavAgent2D>() ? entity.GetComponent<NavAgent2D>() : default;     // поправили поле — путь не сбивается
            agent.Read(values);
            entity.AddComponent(agent);
        }, entity => entity.RemoveComponent<NavAgent2D>()));
        code.AddCall(nameof(NavAgent2D), "ResetPath", "", (entity, _) =>
        {
            if (entity.HasComponent<NavAgent2D>()) entity.GetComponent<NavAgent2D>().ResetPath();
        });
    }
}
