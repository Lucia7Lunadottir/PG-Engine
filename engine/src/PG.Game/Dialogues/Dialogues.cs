using Friflo.Engine.ECS;
using PG.Core;

namespace PG;

/// <summary>
/// Разговоры из кода: <c>Dialogues.Start(npc)</c> — заговорить с объектом (его Talk), <c>Dialogues.IsOpen</c> —
/// идёт ли разговор, <c>Dialogues.Current</c> — где он сейчас. Одновременно идёт один разговор.
/// </summary>
public static class Dialogues
{
    /// <summary>Идущий разговор; null — никто не разговаривает.</summary>
    public static Conversation? Current { get; private set; }

    /// <summary>С кем разговор.</summary>
    public static ObjectLink With { get; private set; }

    public static bool IsOpen => Current is not null;

    /// <summary>Разговор начался.</summary>
    public static event Action<ObjectLink>? Started;

    /// <summary>Разговор кончился.</summary>
    public static event Action<ObjectLink>? Ended;

    /// <summary>В разговоре сработал узел «Событие»: с кем и имя события.</summary>
    public static event Action<ObjectLink, string>? EventRaised;

    /// <summary>Заговорить с объектом: его Talk и его диалог. Уже идёт разговор или диалога нет — ничего.</summary>
    public static bool Start(ObjectLink who)
    {
        if (IsOpen || !who.Has<Talk>()) return false;
        var talk = who.Get<Talk>();
        if (!talk.Dialogue.Exists) return false;
        return Begin(talk.Dialogue.Value, who);
    }

    /// <summary>Начать диалог без собеседника (сюжетная сцена, записка).</summary>
    public static bool Start(GraphLink<DialogueGraph> dialogue) => !IsOpen && dialogue.Exists && Begin(dialogue.Value, default);

    /// <summary>Закончить идущий разговор.</summary>
    public static void Stop()
    {
        if (Current is null) return;
        Current.Stop();
        Finish();
    }

    /// <summary>Реплику прочитали.</summary>
    public static void Continue() => After(conversation => conversation.Continue());

    /// <summary>Выбрали ответ: его номер сверху вниз.</summary>
    public static void Choose(int index) => After(conversation => conversation.Choose(index));

    private static bool Begin(DialogueGraph graph, ObjectLink who)
    {
        With = who;
        Current = new Conversation(graph, who.Name, name => Raise(who, name));
        if (Current.Over)                   // пустой диалог
        {
            Finish();
            return false;
        }
        Started?.Invoke(who);
        return true;
    }

    private static void After(Action<Conversation> step)
    {
        if (Current is not { } conversation) return;
        step(conversation);
        if (conversation.Over) Finish();
    }

    private static void Raise(ObjectLink who, string name)
    {
        if (who.Exists && World.Current is { } world)
        {
            world.CallAll(who.Entity, name);
            if (who.Has<Behaviour>()) who.Get<Behaviour>().Send(name);
        }
        EventRaised?.Invoke(who, name);
    }

    private static void Finish()
    {
        var who = With;
        Current = null;
        With = default;
        Ended?.Invoke(who);
    }

    /// <summary>Новый запуск игры или новая сцена: разговора нет.</summary>
    internal static void Forget()
    {
        Current = null;
        With = default;
    }
}

public static class DialogueComponents
{
    public static void AddTo(GameCode code)
    {
        code.AddGraphKind<DialogueGraph>();
        code.AddComponent(nameof(Talk), Talk.Read);
        code.AddComponent(nameof(DialogueBox), DialogueBox.Read);
        code.AddSystem<DialogueSystem>();
        code.AddCall(nameof(DialogueBox), "Continue", "", static (_, _) => Dialogues.Continue());
        code.AddCall(nameof(DialogueBox), "Stop", "", static (_, _) => Dialogues.Stop());
    }
}
