using Friflo.Engine.ECS;
using PG.Core;

namespace PG.UI;

/// <summary>
/// Меню паузы: Page — страница или холст паузы (выключенный объект). Открывает и закрывает действие Pause из
/// «Управления» (в новом проекте — Esc и Start). Пока страница паузы открыта, Esc — её «Назад»: дай странице
/// событие Back с вызовом <c>PauseMenu.Resume</c>. Пока пауза открыта, время игры стоит (Time.Scale = 0) и курсор
/// свободен. Кнопкам — вызовы <c>PauseMenu.Resume</c>, <c>PauseMenu.Open</c>, <c>PauseMenu.Toggle</c>.
/// Из кода: <c>PauseMenu.IsOpen</c>. Компонент кладут не на саму страницу, а на объект рядом: выключенный объект
/// кода не слушает.
/// </summary>
[AddComponentMenu("interface")]
public struct PauseMenu : IComponent
{
    /// <summary>Что показать в паузе.</summary>
    public ObjectLink Page;

    /// <summary>Остановить время игры, пока пауза открыта.</summary>
    [Default(true)]
    public bool StopTime;

    internal static PauseMenu Read(ComponentReader c) => new()
    {
        Page = new ObjectLink(c.Text("Page", "")),
        StopTime = c.Bool("StopTime", true),
    };

    /// <summary>Открыта ли пауза сейчас.</summary>
    public static bool IsOpen { get; private set; }

    private static float timeBefore = 1;

    internal static void AddTo(GameCode code)
    {
        code.AddComponent(nameof(PauseMenu), Read);
        code.AddSystem<PauseMenuSystem>();
        code.AddCall(nameof(PauseMenu), "Open", "", static (entity, _) => Set(entity, true));
        code.AddCall(nameof(PauseMenu), "Resume", "", static (entity, _) => Set(entity, false));
        code.AddCall(nameof(PauseMenu), "Toggle", "", static (entity, _) => Set(entity, !IsOpen));
    }

    /// <summary>Открыть или закрыть паузу этого объекта.</summary>
    internal static void Set(Entity entity, bool open)
    {
        if (entity.IsNull || !entity.HasComponent<PauseMenu>() || open == IsOpen) return;
        var menu = entity.GetComponent<PauseMenu>();
        IsOpen = open;
        menu.Page.SetActive(open);
        Ui.CursorFree = open;
        if (!menu.StopTime) return;
        if (open)
        {
            timeBefore = Time.Scale > 0 ? Time.Scale : 1;
            Time.Scale = 0;
        }
        else Time.Scale = timeBefore;
    }

    /// <summary>Новая сцена или новый запуск: пауза закрыта, время идёт.</summary>
    internal static void Forget()
    {
        if (IsOpen) Time.Scale = timeBefore;
        IsOpen = false;
    }
}

/// <summary>
/// Слушает действие Pause и открывает или закрывает паузу первого включённого PauseMenu.
/// Действия Pause в «Управлении» нет — слушает Esc и Start сама.
/// </summary>
public sealed class PauseMenuSystem : ISystem
{
    private const string PauseAction = "Pause";
    private static readonly string[] UsualControls = ["Key/Escape", "Pad/Start"];
    private ArchetypeQuery<PauseMenu> menus = null!;
    private World world = null!;
    private bool wasDown;

    public string Name => nameof(PauseMenuSystem);

    public int Order => 890;          // до MenuCursorSystem

    private bool Pressed()
    {
        if (world.Input.Has(PauseAction)) return world.Input.Button(PauseAction).Pressed;
        bool down = UsualControls.Any(control => world.Input.Now.Value(control) >= .5f);
        bool pressed = down && !wasDown;
        wasDown = down;
        return pressed;
    }

    public void Start(World world)
    {
        this.world = world;
        wasDown = false;
        menus = world.Store.Query<PauseMenu>();
        PauseMenu.Forget();
    }

    public void Run()
    {
        if (!Pressed()) return;
        foreach (var entity in menus.Entities)
        {
            if (!entity.Enabled) continue;
            PauseMenu.Set(entity, !PauseMenu.IsOpen);
            return;
        }
    }
}
