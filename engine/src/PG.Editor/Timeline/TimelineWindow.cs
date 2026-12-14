using System.Globalization;
using System.Numerics;
using System.Text.Json;
using PG.Editor.Inspector;
using PG.UIElements;

namespace PG.Editor.Timeline;

/// <summary>
/// Окно Timeline на C#: полоска с кнопками и лента (<see cref="TimelineStrip"/>). Открытый файл — <see cref="TimelineDocument"/>,
/// правки — <see cref="TimelineEdits"/>; после каждой файл записан, а сцена показывает момент под бегунком.
/// <para>
/// Какой файл открыт, говорит редактор (команда timeline_shown): файл, открытый из «Проекта», или Timeline выделенного
/// объекта с Director. Предпросмотр в сцене — команда timeline_preview.
/// </para>
/// </summary>
public sealed class TimelineWindow : EditorWindow
{
    private readonly TimelineStrip strip = new();
    private readonly Label title = new();
    private readonly FloatField clock = new();
    private readonly ClipForm form;
    private readonly Button play = new();
    private readonly System.Diagnostics.Stopwatch since = new();
    private TimelineDocument doc = new();
    private string path = "";
    private PopupMenu? menu;
    private bool playing;

    public TimelineWindow()
    {
        form = new ClipForm(() => doc, Saved) { TweenHandles = TweenHandles, HasFile = () => path.Length > 0 };
    }

    /// <summary>«Свойства» выбранного клипа или дорожки — справа от ленты.</summary>
    public ClipForm Form => form;

    /// <summary>Идёт ли проигрывание (кнопка «играть», пробел).</summary>
    public bool Playing => playing;

    /// <summary>Открытый файл (пусто — ничего не открыто).</summary>
    public string Path => path;

    /// <summary>Открытый Timeline: для тестов и для будущих «Свойств» клипа.</summary>
    public TimelineDocument Document => doc;

    public TimelineStrip Strip => strip;

    /// <summary>Меню, которое сейчас показано (или показывалось последним).</summary>
    public PopupMenu? Menu => menu;

    public override void CreateGUI()
    {
        titleContent = "Timeline";
        EditorWords.Load(Words);
        var root = rootVisualElement;
        root.AddToClassList("tl-window");
        root.Add(Bar());
        var body = new VisualElement();             // лента и «Свойства» рядом, оба — на всю высоту окна
        body.style.flexDirection = FlexDirection.Row;
        body.style.alignItems = Align.Stretch;
        body.AddToClassList("tl-body");
        body.Add(strip);
        body.Add(form);
        root.Add(body);
        strip.NameOf = id => id.Length > 0 ? new SceneObject(id).Name : "";
        strip.Scrubbed += time => ShowTime(time);
        strip.Picked += (track, item) =>
        {
            strip.Chosen = (track, item);
            form.Show(track, item);
        };
        strip.AddWanted += AddItem;
        strip.RemoveWanted += Remove;
        strip.DragStarted += () => doc.Remember();          // всё перетаскивание — один шаг отмены
        strip.Placed += (track, item, start, length) => TimelineEdits.Place(doc, track, item, start, length);
        strip.Dropped += Saved;
        strip.FlagToggled += ToggleFlag;
        strip.MenuWanted += (track, item, time, at) => ShowMenu(TimelineMenus.For(this, track, item, time), at);
        strip.AddTrackWanted += at => ShowMenu(TimelineMenus.Tracks(this), at);
        strip.RegisterCallback<KeyDownEvent>(Keys);
        Follow();
    }

    public override void OnSelectionChange() => Follow();

    public override void OnHierarchyChange() => strip.Redraw();     // объект дорожки могли переименовать

    private static readonly string[] Words =
    [
        "timeline.add_clip", "timeline.add_clip_tip", "timeline.add_track", "timeline.add_clip_here", "timeline.duplicate", "timeline.split",
        "timeline.clear_blend", "timeline.delete_clip", "timeline.add_override", "timeline.mute", "timeline.unmute", "timeline.lock",
        "timeline.unlock", "timeline.duplicate_track", "timeline.track_up", "timeline.track_down", "timeline.delete_track", "timeline.none",
        "timeline.hint", "timeline.play", "timeline.stop", "timeline.settings", "timeline.settings_tip", "timeline.tween_handles", "timeline.tween_handles_tip",
        .. TimelineDocument.Kinds.Select(kind => $"timeline.track_{kind.ToLowerInvariant()}"),
    ];

