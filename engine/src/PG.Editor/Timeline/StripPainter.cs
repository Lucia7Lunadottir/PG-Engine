using System.Globalization;
using System.Numerics;
using System.Text.Json.Nodes;
using PG.UIElements;

namespace PG.Editor.Timeline;

/// <summary>Что лента показывает кроме самого файла: бегунок, выбранное, имена объектов сцены.</summary>
public sealed record StripState(double Time, int ChosenTrack, int ChosenItem, Func<string, string> NameOf);

/// <summary>
/// Как лента Timeline выглядит: линейка, шапки дорожек (цветная полоса, имя, объект, кнопки), клипы серыми плашками
/// с линией цвета дорожки, клинья плавных переходов с кривой, ключи-ромбики, бегунок. Цвета темы — классы tl-…
/// в <see cref="EditorStyle"/>; где что лежит — <see cref="StripLayout"/>.
/// </summary>
public sealed class StripPainter(StripLayout layout)
{
    /// <summary>Цвет вида дорожки: полоса в шапке и линия под клипом.</summary>
    public static readonly Dictionary<string, string> Colors = new()
    {
        ["Animation"] = "#45b8ac", ["Audio"] = "#e8925a", ["Text"] = "#e6e0d0", ["Tween"] = "#7fb0f0", ["Property"] = "#c99be8",
        ["Particles"] = "#f0b45a", ["Vfx"] = "#f07ab4", ["Activation"] = "#8bd5ca", ["Camera"] = "#91d7e3", ["Signal"] = "#ffd166", ["Timeline"] = "#a6da95",
    };

    private static readonly float[] Steps = [.05f, .1f, .25f, .5f, 1, 2, 5, 10, 30, 60];

    private const int CurveParts = 12;          // из скольких отрезков рисуется кривая перехода
    private const float Far = 6000;             // фон и линии тянутся досюда: шире экранов не бывает

    /// <summary>Правый край ленты на экране: метки линейки рисуются только до него (их сотни, а видно полтора десятка).</summary>
    private float edge = Far;

    /// <summary>Нарисовать ленту заново внутри host.</summary>
    public void Paint(VisualElement host, TimelineDocument doc, StripState state)
    {
        host.Clear();
        edge = host.layout.width > 1 ? host.layout.width : Far;       // до первой раскладки ширина неизвестна
        for (int row = 0; row < doc.Tracks.Count; row++) Lane(host, doc.Track(row), row, state);
        AfterEnd(host, doc);
        Ruler(host);
        host.Add(StripShapes.Box(new Rect(0, StripLayout.Ruler, StripLayout.Names, Far), "tl-header-back"));
        for (int row = 0; row < doc.Tracks.Count; row++) Header(host, doc.Track(row), row, state);
        Corner(host);
        Playhead(host, state.Time);
    }

    // --- линейка и бегунок ---------------------------------------------------------------------------

    /// <summary>Линейка секунд: крупные метки с числом (не чаще 70 точек экрана) и четыре мелких между ними.</summary>
    private void Ruler(VisualElement host)
    {
        host.Add(StripShapes.Box(new Rect(0, 0, Far, StripLayout.Ruler), "tl-ruler"));
        float step = Steps.FirstOrDefault(s => s * layout.Scale >= 70, Steps[^1]);
        for (int n = (int)(layout.Shift / step); layout.XOf(n * step) < edge; n++)
        {
            float x = layout.XOf(n * step);
            for (int part = 0; part < 5; part++)
            {
                float at = x + part * step * layout.Scale / 5;
                if (at < StripLayout.Names) continue;
                float tall = part == 0 ? 9 : 4;
                host.Add(StripShapes.Box(new Rect(at, StripLayout.Ruler - tall, 1, tall), "tl-tick"));
            }
            if (x < StripLayout.Names) continue;
            string seconds = (n * step).ToString("0.##", CultureInfo.InvariantCulture);
            host.Add(StripShapes.Text(new Rect(x + 4, 2, 70, StripLayout.Ruler - 10), seconds, "tl-dim"));
        }
    }

    /// <summary>За концом Timeline лента темнее: видно, где он кончается.</summary>
    private void AfterEnd(VisualElement host, TimelineDocument doc)
    {
        float end = Math.Max(StripLayout.Names, layout.XOf(doc.Length));
        host.Add(StripShapes.Box(new Rect(end, StripLayout.Ruler, Far, Far), "tl-after"));
    }

    private void Playhead(VisualElement host, double time)
    {
        float x = layout.XOf(time);
        if (x < StripLayout.Names) return;
        host.Add(StripShapes.Box(new Rect(x - 1, 0, 2, Far), "tl-playhead"));
        host.Add(StripShapes.Box(new Rect(x - 6, 0, 12, 8), "tl-playhead tl-playhead-top"));
    }

