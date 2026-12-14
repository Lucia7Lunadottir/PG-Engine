namespace PG.Pages;

/// <summary>
/// Строки многострочного поля ввода (input с атрибутом multiline): как текст ложится по ширине поля, где в нём курсор
/// и какому месту текста отвечает точка под мышью. Перенос — по «\n» и по словам; слово длиннее строки режется по буквам.
/// </summary>
internal static class UiTextLines
{
    /// <summary>Строка на экране: с какой буквы текста начинается и сколько букв в ней («\n» в длину не входит).</summary>
    public readonly record struct Span(int Start, int Length)
    {
        public int End => Start + Length;
    }

    private static float Advance(char letter, UiStyle s, IUiMeasure measure) => measure.Advance(letter, s.FontSize, s.Bold, s.Font) + s.Spacing;

    /// <summary>Ширина куска текста от from до to.</summary>
    public static float Wide(string text, int from, int to, UiStyle s, IUiMeasure measure)
    {
        float sum = 0;
        for (int i = from; i < to; i++) sum += Advance(text[i], s, measure);
        return sum;
    }

    /// <summary>Разложить текст по строкам шириной width. Строк всегда хотя бы одна.</summary>
    public static List<Span> Split(string text, UiStyle s, IUiMeasure measure, float width)
    {
        var spans = new List<Span>();
        int start = 0;
        while (true)
        {
            int newline = text.IndexOf('\n', start);
            Wrap(text, start, newline < 0 ? text.Length : newline, s, measure, width, spans);
            if (newline < 0) return spans;
            start = newline + 1;
        }
    }

    /// <summary>Один абзац (без «\n») — по строкам: перенос после пробела, а без пробелов — по буквам.</summary>
    private static void Wrap(string text, int from, int to, UiStyle s, IUiMeasure measure, float width, List<Span> spans)
    {
        int line = from;
        int space = -1;
        float used = 0;
        for (int i = from; i < to; i++)
        {
            float wide = Advance(text[i], s, measure);
            if (used + wide > width + .5f && i > line)
            {
                int cut = space >= line ? space + 1 : i;
                spans.Add(new Span(line, cut - line));
                line = cut;
                used = Wide(text, line, i, s, measure);
                space = -1;
            }
            used += wide;
            if (text[i] == ' ') space = i;
        }
        spans.Add(new Span(line, to - line));
    }

    /// <summary>На какой строке курсор. На стыке двух строк одного абзаца — в начале следующей.</summary>
    public static int LineOf(List<Span> spans, int caret)
    {
        for (int i = spans.Count - 1; i >= 0; i--)
            if (caret >= spans[i].Start) return i;
        return 0;
    }

    /// <summary>Место в тексте под точкой: строка line, x — от левого края текста.</summary>
    public static int IndexAt(List<Span> spans, string text, int line, float x, UiStyle s, IUiMeasure measure)
    {
        var span = spans[Math.Clamp(line, 0, spans.Count - 1)];
        float sum = 0;
        for (int i = span.Start; i < span.End; i++)
        {
            float wide = Advance(text[i], s, measure);
            if (x < sum + wide / 2) return i;
            sum += wide;
        }
        return span.End;
    }
}
