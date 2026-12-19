using PG.Core;

namespace PG;

/// <summary>
/// С объектом можно поговорить: подойди к нему (не дальше Distance) и нажми действие Interact из «Управления»
/// (нет такого действия — E на клавиатуре, X / □ на геймпаде). Разговор — граф Dialogue. Показывает его окно диалога
/// («＋ → Интерфейс → Окно диалога»). Из кода: <c>Dialogues.Start(npc)</c>. Справка — docs/DIALOGUES.md.
/// </summary>
[AddComponentMenu("hero")]
public struct Talk : IComponent
{
    /// <summary>Файл диалога.</summary>
    public GraphLink<DialogueGraph> Dialogue;

    /// <summary>Героиня: кто подходит и заговаривает.</summary>
    public ObjectLink Player;

    /// <summary>С какого расстояния можно заговорить, м.</summary>
    [Min(0f)]
    [Max(100f)]
    [Default(2.5f)]
    public float Distance;

    /// <summary>Заговорить самой, когда героиня подошла (один раз за игру), без кнопки.</summary>
    public bool StartsItself;

    /// <summary>Действие «Управления», которым заговаривают.</summary>
    [Default("Interact")]
    public string Action;

    internal bool Spoke;            // StartsItself: уже заговаривала

    internal static Talk Read(ComponentReader c) => new()
    {
        Dialogue = new GraphLink<DialogueGraph>(c.Text("Dialogue", "")),
        Player = new ObjectLink(c.Text("Player", "")),
        Distance = Math.Max(0, c.Float("Distance", 2.5f)),
        StartsItself = c.Bool("StartsItself", false),
        Action = c.Text("Action", "Interact"),
    };
}

/// <summary>
/// Окно диалога: Page — страница с элементами #speaker (кто говорит), #line (реплика), #answers (сюда встают
/// кнопки ответов), #next (кнопка «Дальше»). Пока идёт разговор, страница включена. Готовое окно —
/// «＋ → Интерфейс → Окно диалога». Компонент кладут не на саму страницу, а на объект рядом: выключенный объект кода не слушает.
/// </summary>
[AddComponentMenu("interface")]
public struct DialogueBox : IComponent
{
    /// <summary>Страница окна диалога (выключенный объект с UiDocument).</summary>
    public ObjectLink Page;

    /// <summary>Остановить время игры, пока идёт разговор.</summary>
    public bool StopTime;

    internal static DialogueBox Read(ComponentReader c) => new()
    {
        Page = new ObjectLink(c.Text("Page", "")),
        StopTime = c.Bool("StopTime", false),
    };
}