    /// <summary>Полоска сверху: имя файла, секунда бегунка, «＋ Клип».</summary>
    private Row Bar()
    {
        var bar = new Row();
        bar.AddToClassList("tl-bar");
        title.AddToClassList("tl-title");
        clock.AddToClassList("tl-clock");
        clock.RegisterValueChangedCallback(e => ShowTime(e.newValue));
        var clip = new Button(() => AddItem(strip.Chosen.Track, strip.Time))
        {
            text = EditorWords.Of("timeline.add_clip"),
            tooltip = EditorWords.Of("timeline.add_clip_tip"),
        };
        play.clicked += TogglePlay;
        play.text = "▶";
        play.tooltip = EditorWords.Of("timeline.play");
        var stop = new Button(Stop) { text = "■", tooltip = EditorWords.Of("timeline.stop") };
        bar.Add(title);
        bar.Add(play);
        bar.Add(stop);
        bar.Add(clock);
        bar.Add(clip);
        // настройки самого Timeline (где он кончается): когда выбран клип или дорожка, справа — их поля, и вернуться было нечем (её 15.12)
        var settings = new Button(ShowSettings) { text = "⚙ " + EditorWords.Of("timeline.settings"), tooltip = EditorWords.Of("timeline.settings_tip") };
        bar.Add(settings);
        return bar;
    }

    /// <summary>Показать справа настройки самого Timeline: снять выбор с клипа и дорожки.</summary>
    public void ShowSettings()
    {
        strip.Chosen = (-1, -1);
        strip.Redraw();
        form.Show(-1, -1);
    }

    // --- какой файл открыт ---------------------------------------------------------------------------

    /// <summary>Спросить редактор, какой Timeline показывать, и открыть его, если это другой файл.</summary>
    private void Follow()
    {
        string wanted;
        try
        {
            var answer = ExtensionHost.Current.Bridge.Call("timeline_shown");
            wanted = answer.ValueKind == JsonValueKind.Object && answer.TryGetProperty("path", out var p) ? p.GetString() ?? "" : "";
        }
        catch (EditorException)
        {
            return;                                     // редактор без этой команды: остаёмся на том, что открыто
        }
        if (wanted != path) Open(wanted);
        else TakeOutsideEdits();
    }

    private string outsideKey = "";

    /// <summary>
    /// Открытый файл поправили не из этого окна — ручками конца Tween в «Сцене»: показать новое, прежнее оставить
    /// шагом отмены (один шаг на всё движение ручки).
    /// </summary>
    private void TakeOutsideEdits()
    {
        if (path.Length == 0 || !File.Exists(path)) return;
        string before = doc.Data.ToJsonString();
        string key = EditMerge.Key($"timeline/outside/{path}");
        doc.Reload(path, again: key == outsideKey);
        if (doc.Data.ToJsonString() == before) return;
        outsideKey = key;
        strip.Show(doc);
        form.Show(strip.Chosen.Track, strip.Chosen.Item);
    }

    /// <summary>Конец клипа Tween — ручками в «Сцене»: W — место, E — поворот, R — размер (false — ручки снова двигают объекты).</summary>
    public void TweenHandles(int track, int item, bool on)
    {
        try
        {
            ExtensionHost.Current.Bridge.Call("timeline_tween_end", new() { ["track"] = track, ["item"] = item, ["on"] = on });
        }
        catch (EditorException)
        {
        }
    }

    /// <summary>Открыть файл .pgtimeline (пусто — закрыть).</summary>
    public void Open(string file)
    {
        path = file;
        doc = file.Length > 0 ? TimelineDocument.Read(file) : new TimelineDocument();
        title.text = file.Length > 0 ? System.IO.Path.GetFileNameWithoutExtension(file) : EditorWords.Of("timeline.none");
        strip.Chosen = (-1, -1);
        strip.Show(doc);
        form.Show(-1, -1);
        Stop();
    }

    // --- проигрывание --------------------------------------------------------------------------------

    /// <summary>Играть или пауза (кнопка ▶, пробел). Сцена и окно Game показывают то же, что будет в игре.</summary>
    public void TogglePlay()
    {
        if (path.Length == 0) return;
        playing = !playing;
        play.text = playing ? "❚❚" : "▶";
        since.Restart();
        KeepUpdating(playing);
        Preview();
    }

    /// <summary>Стоп: бегунок в начало.</summary>
    public void Stop()
    {
        if (playing) KeepUpdating(false);
        playing = false;
        play.text = "▶";
        ShowTime(0);
    }

    /// <summary>Такт окна: пока играет, бегунок идёт по настоящим секундам; дошёл до конца — снова с начала.</summary>
    public override void Update()
    {
        if (!playing) return;
        double time = strip.Time + since.Elapsed.TotalSeconds;
        since.Restart();
        ShowTime(time > doc.Length ? 0 : time);
    }

    /// <summary>Правка сделана: записать файл, перерисовать ленту, показать момент в сцене.</summary>
    private void Saved()
    {
        if (path.Length > 0) doc.Write(path);
        strip.Show(doc);
        form.Show(strip.Chosen.Track, strip.Chosen.Item);
        Preview();
    }