    /// <summary>Левый верхний угол: «＋» — добавить дорожку.</summary>
    private static void Corner(VisualElement host)
    {
        host.Add(StripShapes.Box(new Rect(0, 0, StripLayout.Names, StripLayout.Ruler), "tl-ruler"));
        var box = StripLayout.AddTrackBox;
        host.Add(StripShapes.Box(box, "tl-button"));
        Plus(host, box);
    }

    /// <summary>Знак «＋» двумя чёрточками в середине рамки.</summary>
    private static void Plus(VisualElement host, Rect box)
    {
        float cx = box.x + box.width / 2;
        float cy = box.y + box.height / 2;
        float half = Math.Min(box.width, box.height) / 2 - 3;
        host.Add(StripShapes.Box(new Rect(cx - half, cy - 1, half * 2, 2), "tl-sign"));
        host.Add(StripShapes.Box(new Rect(cx - 1, cy - half, 2, half * 2), "tl-sign"));
    }

    // --- шапка дорожки -------------------------------------------------------------------------------

    /// <summary>Шапка: полоса цвета вида, имя, объект дорожки и кнопки «＋ клип», «глаз», «замок».</summary>
    private static void Header(VisualElement host, JsonObject track, int row, StripState state)
    {
        float top = StripLayout.RowTop(row);
        bool isOverride = track["override"]?.GetValue<bool>() == true;
        float indent = isOverride ? 14 : 0;         // Override — под своей дорожкой Animation, с отступом
        var box = new Rect(4 + indent, top + 2, StripLayout.Names - 8 - indent, StripLayout.Row - 4);
        bool chosen = row == state.ChosenTrack;
        string frame = chosen && state.ChosenItem < 0 ? " tl-header-chosen" : "";
        host.Add(StripShapes.Box(box, "tl-header" + (chosen ? " tl-header-on" : "") + frame));
        string kind = TimelineDocument.KindOf(track);
        host.Add(StripShapes.Box(new Rect(box.x, box.y, 5, box.height), "tl-kind", Colors.GetValueOrDefault(kind, "#888888")));
        bool muted = track["muted"]?.GetValue<bool>() == true;
        bool locked = track["locked"]?.GetValue<bool>() == true;
        var bound = StripLayout.BoundBox(row);
        string name = track["name"]?.GetValue<string>() is { Length: > 0 } own ? own : kind;
        host.Add(StripShapes.Text(new Rect(box.x + 14, top + 8, bound.x - box.x - 20, 18), name, muted ? "tl-dim" : "tl-name"));
        if (kind != "Signal")                       // у сигналов объект — у каждого сигнала свой
        {
            host.Add(StripShapes.Box(bound, "tl-bound"));
            string target = state.NameOf(track["target"]?.GetValue<string>() ?? "");
            host.Add(StripShapes.Text(new Rect(bound.x + 6, bound.y + 3, bound.width - 10, 16), target.Length > 0 ? target : "—", "tl-dim"));
        }
        Plus(host, StripLayout.ButtonBox(row, "add"));
        Eye(host, StripLayout.ButtonBox(row, "muted"), muted);
        Lock(host, StripLayout.ButtonBox(row, "locked"), locked);
    }

    /// <summary>Глаз: кружок с точкой — дорожка играет; перечёркнутый красным — выключена.</summary>
    private static void Eye(VisualElement host, Rect box, bool muted)
    {
        string tone = muted ? "tl-off" : "tl-sign";
        host.Add(StripShapes.Box(new Rect(box.x + 1, box.y + 3, box.width - 2, box.height - 6), "tl-eye" + (muted ? " tl-eye-off" : "")));
        float cx = box.x + box.width / 2;
        float cy = box.y + box.height / 2;
        host.Add(StripShapes.Box(new Rect(cx - 2, cy - 2, 4, 4), "tl-dot " + tone));
        if (muted) host.Add(StripShapes.Line(new(box.x + 2, box.y + box.height - 2), new(box.x + box.width - 2, box.y + 2), 1.5f, "tl-off"));
    }

    /// <summary>Замок: тело и дужка; закрытый — цветом акцента, открытый — бледный.</summary>
    private static void Lock(VisualElement host, Rect box, bool locked)
    {
        string tone = locked ? "tl-lock-on" : "tl-lock";
        host.Add(StripShapes.Box(new Rect(box.x + 4, box.y + 1, box.width - 8, 8), "tl-lock-bow " + tone));
        host.Add(StripShapes.Box(new Rect(box.x + 2, box.y + 7, box.width - 4, box.height - 8), "tl-lock-body " + tone));
    }

    // --- полоса дорожки ------------------------------------------------------------------------------

