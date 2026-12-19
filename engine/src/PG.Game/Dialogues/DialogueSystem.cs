using Friflo.Engine.ECS;
using PG.Pages;
using PG.UI;

namespace PG;

/// <summary>
/// Ведёт разговоры: заговаривает, когда героиня рядом с <see cref="Talk"/> и нажала Interact; листает реплики
/// (Interact, Enter, пробел, A / ✕ или кнопка «Дальше» мышью); показывает разговор на странице <see cref="DialogueBox"/>.
/// Пока идёт разговор, курсор свободен. Пока открыта пауза — ждёт.
/// </summary>
public sealed class DialogueSystem : ISystem
{
    /// <summary>Элементы страницы окна диалога.</summary>
    public const string SpeakerId = "#dialogue-speaker", LineId = "#dialogue-line", AnswersId = "#dialogue-answers", NextId = "#dialogue-next";

    private static readonly string[] TalkControls = ["Key/E", "Pad/West"];
    private static readonly string[] NextControls = ["Key/Enter", "Key/Space", "Pad/South"];

    private World world = null!;
    private ArchetypeQuery<Talk> talkers = null!;
    private ArchetypeQuery<DialogueBox> boxes = null!;
    private bool waitRelease;               // после шага разговора — пока не отпустят кнопки: одно нажатие — один шаг
    private object? step;                   // где был разговор в прошлом кадре: сдвинулся без нас (щелчок по ответу) — ждать отпускания
    private object? shown;                  // что сейчас на странице: реплика или выбор
    private UiElement? shownIn;             // и в каком элементе: страницу открыли заново — показать заново
    private UiElement? nextButton;          // кнопка «Дальше», на которую уже подписались
    private float timeBefore = 1;
    private bool timeStopped;

    public string Name => nameof(DialogueSystem);

    public int Order => 895;                // после паузы: она открыта — разговор ждёт

    public void Start(World w)
    {
        world = w;
        talkers = w.Store.Query<Talk>();
        boxes = w.Store.Query<DialogueBox>();
        Story.Forget();
        Dialogues.Forget();
        waitRelease = true;
        step = null;
        shown = null;
        shownIn = null;
        nextButton = null;
        timeStopped = false;
    }

    public void Run()
    {
        if (PauseMenu.IsOpen) return;
        if (Now() != step) waitRelease = true;      // ответ выбрали щелчком или Enter на кнопке: та же Enter не листает дальше
        bool talk = Held(TalkControls, ActionOfNearest());
        bool next = talk || Held(NextControls, "");
        if (waitRelease)
        {
            waitRelease = talk || next;
            next = talk = false;
        }
        if (!Dialogues.IsOpen) StartNear(talk);
        else if (next && Dialogues.Current is { Line: not null })
        {
            Dialogues.Continue();
            waitRelease = true;
        }
        Show();
        step = Now();
    }

    private static object? Now() => Dialogues.Current is { } conversation ? (object?)conversation.Line ?? conversation.Choice : null;

    // --- заговорить ----------------------------------------------------------------------------------
    private void StartNear(bool pressed)
    {
        var nearest = default(Entity);
        float best = float.MaxValue;
        foreach (var entity in talkers.Entities)
        {
            if (!entity.Enabled) continue;
            ref var talk = ref entity.GetComponent<Talk>();
            if (!talk.Player.Exists || !talk.Dialogue.Exists) continue;
            float distance = System.Numerics.Vector3.Distance(new ObjectLink(entity).Position, talk.Player.Position);
            if (distance > talk.Distance) continue;
            if (talk.StartsItself && !talk.Spoke)
            {
                talk.Spoke = true;
                Begin(entity);
                return;
            }
            if (distance < best)
            {
                best = distance;
                nearest = entity;
            }
        }
        if (pressed && !nearest.IsNull) Begin(nearest);
    }

    private void Begin(Entity entity)
    {
        if (Dialogues.Start(new ObjectLink(entity))) waitRelease = true;
    }

    /// <summary>Действие Interact того, с кем можно заговорить (у всех оно обычно одно).</summary>
    private string ActionOfNearest()
    {
        foreach (var entity in talkers.Entities)
            if (entity.Enabled)
                return entity.GetComponent<Talk>().Action;
        return "";
    }

    private bool Held(string[] controls, string action)
    {
        if (action.Length > 0 && world.Input.Has(action)) return world.Input.Button(action).Held;
        foreach (var control in controls)
            if (world.Input.Now.Value(control) >= .5f) return true;
        return false;
    }

    // --- показать ------------------------------------------------------------------------------------
    private void Show()
    {
        var conversation = Dialogues.Current;
        var box = Box();
        if (box.IsNull)
        {
            shown = null;
            return;
        }
        var settings = box.GetComponent<DialogueBox>();
        StopTime(conversation is not null && settings.StopTime);
        settings.Page.SetActive(conversation is not null);
        if (conversation is null)
        {
            if (shown is not null) Ui.CursorFree = false;           // разговор кончился: курсор снова у героини
            shown = null;
            shownIn = null;
            return;
        }
        var lineElement = Ui.Find(LineId);
        object now = (object?)conversation.Line ?? conversation.Choice!;
        if (now == shown && lineElement == shownIn) return;      // на странице уже то, что надо
        shown = now;
        shownIn = lineElement;
        Fill(conversation);
    }

    private static void Fill(Conversation conversation)
    {
        bool choosing = conversation.Choice is not null;
        if (!choosing) Ui.SetText(SpeakerId, conversation.Speaker);
        if (!choosing) Ui.SetText(LineId, conversation.Text);
        Ui.Show(NextId, !choosing);
        Ui.CursorFree = true;                       // «Дальше» и ответы — мышью, ответы ещё и стрелками
        if (Ui.Find(AnswersId) is not { } list) return;
        list.Clear();
        for (int index = 0; index < conversation.Answers.Count; index++)
            list.Add(AnswerButton(conversation.Answers[index], index));
    }

    private static UiElement AnswerButton(DialogueGraph.Answer answer, int index)
    {
        var button = new UiElement("button") { Text = Conversation.TextOf(answer) };
        button.SetClass("answer", true);
        if (index == 0) button.Set("autofocus", "");
        button.Clicked += () => Dialogues.Choose(index);
        return button;
    }

    private Entity Box()
    {
        foreach (var entity in boxes.Entities)
            if (entity.Enabled)
            {
                ListenToNext();
                return entity;
            }
        return default;
    }

    /// <summary>Кнопка «Дальше» на странице: щелчок мышью — следующая реплика.</summary>
    private void ListenToNext()
    {
        if (Ui.Find(NextId) is not { } button || button == nextButton) return;
        nextButton = button;
        button.Clicked += () =>
        {
            Dialogues.Continue();
            waitRelease = true;
        };
    }

    private void StopTime(bool stop)
    {
        if (stop == timeStopped) return;
        timeStopped = stop;
        if (stop)
        {
            timeBefore = Time.Scale > 0 ? Time.Scale : 1;
            Time.Scale = 0;
        }
        else Time.Scale = timeBefore;
    }
}