    private void ShowTime(double time)
    {
        strip.ShowTime(time);
        clock.SetValueWithoutNotify((float)Math.Round(strip.Time, 3));
        Preview();
    }

    /// <summary>Сцена и окно Game показывают момент под бегунком.</summary>
    private void Preview()
    {
        if (path.Length == 0) return;
        try
        {
            ExtensionHost.Current.Bridge.Call("timeline_preview", new() { ["timeline"] = doc.Data.ToJsonString(), ["time"] = strip.Time, ["playing"] = playing });
        }
        catch (EditorException)
        {
        }
    }

    // --- действия: каждое — один шаг отмены -----------------------------------------------------------

    private bool Has(int track, int item = -1)
    {
        if (track < 0 || track >= doc.Tracks.Count) return false;
        if (doc.Track(track)["locked"]?.GetValue<bool>() == true) return false;
        return item < 0 || item < TimelineDocument.Spots(doc.Track(track)).Count;
    }

    private void Done((int Track, int Item) chosen)
    {
        strip.Chosen = chosen;
        Saved();
    }

    /// <summary>Новый клип, ключ или сигнал на дорожке в эту секунду.</summary>
    public void AddItem(int track, double time)
    {
        if (Has(track)) Done((track, TimelineEdits.AddItem(doc, track, time)));
    }

    /// <summary>Удалить клип (или дорожку, если item меньше нуля).</summary>
    public void Remove(int track, int item)
    {
        if (track < 0 || track >= doc.Tracks.Count) return;
        TimelineEdits.Remove(doc, track, item);
        Done((-1, -1));
    }

    public void Duplicate(int track, int item)
    {
        if (item >= 0 && Has(track, item)) Done((track, TimelineEdits.DuplicateItem(doc, track, item)));
    }

    /// <summary>Разрезать клип по бегунку.</summary>
    public void Split(int track, int item)
    {
        if (item < 0 || !Has(track, item)) return;
        int right = TimelineEdits.SplitItem(doc, track, item, strip.Time);
        if (right >= 0) Done((track, right));
    }

    /// <summary>Убрать у клипа свои blendIn и blendOut одним шагом отмены.</summary>
    public void ClearBlend(int track, int item)
    {
        doc.Remember();
        var clip = TimelineDocument.Spots(doc.Track(track))[item]!;
        clip["blendIn"] = 0.0;
        clip["blendOut"] = 0.0;
        Done((track, item));
    }

    /// <summary>Глаз (muted) или замок (locked) дорожки.</summary>
    public void ToggleFlag(int track, string name)
    {
        if (track < 0 || track >= doc.Tracks.Count) return;
        bool now = doc.Track(track)[name]?.GetValue<bool>() == true;
        TimelineEdits.SetTrack(doc, track, name, !now);
        Done(strip.Chosen);
    }

    /// <summary>Новая дорожка вида kind — для объекта, выделенного в сцене.</summary>
    public void AddTrack(string kind)
    {
        string target = Selection.Objects.Count > 0 ? Selection.Objects[^1].Id : "";
        Done((TimelineEdits.AddTrack(doc, kind, target), -1));
    }

    public void AddOverride(int track) => Done((TimelineEdits.AddOverride(doc, track), -1));

    public void DuplicateTrack(int track) => Done((TimelineEdits.DuplicateTrack(doc, track), -1));

    public void MoveTrack(int track, int step) => Done((TimelineEdits.MoveTrack(doc, track, step), -1));

    public void Undo()
    {
        if (doc.Undo()) Saved();
    }

    public void Redo()
    {
        if (doc.Redo()) Saved();
    }

    // --- меню и клавиши ------------------------------------------------------------------------------

    private void ShowMenu(PopupMenu built, Vector2 at)
    {
        menu?.Close();
        menu = built;
        built.Show(rootVisualElement, at);
    }

    /// <summary>
    /// S — разрезать по бегунку, Ctrl+D — дублировать, Ctrl+Z — отмена, Ctrl+Shift+Z — вернуть, пробел — играть.
    /// Delete слушает сама лента.
    /// </summary>
    private void Keys(KeyDownEvent e)
    {
        var (track, item) = strip.Chosen;
        string key = e.key.ToLower(CultureInfo.InvariantCulture);
        if (key == "space") TogglePlay();
        else if (key is "s" or "ы" && !e.ctrlKey) Split(track, item);
        else if (key == "d" && e.ctrlKey) Duplicate(track, item);
        else if (key == "z" && e.ctrlKey && e.shiftKey) Redo();
        else if (key == "z" && e.ctrlKey) Undo();
    }
}