    /// <summary>Полоса дорожки и всё, что на ней лежит.</summary>
    private void Lane(VisualElement host, JsonObject track, int row, StripState state)
    {
        float top = StripLayout.RowTop(row);
        if (row == state.ChosenTrack) host.Add(StripShapes.Box(new Rect(StripLayout.Names, top, Far, StripLayout.Row), "tl-lane-on"));
        host.Add(StripShapes.Box(new Rect(StripLayout.Names, top + StripLayout.Row - 1, Far, 1), "tl-lane-line"));
        string color = Colors.GetValueOrDefault(TimelineDocument.KindOf(track), "#888888");
        var spots = TimelineDocument.Spots(track);
        bool muted = track["muted"]?.GetValue<bool>() == true;
        if (!TimelineDocument.HasClips(track))
        {
            for (int i = 0; i < spots.Count; i++)
            {
                bool chosenKey = row == state.ChosenTrack && i == state.ChosenItem;
                var center = new Vector2(layout.XOf(TimelineDocument.Span(spots[i]!).Start), top + StripLayout.Row / 2);
                if (chosenKey) host.Add(StripShapes.Diamond(center, StripLayout.Key + 2, "tl-key-frame"));
                host.Add(StripShapes.Diamond(center, StripLayout.Key, "tl-key", color));
            }
            return;
        }
        // в три прохода: тела, потом переходы, потом рамки и имена — на перекрытии двух клипов видны оба перехода
        var fades = TimelineBlends.Of(track);
        for (int i = 0; i < spots.Count; i++)
        {
            bool chosen = row == state.ChosenTrack && i == state.ChosenItem;
            Body(host, layout.ClipBox(row, spots[i]!), color, chosen, muted);
        }
        for (int i = 0; i < spots.Count; i++) Fades(host, layout.ClipBox(row, spots[i]!), spots[i]!, fades[i]);
        for (int i = 0; i < spots.Count; i++)
        {
            bool chosen = row == state.ChosenTrack && i == state.ChosenItem;
            Frame(host, layout.ClipBox(row, spots[i]!), track, spots[i]!, chosen, fades[i]);
        }
    }

    /// <summary>Тело клипа: серая плашка (выбранный — светлее) с линией цвета дорожки внизу.</summary>
    private static void Body(VisualElement host, Rect box, string color, bool chosen, bool muted)
    {
        string look = "tl-clip" + (chosen ? " tl-clip-on" : "") + (muted ? " tl-muted" : "");
        host.Add(StripShapes.Box(box, look));
        host.Add(StripShapes.Box(new Rect(box.x, box.y + box.height - 3, box.width, 3), muted ? "tl-muted" : "", color));
    }

    /// <summary>Клинья плавного появления и ухода: затенение, пока клип не в полную силу, и кривая его веса.</summary>
    private void Fades(VisualElement host, Rect box, JsonNode item, (double In, double Out) fades)
    {
        if (fades.In > 0) Fade(host, box, Math.Min(box.width, (float)fades.In * layout.Scale), fromLeft: true, item);
        if (fades.Out > 0) Fade(host, box, Math.Min(box.width, (float)fades.Out * layout.Scale), fromLeft: false, item);
    }

    private static void Fade(VisualElement host, Rect box, float width, bool fromLeft, JsonNode item)
    {
        string side = fromLeft ? "blendInCurve" : "blendOutCurve";
        float tall = box.height - 3;
        Vector2 PointAt(int n)
        {
            float part = (float)n / CurveParts;
            float x = fromLeft ? box.x + width * part : box.x + box.width - width * part;
            return new Vector2(x, box.y + tall * (1 - TimelineBlends.Weight(item, side, part)));
        }
        for (int n = 0; n < CurveParts; n++)
        {
            var a = PointAt(n);
            var b = PointAt(n + 1);
            float left = Math.Min(a.X, b.X);
            float shade = (a.Y + b.Y) / 2 - box.y;         // над кривой — тень: тут клип ещё не в полную силу
            if (shade > .5f) host.Add(StripShapes.Box(new Rect(left, box.y, Math.Abs(b.X - a.X) + .5f, shade), "tl-fade"));
            host.Add(StripShapes.Line(a, b, 1.4f, "tl-curve"));
        }
    }

    /// <summary>Рамка клипа (у выбранного — яркая) и его имя между переходами.</summary>
    private void Frame(VisualElement host, Rect box, JsonObject track, JsonNode item, bool chosen, (double In, double Out) fades)
    {
        host.Add(StripShapes.Box(box, chosen ? "tl-clip-frame-on" : "tl-clip-frame"));
        float left = Math.Max(6, (float)fades.In * layout.Scale + 4);
        float right = Math.Max(4, (float)fades.Out * layout.Scale + 4);
        var inside = new Rect(box.x + left, box.y + 6, box.width - left - right, 16);
        if (inside.width > 24) host.Add(StripShapes.Text(inside, LabelOf(track, item), "tl-name tl-center"));
    }

    /// <summary>Подпись на клипе: имя анимации, звука, вложенного Timeline, текст или событие; нет — вид дорожки.</summary>
    public static string LabelOf(JsonObject track, JsonNode item)
    {
        foreach (var field in new[] { "clip", "sound", "timeline", "text", "event" })
            if (item[field]?.GetValue<string>() is { Length: > 0 } name)
                return name[(name.LastIndexOf('/') + 1)..];
        return TimelineDocument.KindOf(track);
    }
}
