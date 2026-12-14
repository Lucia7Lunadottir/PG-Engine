using System.Text.Json;
using System.Text.Json.Nodes;
using PG.Editor.Inspector;
using PG.UIElements;

namespace PG.Editor.Timeline;

/// <summary>
/// «Свойства» выбранного в окне Timeline: клипа, ключа, сигнала или самой дорожки (если выбрана её шапка).
/// Поля строят те же строители, что в «Свойствах» объекта (<see cref="FieldMakers"/>); какие поля — <see cref="ClipFields"/>.
/// Правка поля — один шаг отмены; ползунок, который тянут, — тоже один на всё движение.
/// </summary>
public sealed class ClipForm : ScrollView
{
    private readonly Func<TimelineDocument> document;
    private readonly Action changed;
    private (int Track, int Item) shown = (-2, -2);
    private string shape = "";

    /// <param name="document">Открытый Timeline (после отмены это другой объект — поэтому функция).</param>
    /// <param name="changed">Поле поправили: окну — записать файл и перерисовать ленту.</param>
    public ClipForm(Func<TimelineDocument> document, Action changed)
    {
        (this.document, this.changed) = (document, changed);
        AddToClassList("tl-form");
    }

    /// <summary>Показать поля выбранного. Форма строится заново, только если выбрали другое или поменялось, какие поля видны.</summary>
    public void Show(int track, int item)
    {
        var doc = document();
        string now = Shape(doc, track, item);
        if ((track, item) == shown && now == shape) return;
        if (handles is { } held && held != (track, item))     // ушли с клипа, чей конец правили ручками
        {
            handles = null;
            TweenHandles?.Invoke(held.Track, held.Item, false);
        }
        (shown, shape) = ((track, item), now);
        Clear();
        if (Target(doc, track, item) is not { } target)
        {
            if (HasFile()) Add(new TimelineSettings(document, changed));       // ничего не выбрано — настройки самого Timeline
            Add(new HelpBox(EditorWords.Of("timeline.hint"), HelpBoxMessageType.Info));
            return;
        }
        var data = doc.Track(track);
        var fields = Fields(data, target);
        var owner = new SceneObject(data["target"]?.GetValue<string>() ?? "");       // выбор клипа и костей — по модели объекта дорожки
        foreach (var field in fields)
        {
            if (!field.Visible(name => Value(target, fields, name))) continue;
            Add(FieldMakers.For(field.Kind).Make(field, Slot(owner, track, item, field, fields)));
        }
        bool tweenClip = TimelineDocument.KindOf(data) == "Tween" && !ReferenceEquals(target, data);
        if (tweenClip) Add(HandlesToggle(track, item));
    }

    /// <summary>Открыт ли файл: у пустого окна настроек Timeline нет. Ставит окно.</summary>
    public Func<bool> HasFile { get; init; } = () => true;

    /// <summary>Просить ручки «Сцены» править конец клипа Tween: дорожка, клип, включить ли. Ставит окно.</summary>
    public Action<int, int, bool>? TweenHandles { get; init; }

    private (int Track, int Item)? handles;

    /// <summary>Галочка «Конец — ручками в „Сцене“»; выбрали другой клип — ручки снова двигают объекты.</summary>
    private Toggle HandlesToggle(int track, int item)
    {
        var toggle = new Toggle(EditorWords.Of("timeline.tween_handles"))
        {
            value = handles == (track, item),
            tooltip = EditorWords.Of("timeline.tween_handles_tip"),
        };
        toggle.RegisterValueChangedCallback(e =>
        {
            handles = e.newValue ? (track, item) : null;
            TweenHandles?.Invoke(track, item, e.newValue);
        });
        return toggle;
    }

    /// <summary>Выбранная запись: клип, ключ, сигнал или сама дорожка; null — ничего не выбрано.</summary>
    private static JsonNode? Target(TimelineDocument doc, int track, int item)
    {
        if (track < 0 || track >= doc.Tracks.Count) return null;
        var spots = TimelineDocument.Spots(doc.Track(track));
        return item >= 0 && item < spots.Count ? spots[item] : doc.Track(track);
    }

    private static IReadOnlyList<SchemaField> Fields(JsonObject track, JsonNode target) =>
        ReferenceEquals(target, track) ? ClipFields.OfTrack(TimelineDocument.KindOf(track)) : ClipFields.Of(TimelineDocument.KindOf(track));

    /// <summary>От чего зависит состав формы: что выбрано и какие галочки «показывать, когда» стоят.</summary>
    private string Shape(TimelineDocument doc, int track, int item)
    {
        if (Target(doc, track, item) is not { } target) return TimelineSettings.Shape(doc, HasFile());
        var fields = Fields(doc.Track(track), target);
        var switches = fields.Where(f => f.Kind == "bool").Select(f => $"{f.Name}={Value(target, fields, f.Name)?.GetRawText()}");
        return $"{TimelineDocument.KindOf(doc.Track(track))}|{string.Join(',', switches)}";
    }

    /// <summary>Значение поля записи — или значение по умолчанию, если в записи его нет.</summary>
    private static JsonElement? Value(JsonNode target, IReadOnlyList<SchemaField> fields, string name)
    {
        if (ClipFields.Get(target, name) is { } node) return JsonSerializer.SerializeToElement(node);
        return fields.FirstOrDefault(f => f.Name == name)?.Default;
    }

    /// <summary>Ячейка «поле выбранного»: читает из записи, пишет в неё с шагом отмены.</summary>
    private FieldSlot Slot(SceneObject owner, int track, int item, SchemaField field, IReadOnlyList<SchemaField> fields)
    {
        JsonElement Read() => Target(document(), track, item) is { } target ? Value(target, fields, field.Name) ?? field.Default : field.Default;
        void Write(object? value, bool again)
        {
            var doc = document();
            if (Target(doc, track, item) is not { } target) return;
            string key = EditMerge.Key($"timeline/{track}/{item}/{field.Name}");
            if (!again || key != lastKey) doc.Remember();           // тянут ползунок — один шаг отмены на всё движение
            lastKey = key;
            ClipFields.Put(target, field.Name, JsonSerializer.SerializeToNode(Bridge.Plain(value ?? "")), fields);
            changed();
        }
        return new FieldSlot(owner, "Timeline", field.Name, Read, value => Write(value, again: false))
        {
            Continue = value => Write(value, again: true),
            Section = "timeline",
        };
    }

    private string lastKey = "";
}
