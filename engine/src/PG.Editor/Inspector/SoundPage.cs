using System.Globalization;
using System.Text.Json;
using PG.UIElements;

namespace PG.Editor.Inspector;

/// <summary>
/// Звук из «Проекта» в «Свойствах»: волна, ▶/■, длина и частота, своя петля (метки тянутся мышью по волне, числа — ниже)
/// и «Послушать стык». Играет плеер редактора — как у старых «Свойств» (panels/inspector/sound_view.py).
/// </summary>
public sealed class SoundPage : VisualElement
{
    private const float Near = 8, Before = 3;
    private static SoundPage? current;                  // ответы плеера — той странице, что открыта сейчас
    private readonly string path;
    private readonly VisualElement wave = new(), cursor = new();
    private readonly Label about = new();
    private readonly Button play;
    private readonly Toggle on;
    private readonly FloatField start, end;
    private readonly Button seam;
    private float length;
    private float[] peaks = [];
    private (float Start, float End) loop;
    private bool playing;
    private int grabbed = -1;                           // какую метку тянут: 0 — начало, 1 — конец

    public SoundPage(JsonElement what)
    {
        current = this;
        path = what.GetProperty("path").GetString()!;
        var marks = what.GetProperty("loop");
        loop = (marks[0].GetSingle(), marks[1].GetSingle());
        EditorWords.Load(["sound.listen", "sound.loop", "sound.loop_start", "sound.loop_end", "sound.seam", "sound.bad"]);
        style.flexDirection = FlexDirection.Column;
        AddToClassList("pg-sound");
        var title = new Label(Path.GetFileName(path));
        title.AddToClassList("pg-group");
        Add(title);
        wave.AddToClassList("pg-wave");
        cursor.AddToClassList("pg-wave-cursor");
        wave.RegisterCallback<PointerDownEvent>(e => Down(e.localPosition.X));
        wave.RegisterCallback<PointerMoveEvent>(e => { if (e.pressed && grabbed >= 0) Drag(e.localPosition.X); });
        wave.RegisterCallback<PointerUpEvent>(_ => Up());
        wave.Node.Set("type", "wave");                  // редактору (виджеты Qt): своя волна; щелчок и метки петли приходят сюда
        wave.Node.Changed += FromEditor;
        Add(wave);
        var row = new Row();
        row.AddToClassList("pg-pair");
        play = new Button(Toggle) { text = "▶", tooltip = EditorWords.Of("sound.listen") };
        play.AddToClassList("pg-listen");
        about.AddToClassList("pg-hint");
        row.Add(play);
        row.Add(about);
        Add(row);
        on = new Toggle(EditorWords.Of("sound.loop"));
        on.RegisterValueChangedCallback(e => SetLoop(0, e.newValue ? length : 0));
        start = new FloatField(EditorWords.Of("sound.loop_start"));
        start.RegisterValueChangedCallback(e => SetLoop(e.newValue, loop.End));
        end = new FloatField(EditorWords.Of("sound.loop_end"));
        end.RegisterValueChangedCallback(e => SetLoop(loop.Start, e.newValue));
        seam = new Button(() => Call("sound_play", new() { ["path"] = path, ["start"] = Math.Max(loop.Start, loop.End - Before), ["loop"] = new[] { loop.Start, loop.End } }))
            { text = EditorWords.Of("sound.seam") };
        Add(on);
        Add(start);
        Add(end);
        Add(seam);
        ShowLoop();
        Call("sound_look", new() { ["path"] = path });
    }

    private static void Call(string name, Dictionary<string, object?> with) => ExtensionHost.Current.Bridge.Call(name, with);

    private bool Looping => loop.End > loop.Start;

    /// <summary>Плеер посмотрел файл: длина, частота, каналы и картинка волны.</summary>
    internal static void Looked(JsonElement answer)
    {
        if (current is not { } page || answer.GetProperty("look").GetString() != page.path) return;
        page.length = answer.GetProperty("length").GetSingle();
        page.peaks = [.. answer.GetProperty("peaks").EnumerateArray().Select(p => p.GetSingle())];
        int rate = answer.GetProperty("rate").GetInt32(), channels = answer.GetProperty("channels").GetInt32();
        page.about.text = page.length > 0
            ? $"{(int)(page.length / 60)}:{(page.length % 60).ToString("00.00", CultureInfo.InvariantCulture)}   {rate / 1000} kHz   {channels} ch"
            : EditorWords.Of("sound.bad");
        page.on.SetEnabled(page.length > 0);
        page.ShowLoop();
    }

    /// <summary>Где играет звук; меньше нуля — замолчал.</summary>
    internal static void At(float seconds)
    {
        if (current is not { } page) return;
        page.playing = seconds >= 0;
        page.play.text = page.playing ? "■" : "▶";
        page.cursor.style.display = page.playing && page.length > 0 ? DisplayStyle.Flex : DisplayStyle.None;
        if (page.length > 0) page.cursor.Node.SetStyle("left", Percent(Math.Max(0, seconds) / page.length));
        page.part = page.playing && page.length > 0 ? Math.Max(0, seconds) / page.length : 0;
        page.Publish();
    }

