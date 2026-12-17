using System.Text.Json;
using PG.UIElements;

namespace PG.Editor.Inspector;

/// <summary>
/// Полоса уровней подробности на странице модели в «Свойствах», как LOD Group в Unity (её 17.12: «LOD настроить невозможно,
/// это заглушка»). Сверху — полоса: слева модель крупно на экране, справа мелко; куски — LOD 0, LOD 1…, импостор, «не
/// рисуется», шириной по своим порогам. Под ней — каждый уровень: снимок, треугольники, с какой доли экрана.
/// Снимки и числа считает движок тем же упрощением, что при загрузке (команда редактора lod_preview → --lod-shots);
/// пока считается — «Считаю уровни…», готово — окно перечитает само.
/// </summary>
public sealed class LodBar : VisualElement
{
    private static readonly string[] Colors = ["#4f8a3f", "#3f6f8a", "#6f3f8a", "#8a6f3f"];
    private const string ImpostorColor = "#8a3f5f", CulledColor = "#3a3a3a";
    private const float Least = 6;          // кусок полосы не уже стольких процентов: иначе подпись не влезет

    private readonly string model;

    public LodBar(string id)
    {
        model = id;
        EditorWords.Load(["lod.title", "lod.busy", "lod.failed", "lod.level", "lod.triangles", "lod.from", "lod.impostor", "lod.culled", "lod.tip"]);
        style.flexDirection = FlexDirection.Column;
        AddToClassList("pg-lod-bar");
        Load();
        Bindings.Watch(this, Load);        // настройки поменяли — новые уровни; снимки готовы — показать
    }

    private void Load()
    {
        Clear();
        var title = new Label(EditorWords.Of("lod.title")) { tooltip = EditorWords.Of("lod.tip") };
        title.AddToClassList("pg-group");
        Add(title);
        JsonElement answer;
        try
        {
            answer = ExtensionHost.Current.Bridge.Call("lod_preview", new() { ["id"] = model });
        }
        catch (EditorException e)
        {
            Add(new HelpBox(e.Message, HelpBoxMessageType.Warning));
            return;
        }
        if (answer.TryGetProperty("busy", out _))
        {
            Add(new Label(EditorWords.Of("lod.busy")));
            return;
        }
        if (answer.TryGetProperty("error", out _) || !answer.TryGetProperty("levels", out var levels))
        {
            Add(new HelpBox(EditorWords.Of("lod.failed"), HelpBoxMessageType.Warning));
            return;
        }
        var screens = answer.GetProperty("screens").EnumerateArray().Select(e => e.GetSingle() * 100).ToArray();
        bool impostor = answer.GetProperty("impostor").GetBoolean();
        float cull = answer.GetProperty("cull").GetSingle() * 100;
        Add(Bar(screens, impostor, cull));
        Add(Cards([.. levels.EnumerateArray()], screens));
    }

    /// <summary>Полоса: от 100 % до 0 — куски уровней по их порогам, потом импостор и «не рисуется».</summary>
    private static VisualElement Bar(float[] screens, bool impostor, float cull)
    {
        var bar = new VisualElement();
        bar.style.flexDirection = FlexDirection.Row;
        bar.style.height = 22;
        float top = 100;
        for (int k = 0; k < screens.Length; k++)
        {
            bar.Add(Piece(EditorWords.Of("lod.level", k), top - screens[k], Colors[k % Colors.Length]));
            top = screens[k];
        }
        if (impostor && top > cull) bar.Add(Piece(EditorWords.Of("lod.impostor"), top - cull, ImpostorColor));
        else if (top > cull && screens.Length > 0) bar.Add(Piece(EditorWords.Of("lod.level", screens.Length - 1), top - cull, Colors[(screens.Length - 1) % Colors.Length]));
        if (cull > 0) bar.Add(Piece(EditorWords.Of("lod.culled"), cull, CulledColor));
        return bar;
    }

    private static Label Piece(string text, float share, string color)
    {
        var piece = new Label(text);
        piece.style.flexGrow = Math.Max(Least, share);
        piece.style.backgroundColor = color;
        piece.style.color = "#ffffff";
        piece.style.unityTextAlign = TextAnchor.MiddleCenter;
        return piece;
    }

    /// <summary>Под полосой — каждый уровень: снимок, треугольники, с какой доли экрана.</summary>
    private static VisualElement Cards(List<JsonElement> levels, float[] screens)
    {
        var row = new VisualElement();
        row.style.flexDirection = FlexDirection.Row;
        row.style.flexWrap = Wrap.Wrap;
        for (int k = 0; k < levels.Count; k++)
        {
            var card = new VisualElement();
            card.style.flexDirection = FlexDirection.Column;
            card.style.alignItems = Align.Center;
            card.style.marginRight = 6;
            var picture = new Image { source = levels[k].GetProperty("image").GetString() ?? "" };
            (picture.style.width, picture.style.height) = (96, 96);
            picture.style.backgroundColor = "#5a5a5a";
            card.Add(picture);
            card.Add(new Label(EditorWords.Of("lod.level", k)));
            card.Add(new Label(EditorWords.Of("lod.triangles", levels[k].GetProperty("triangles").GetInt32())));
            if (k < screens.Length) card.Add(new Label(EditorWords.Of("lod.from", MathF.Round(screens[k], 1))));
            row.Add(card);
        }
        return row;
    }
}
