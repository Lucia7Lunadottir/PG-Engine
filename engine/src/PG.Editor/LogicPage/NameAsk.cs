using PG.UIElements;

namespace PG.Editor.LogicPage;

/// <summary>
/// Вопрос об имени прямо в окне: подпись и поле. Спрятан, пока не спросили (<see cref="Ask"/>).
/// Enter или щелчок мимо — ответ принят, Escape или пустое поле — передумали.
/// </summary>
public sealed class NameAsk : VisualElement
{
    private readonly Label question = new();
    private readonly TextField box = new();
    private Action<string>? then;

    public NameAsk()
    {
        AddToClassList("lg-ask");
        question.AddToClassList("lg-question");
        box.RegisterCallback<FocusOutEvent>(e => Answered(!e.cancelled));
        Add(question);
        Add(box);
        style.display = DisplayStyle.None;
    }

    /// <summary>Поле, в котором печатают имя.</summary>
    public TextField Field => box;

    /// <summary>Сейчас спрашивают.</summary>
    public bool Asking => then is not null;

    /// <summary>Спросить имя. start — что уже стоит в поле; answered получит имя без пробелов по краям.</summary>
    public void Ask(string text, string start, Action<string> answered)
    {
        then = answered;
        question.text = text;
        box.SetValueWithoutNotify(start);
        style.display = DisplayStyle.Flex;
        box.Focus();
    }

    private void Answered(bool accept)
    {
        if (then is null) return;
        var answered = then;
        then = null;
        string name = box.value.Trim();
        style.display = DisplayStyle.None;
        if (accept && name.Length > 0) answered(name);
    }
}
