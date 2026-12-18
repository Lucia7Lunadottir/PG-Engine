using System.Globalization;
using System.Numerics;
using PG.Core;
using PG.Rendering;
using PG.Rendering.Interface;
using PG.Pages;

namespace PG.EditorHost;

/// <summary>Раскадровка (Storyboard) живой камеры: картинка поверх кадра, под интерфейсом игры.</summary>
public sealed class PlayStoryboard(SceneView view, PlayUi ui, UiRenderer renderer)
{
    private const float PageHeight = PlayUi.Height;

    private readonly UiDocument page = new(HtmlReader.Read(Html, _ => null), renderer);

    /// <summary>Раз в кадр, после камер: shown — какие камеры в кадре и с какой долей.</summary>
    public void Step(IEnumerable<(string Id, float Weight)> shown, Vector2 screen)
    {
        var (board, weight) = Strongest(shown);
        if (board is not { } values || page.Root.Find("#pg-board") is not { } back || page.Root.Find("#pg-board-image") is not { } image
            || page.Root.Find("#pg-board-wipe") is not { } wipe)
        {
            ui.Under = null;
            return;
        }
        float width = screen.Y > 0 ? PageHeight * screen.X / screen.Y : PageHeight * 16 / 9;
        back.SetStyle("background-color", values.Bool("MuteCamera", false) ? $"rgba(0, 0, 0, {Number(weight)})" : "transparent");
        float split = Math.Clamp(values.Float("SplitView", 1), -1, 1);
        wipe.SetStyle("width", Px(width * (split + 1) / 2));
        string name = values.Text("Image", "");
        bool showImage = values.Bool("ShowImage", true) && name.Length > 0;
        image.Set("src", name);
        image.SetStyle("display", showImage ? "flex" : "none");
        var size = Size(renderer.Picture(name), values.Text("Aspect", "Fit"), width) * Math.Max(.05f, values.Float("Scale", 1));
        var center = values.Vector2("Center", Vector2.Zero);
        image.SetStyle("width", Px(size.X));
        image.SetStyle("height", Px(size.Y));
        image.SetStyle("left", Px((width - size.X) / 2 + center.X * width / 2));
        image.SetStyle("top", Px((PageHeight - size.Y) / 2 - center.Y * PageHeight / 2));
        image.SetStyle("opacity", Number(Math.Clamp(values.Float("Alpha", 1), 0, 1) * weight));
        image.SetStyle("transform", $"rotate({Number(values.Float("Rotation", 0))}deg)");
        ui.Under = page;
    }

    /// <summary>Раскадровка той камеры, что сильнее в кадре; у которой её нет — не в счёт.</summary>
    private (ComponentReader? Board, float Weight) Strongest(IEnumerable<(string Id, float Weight)> shown)
    {
        (ComponentReader? board, float weight) = (null, 0);
        foreach (var (id, part) in shown)
            if (part > weight && view.Records.All.TryGetValue(id, out var record) && record.Components.TryGetValue("Storyboard", out var json))
                (board, weight) = (new ComponentReader(json), part);
        return (board, weight);
    }

    /// <summary>Размер картинки на странице: Fit — целиком, Fill — на весь экран с обрезкой, Stretch — по экрану.</summary>
    private static Vector2 Size(Vector2 picture, string aspect, float width)
    {
        if (aspect == "Stretch" || picture.X <= 0 || picture.Y <= 0) return new Vector2(width, PageHeight);
        float byWidth = width / picture.X, byHeight = PageHeight / picture.Y;
        return picture * (aspect == "Fill" ? Math.Max(byWidth, byHeight) : Math.Min(byWidth, byHeight));
    }

    private static string Px(float value) => value.ToString("0.#", CultureInfo.InvariantCulture) + "px";

    private static string Number(float value) => value.ToString("0.###", CultureInfo.InvariantCulture);

    private const string Html = """
        <style>
          #pg-board { position: absolute; inset: 0 }
          #pg-board-wipe { position: absolute; left: 0; top: 0; bottom: 0; overflow: hidden }
          #pg-board-image { position: absolute }
        </style>
        <div id="pg-board"><div id="pg-board-wipe"><img id="pg-board-image"></div></div>
        """;
}