    private float part;

    /// <summary>Волна для редактора: пики, петля и где играет — доли от нуля до единицы.</summary>
    private void Publish()
    {
        var shown = new Dictionary<string, object>
        {
            ["peaks"] = peaks,
            ["loop"] = Looping && length > 0 ? new[] { loop.Start / length, loop.End / length } : Array.Empty<float>(),
            ["part"] = part,
        };
        wave.Node.Set("value", JsonSerializer.Serialize(shown));
    }

    /// <summary>Из редактора: «seek 0.25» — слушать отсюда; «loop 0.1 0.8» — метки петли отпустили здесь.</summary>
    private void FromEditor(string said)
    {
        var words = said.Split(' ');
        if (length <= 0 || !words.Skip(1).All(w => float.TryParse(w, NumberStyles.Float, CultureInfo.InvariantCulture, out _))) return;
        var at = words.Skip(1).Select(w => float.Parse(w, CultureInfo.InvariantCulture)).ToArray();
        if (words[0] == "seek" && at.Length == 1)
            Call("sound_play", new() { ["path"] = path, ["start"] = Math.Clamp(at[0], 0, 1) * length, ["loop"] = Looping ? new[] { loop.Start, loop.End } : null });
        else if (words[0] == "loop" && at.Length == 2)
            SetLoop(at[0] * length, at[1] * length);
    }

    private void Toggle()
    {
        if (playing) Call("sound_stop", []);
        else Call("sound_play", new() { ["path"] = path, ["start"] = 0f, ["loop"] = Looping ? new[] { loop.Start, loop.End } : null });
    }

    // --- волна: щелчок — слушать отсюда, метки петли — тянуть ---------------------------------------
    private float Part(float x) => Math.Clamp(x / Math.Max(1, wave.layout.width), 0, 1);

    private void Down(float x)
    {
        float w = wave.layout.width;
        grabbed = Looping && length > 0 ? new[] { loop.Start, loop.End }.Select((s, n) => (n, Math.Abs(s / length * w - x))).Where(p => p.Item2 <= Near).Select(p => p.n).DefaultIfEmpty(-1).First() : -1;
        if (grabbed < 0 && length > 0)
            Call("sound_play", new() { ["path"] = path, ["start"] = Part(x) * length, ["loop"] = Looping ? new[] { loop.Start, loop.End } : null });
    }

    private void Drag(float x)
    {
        float seconds = Part(x) * length;
        loop = grabbed == 0 ? (Math.Min(seconds, loop.End - .01f), loop.End) : (loop.Start, Math.Max(seconds, loop.Start + .01f));
        ShowLoop();
    }

    private void Up()
    {
        if (grabbed < 0) return;
        grabbed = -1;
        SetLoop(loop.Start, loop.End);                  // записываем, когда отпустили: одна правка на движение
    }

    private void SetLoop(float a, float b)
    {
        a = MathF.Round(Math.Max(0, a), 3);
        b = MathF.Round(length > 0 ? Math.Min(b, length) : b, 3);
        loop = b > a ? (a, b) : (0, 0);
        ShowLoop();
        Call("sound_loop", new() { ["path"] = path, ["start"] = loop.Start, ["end"] = loop.End });
    }

    private void ShowLoop()
    {
        on.SetValueWithoutNotify(Looping);
        start.SetValueWithoutNotify(loop.Start);
        end.SetValueWithoutNotify(loop.End);
        foreach (var e in new VisualElement[] { start, end, seam })
            e.style.display = Looping ? DisplayStyle.Flex : DisplayStyle.None;
        wave.Clear();
        for (int i = 0; i < peaks.Length; i++)
        {
            var bar = new VisualElement();
            bar.AddToClassList("pg-wave-bar");
            bar.Node.SetStyle("left", Percent((float)i / peaks.Length));
            bar.Node.SetStyle("width", Percent(1f / peaks.Length));
            float h = Math.Clamp(peaks[i], 0, 1);
            bar.Node.SetStyle("top", Percent((1 - h) / 2));
            bar.Node.SetStyle("height", Percent(Math.Max(h, .01f)));
            wave.Add(bar);
        }
        if (Looping && length > 0)
        {
            var band = new VisualElement();
            band.AddToClassList("pg-wave-loop");
            band.Node.SetStyle("left", Percent(loop.Start / length));
            band.Node.SetStyle("width", Percent((loop.End - loop.Start) / length));
            wave.Add(band);
        }
        wave.Add(cursor);
        Publish();
    }

    private static string Percent(float part) => (part * 100).ToString("0.###", CultureInfo.InvariantCulture) + "%";
}
