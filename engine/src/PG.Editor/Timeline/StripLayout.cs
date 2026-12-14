using System.Numerics;
using System.Text.Json.Nodes;
using PG.UIElements;

namespace PG.Editor.Timeline;

/// <summary>
/// Где что лежит на ленте Timeline: шапки дорожек слева, линейка сверху, клипы по времени. Только расчёты —
/// рисует <see cref="StripPainter"/>, мышь слушает <see cref="TimelineStrip"/>; оба спрашивают места здесь.
/// </summary>
public sealed class StripLayout
{
    /// <summary>Высота линейки.</summary>
    public const float Ruler = 28;

    /// <summary>Высота дорожки.</summary>
    public const float Row = 34;

    /// <summary>Ширина шапок дорожек слева.</summary>
    public const float Names = 290;

    /// <summary>За сколько точек от края клип берётся «за край» (растянуть), а не «за середину» (сдвинуть).</summary>
    public const float Grip = 6;

    /// <summary>Край клипа прилипает к бегунку и соседям, если до них ближе стольких точек экрана.</summary>
    public const float Snap = 8;

    /// <summary>Половина ромбика ключа.</summary>
    public const float Key = 6;

    /// <summary>Сторона кнопки в шапке дорожки.</summary>
    public const float Button = 16;

    /// <summary>Кнопки шапки дорожки слева направо: «＋ клип», глаз, замок.</summary>
    public static readonly string[] Buttons = ["add", "muted", "locked"];

    /// <summary>Точек экрана на секунду.</summary>
    public float Scale { get; set; } = 80;

    /// <summary>С какой секунды лента видна (прокрутка по времени).</summary>
    public float Shift { get; set; }

    /// <summary>Секунда → x на ленте.</summary>
    public float XOf(double time) => Names + ((float)time - Shift) * Scale;

    /// <summary>x на ленте → секунда (не меньше нуля).</summary>
    public float TimeAt(float x) => Math.Max(0, Shift + (x - Names) / Scale);

    /// <summary>Верх дорожки.</summary>
    public static float RowTop(int row) => Ruler + Row * row;

    /// <summary>Номер дорожки под y или −1 (линейка, пусто под дорожками).</summary>
    public static int RowAt(float y, int tracks)
    {
        if (y < Ruler) return -1;
        int row = (int)((y - Ruler) / Row);
        return row < tracks ? row : -1;
    }

    /// <summary>Где в шапке дорожки кнопка: add, muted или locked.</summary>
    public static Rect ButtonBox(int row, string which)
    {
        int fromRight = Buttons.Length - 1 - Array.IndexOf(Buttons, which);
        float right = Names - 10 - fromRight * (Button + 6);
        return new Rect(right - Button, RowTop(row) + (Row - Button) / 2, Button, Button);
    }

    /// <summary>Где в шапке дорожки поле с её объектом.</summary>
    public static Rect BoundBox(int row)
    {
        float right = ButtonBox(row, Buttons[0]).x - 8;
        return new Rect(right - 90, RowTop(row) + 6, 90, Row - 12);
    }

    /// <summary>Кнопка «＋» в левом верхнем углу: добавить дорожку.</summary>
    public static Rect AddTrackBox => new(8, 3, Ruler - 6, Ruler - 6);

    /// <summary>Где клип лежит на ленте.</summary>
    public Rect ClipBox(int row, JsonNode item)
    {
        var (start, end) = TimelineDocument.Span(item);
        float width = Math.Max(4, (float)(end - start) * Scale);
        return new Rect(XOf(start), RowTop(row) + 3, width, Row - 6);
    }

    /// <summary>Что под мышью на дорожке row: номер точки и её часть — body, left или right. Точки нет — (−1, "").</summary>
    public (int Item, string Part) Hit(JsonObject track, Vector2 at)
    {
        if (at.X < Names) return (-1, "");
        var spots = TimelineDocument.Spots(track);
        bool keys = !TimelineDocument.HasClips(track);
        for (int i = spots.Count - 1; i >= 0; i--)
        {
            var (start, end) = TimelineDocument.Span(spots[i]!);
            float a = XOf(start);
            float b = XOf(end);
            if (keys)
            {
                if (Math.Abs(at.X - a) <= Key + 3) return (i, "body");
                continue;
            }
            if (at.X < a - Grip || at.X > b + Grip) continue;
            string part = at.X <= a + Grip ? "left" : at.X >= b - Grip ? "right" : "body";
            return (i, part);
        }
        return (-1, "");
    }

    /// <summary>
    /// Прилипнуть к бегунку (playhead), началу и краям других клипов, если они ближе <see cref="Snap"/> точек экрана;
    /// иначе — округлить до двадцатой доли секунды. skip — клип, который тянут: к себе он не липнет.
    /// </summary>
    public double Snapped(TimelineDocument doc, double time, double playhead, (int Track, int Item) skip)
    {
        var marks = new List<double> { playhead, 0 };
        for (int t = 0; t < doc.Tracks.Count; t++)
        {
            var spots = TimelineDocument.Spots(doc.Track(t));
            for (int i = 0; i < spots.Count; i++)
            {
                if ((t, i) == skip) continue;
                var (start, end) = TimelineDocument.Span(spots[i]!);
                marks.Add(start);
                marks.Add(end);
            }
        }
        double best = marks.MinBy(m => Math.Abs(m - time));
        bool close = Math.Abs(best - time) * Scale <= Snap;
        return close ? best : Math.Round(time / .05) * .05;
    }

    /// <summary>Колесо с Ctrl: масштаб вокруг места под мышью (секунда под курсором остаётся под ним).</summary>
    public void Zoom(float notches, float x)
    {
        float anchor = TimeAt(x);
        Scale = Math.Clamp(Scale * MathF.Pow(1.2f, notches), 5, 2000);
        Shift = Math.Max(0, anchor - (x - Names) / Scale);
    }

    /// <summary>Колесо без Ctrl: прокрутка по времени.</summary>
    public void Scroll(float notches) => Shift = Math.Max(0, Shift - notches * 60 / Scale);
}
