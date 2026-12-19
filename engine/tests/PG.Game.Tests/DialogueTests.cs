using System.Text.Json;
using Xunit;

namespace PG.Game.Tests;

/// <summary>Шаг 3 плана графов: разговор по графу «Диалог» — реплики, выбор, флаги сюжета, события.</summary>
public class DialogueTests
{
    private const string File = """
        {"format": 1, "kind": "DialogueGraph", "nodes": {
          "start": {"type": "Start", "x": 0, "y": 0},
          "hello": {"type": "Line", "x": 200, "y": 0, "values": {"Speaker": "Твайлайт", "Text": "Пойдёшь со мной?"}},
          "choice": {"type": "Choice", "x": 400, "y": 0},
          "yes": {"type": "Answer", "x": 600, "y": 0, "values": {"Text": "Да"}},
          "maybe": {"type": "Answer", "x": 600, "y": 50, "values": {"Text": "Может быть"}},
          "secret": {"type": "Answer", "x": 600, "y": 100, "values": {"Text": "Я знаю пароль", "OnlyIf": "ТестПароль"}},
          "agree": {"type": "SetFlag", "x": 800, "y": 0, "values": {"Flag": "ТестСогласна"}},
          "glad": {"type": "Event", "x": 900, "y": 0, "values": {"Name": "Обрадовалась"}},
          "check": {"type": "Condition", "x": 1000, "y": 0, "values": {"Flag": "ТестСогласна"}},
          "thanks": {"type": "Line", "x": 1200, "y": 0, "values": {"Text": "Спасибо!"}},
          "sad": {"type": "Line", "x": 1200, "y": 100, "values": {"Text": "Жаль."}},
          "end": {"type": "End", "x": 1400, "y": 0},
          "w1": {"type": "link", "from": ["start", "Next"], "to": ["hello", "In"]},
          "w2": {"type": "link", "from": ["hello", "Next"], "to": ["choice", "In"]},
          "w3": {"type": "link", "from": ["choice", "Answers"], "to": ["secret", "In"]},
          "w4": {"type": "link", "from": ["choice", "Answers"], "to": ["maybe", "In"]},
          "w5": {"type": "link", "from": ["choice", "Answers"], "to": ["yes", "In"]},
          "w6": {"type": "link", "from": ["yes", "Next"], "to": ["agree", "In"]},
          "w7": {"type": "link", "from": ["agree", "Next"], "to": ["glad", "In"]},
          "w8": {"type": "link", "from": ["glad", "Next"], "to": ["check", "In"]},
          "w9": {"type": "link", "from": ["check", "Yes"], "to": ["thanks", "In"]},
          "w10": {"type": "link", "from": ["check", "No"], "to": ["sad", "In"]},
          "w11": {"type": "link", "from": ["maybe", "Next"], "to": ["check", "In"]},
          "w12": {"type": "link", "from": ["thanks", "Next"], "to": ["end", "In"]}
        }}
        """;

    private static DialogueGraph Read() => NodeGraph.Read<DialogueGraph>("Twilight.pgdialogue", JsonDocument.Parse(File).RootElement);

    [Fact]
    public void LinesChoicesFlagsAndEvents()
    {
        Story.Forget();
        var raised = new List<string>();
        var talk = new Conversation(Read(), "Пони", raised.Add);
        Assert.Equal(("Твайлайт", "Пойдёшь со мной?"), (talk.Speaker, talk.Text));
        talk.Continue();
        Assert.NotNull(talk.Choice);
        Assert.Equal(["Да", "Может быть"], talk.Answers.Select(Conversation.TextOf));      // сверху вниз; ответ без флага не показан
        talk.Choose(0);
        Assert.True(Story.Flag("ТестСогласна"));
        Assert.Equal(["Обрадовалась"], raised);
        Assert.Equal(("Пони", "Спасибо!"), (talk.Speaker, talk.Text));                  // без Speaker — имя собеседника
        talk.Continue();
        Assert.True(talk.Over);
    }

    [Fact]
    public void ConditionGoesByFlagAndHiddenAnswerAppears()
    {
        Story.Forget();
        Story.SetFlag("ТестПароль");
        var talk = new Conversation(Read(), "Пони", _ => { });
        talk.Continue();
        Assert.Equal(["Да", "Может быть", "Я знаю пароль"], talk.Answers.Select(Conversation.TextOf));
        talk.Choose(1);                                                                    // «Может быть»: флаг не ставили
        Assert.Equal("Жаль.", talk.Text);
        talk.Continue();
        Assert.True(talk.Over);                                                            // провода дальше нет — конец
        talk.Choose(0);                                                                    // после конца ничего не ломает
        Assert.True(talk.Over);
    }
}
