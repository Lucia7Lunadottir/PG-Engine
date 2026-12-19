namespace PG;

/// <summary>
/// Идущий разговор: где он сейчас в графе «Диалог». Сам проходит узлы, которые игроку не показывают (флаги, условия,
/// события, переход в другой диалог), и останавливается на реплике или выборе. Дальше — <see cref="Continue"/>
/// (реплику прочитали) или <see cref="Choose"/> (выбрали ответ). Показывает его окно диалога (<see cref="DialogueBox"/>).
/// </summary>
public sealed class Conversation
{
    private const int MostSteps = 1000;         // столько узлов подряд без реплики — граф ходит по кругу, разговор кончается

    private readonly Action<string> raise;
    private readonly List<DialogueGraph.Answer> answers = [];

    /// <param name="graph">Диалог.</param>
    /// <param name="who">Собеседник: его имя — у реплик без имени говорящего.</param>
    /// <param name="raise">Что делать с узлом «Событие»: имя события.</param>
    public Conversation(DialogueGraph graph, string who, Action<string> raise)
    {
        Who = who;
        this.raise = raise;
        Go(Beginning(graph));
    }

    /// <summary>Имя собеседника.</summary>
    public string Who { get; }

    /// <summary>Реплика, которую сейчас показывают; null — сейчас выбор или разговор кончился.</summary>
    public DialogueGraph.Line? Line { get; private set; }

    /// <summary>Выбор, который сейчас показывают; null — сейчас реплика или разговор кончился.</summary>
    public DialogueGraph.Choice? Choice { get; private set; }

    /// <summary>Ответы выбора, которые можно выбрать (с флагами из OnlyIf), сверху вниз.</summary>
    public IReadOnlyList<DialogueGraph.Answer> Answers => answers;

    /// <summary>Разговор кончился.</summary>
    public bool Over => Line is null && Choice is null;

    /// <summary>Кто говорит реплику: её Speaker или имя собеседника.</summary>
    public string Speaker => Line is { Speaker.Length: > 0 } line ? line.Speaker : Who;

    /// <summary>Текст реплики на языке игры.</summary>
    public string Text => Line is { } line ? Localization.Get(line.Text) : "";

    /// <summary>Текст ответа на языке игры.</summary>
    public static string TextOf(DialogueGraph.Answer answer) => Localization.Get(answer.Text);

    /// <summary>Реплику прочитали: дальше по её проводу.</summary>
    public void Continue()
    {
        if (Line is not { } line) return;
        Go(line.Follow(nameof(DialogueGraph.Line.Next)));
    }

    /// <summary>Выбрали ответ (номер в <see cref="Answers"/>): дальше по его проводу.</summary>
    public void Choose(int index)
    {
        if (Choice is null || index < 0 || index >= answers.Count) return;
        Go(answers[index].Follow(nameof(DialogueGraph.Answer.Next)));
    }

    /// <summary>Закончить разговор сразу.</summary>
    public void Stop() => Show(null, null);

    private static GraphNode? Beginning(DialogueGraph graph)
    {
        if (graph.First<DialogueGraph.Start>() is { } start)
            return start.Follow(nameof(DialogueGraph.Start.Next));
        return graph.First<DialogueGraph.Line>();
    }

    /// <summary>Идти по узлам, пока не встретится то, что показывают игроку.</summary>
    private void Go(GraphNode? node)
    {
        for (int step = 0; step < MostSteps && node is not null; step++)
        {
            switch (node)
            {
                case DialogueGraph.Line line:
                    Show(line, null);
                    return;
                case DialogueGraph.Choice choice:
                    Offer(choice);
                    return;
                case DialogueGraph.Condition condition:
                    string branch = Story.Flag(condition.Flag) ? nameof(DialogueGraph.Condition.Yes) : nameof(DialogueGraph.Condition.No);
                    node = condition.Follow(branch);
                    break;
                case DialogueGraph.SetFlag set:
                    Story.SetFlag(set.Flag, set.Value);
                    node = set.Follow(nameof(DialogueGraph.SetFlag.Next));
                    break;
                case DialogueGraph.Event happened:
                    if (happened.Name.Length > 0) raise(happened.Name);
                    node = happened.Follow(nameof(DialogueGraph.Event.Next));
                    break;
                case DialogueGraph.Jump jump:
                    node = Beginning(jump.Dialogue.Value);
                    break;
                case DialogueGraph.Start start:
                    node = start.Follow(nameof(DialogueGraph.Start.Next));
                    break;
                default:                                // «Конец» и всё незнакомое
                    node = null;
                    break;
            }
        }
        Show(null, null);
    }

    private void Offer(DialogueGraph.Choice choice)
    {
        var shown = choice.FollowAll(nameof(DialogueGraph.Choice.Answers))
                          .OfType<DialogueGraph.Answer>()
                          .Where(answer => Story.Flag(answer.OnlyIf))
                          .OrderBy(answer => answer.Place.Y)
                          .ThenBy(answer => answer.Place.X)
                          .ToList();
        if (shown.Count == 0)                           // выбирать не из чего — разговор кончился
        {
            Show(null, null);
            return;
        }
        Show(null, choice);
        answers.AddRange(shown);
    }

    private void Show(DialogueGraph.Line? line, DialogueGraph.Choice? choice)
    {
        Line = line;
        Choice = choice;
        answers.Clear();
    }
}
