using System.Globalization;
using PG.UIElements;

namespace PG.Editor.Timeline;

/// <summary>
/// Настройки самого Timeline — справа от ленты, когда не выбран ни клип, ни дорожка. Сейчас это конец Timeline:
/// <b>Duration Mode</b> — «Based On Clips» (кончается с последним клипом) или «Fixed Length» (длится столько, сколько
/// написано в <b>Duration</b>; клип, который выходит за конец, игра обрежет). Правка — один шаг отмены.
/// </summary>
public sealed class TimelineSettings : VisualElement
{
    public const string BasedOnClips = "Based On Clips";
    public const string Fixed = "Fixed Length";

    private readonly Func<TimelineDocument> document;
    private readonly Action changed;

    /// <param name="document">Открытый Timeline (после отмены это другой объект — поэтому функция).</param>
    /// <param name="changed">Настройку поправили: окну — записать файл и перерисовать ленту.</param>
    public TimelineSettings(Func<TimelineDocument> document, Action changed)
    {
        (this.document, this.changed) = (document, changed);
        style.flexDirection = FlexDirection.Column;
        AddToClassList("tl-settings");
        var doc = document();
        Mode = new DropdownField("Duration Mode", [BasedOnClips, Fixed], doc.FixedLength ? 1 : 0);
        Mode.RegisterValueChangedCallback(e => Set(e.newValue == Fixed, document().Length));
        Duration = new FloatField("Duration") { value = (float)doc.Length };
        Duration.SetEnabled(doc.FixedLength);                   // по клипам — число только показано
        // длину принимаем, когда её допечатали (Enter или щелчок мимо), а не на каждую цифру: иначе «12» успело бы стать «1»
        Duration.RegisterCallback<FocusOutEvent>(e =>
        {
            if (!e.cancelled) Set(true, Duration.value);
        });
        Add(Mode);
        Add(Duration);
    }

    public DropdownField Mode { get; }

    public FloatField Duration { get; }

    private void Set(bool fixedLength, double seconds)
    {
        var doc = document();
        if (doc.FixedLength == fixedLength && (!fixedLength || Math.Abs(doc.Length - seconds) < 1e-6)) return;
        doc.Remember();
        doc.SetLength(fixedLength, seconds);
        changed();
    }

    /// <summary>От чего зависит вид настроек: открыт ли файл, какой режим и какая длина. Сменилось — форма строится заново.</summary>
    public static string Shape(TimelineDocument doc, bool hasFile) =>
        hasFile ? FormattableString.Invariant($"timeline|{doc.FixedLength}|{doc.Length.ToString("0.###", CultureInfo.InvariantCulture)}") : "";
}
