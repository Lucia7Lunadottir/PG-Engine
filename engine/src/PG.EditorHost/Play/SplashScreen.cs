using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using PG.Core;
using PG.Pages;
using PG.Rendering.Assets;
using PG.Rendering.Interface;
using PG.Sounds;

namespace PG.EditorHost;

/// <summary>
/// Заставка перед первой сценой: картинки по очереди (затухают, приближаются или выезжают; GIF — движутся),
/// потом, если выбрана, своя страница HTML со своими анимациями CSS. Звук — с первого кадра заставки.
/// Пока она идёт, мир стоит: сцена уже загружена, но код игры ещё не начался. Настройки — «Настройки → Заставка».
/// </summary>
public sealed partial class SplashScreen : IDisposable
{
    private const float LongestFade = .6f, SkipAfter = .3f, PageHeight = PlayUi.Height, WidestPart = .9f;
    private const float WidePage = PageHeight * 16 / 9;

    private sealed record Logo(string Image, float Seconds, string Motion, float Size);

    private readonly List<Logo> logos = [];
    private readonly UiDocument logoPage;
    private readonly UiDocument? own;
    private readonly float ownSeconds;
    private readonly bool skippable;
    private readonly string clip;
    private readonly PlayUi ui;
    private readonly UiRenderer renderer;
    private readonly MovingPictures films;
    private readonly PreviewSounds sounds;
    private float time;

    /// <summary>Показывать ли: включена, и это собранная игра (или разрешено и по «Играть» в редакторе).</summary>
    public static bool Wanted(ComponentReader splash, bool built) => splash.Bool("Show", false) && (built || splash.Bool("InEditor", false));

    /// <summary>Есть ли что показать: картинки, страница или ролик.</summary>
    public bool Any => Length > 0 || Video.Length > 0;

    public SplashScreen(ComponentReader splash, PlayUi ui, UiRenderer renderer, MovingPictures films, PreviewSounds sounds)
    {
        (this.ui, this.renderer, this.films, this.sounds) = (ui, renderer, films, sounds);
        if (splash.Json("Logos") is { ValueKind: JsonValueKind.Array } list)
            foreach (var one in list.EnumerateArray().Select(j => new ComponentReader(j)))
                if (one.Text("Image", "") is { Length: > 0 } image)
                    logos.Add(new Logo(image, Math.Max(.1f, one.Float("Seconds", 2.5f)), one.Text("Motion", "Fade"), Math.Clamp(one.Float("Size", .5f), .02f, 1)));
        skippable = splash.Bool("Skip", true);
        Video = splash.Text("Video", "");
        clip = splash.Text("Sound", "");
        var background = Hex().IsMatch(splash.Text("Background", "")) ? splash.Text("Background", "") : "#000000";
        logoPage = new UiDocument(HtmlReader.Read(Html.Replace("BACKGROUND", background), _ => null), renderer);
        if (splash.Text("Page", "") is { Length: > 0 } page && ui.OpenPage(page) is { } document)
            (own, ownSeconds) = (document, Math.Max(.1f, splash.Float("PageSeconds", 3)));
        Show();
    }

    public bool Done { get; private set; }

    /// <summary>Ролик после картинок и страницы (её список 09.12: «видео в заставке»); пусто — без ролика. Его играет PlayVideo.</summary>
    public string Video { get; }

    /// <summary>Пропускать ли кнопкой — и картинки, и ролик.</summary>
    public bool Skippable => skippable;

    /// <summary>Сколько секунд вся заставка.</summary>
    public float Length => logos.Sum(l => l.Seconds) + (own is null ? 0 : ownSeconds);

    /// <summary>Раз в кадр: delta — настоящее время; pressed — нажали клавишу, кнопку геймпада или мыши.</summary>
    public void Step(float delta, bool pressed)
    {
        if (Done) return;
        if (clip.Length > 0) sounds.Timed(new TimedSound("splash", clip, time, 1, "Music", null, true));
        sounds.Step(delta);
        time += delta;
        if (time >= Length || (pressed && skippable && time > SkipAfter)) Finish();
        else Show();
    }

    private void Show()
    {
        float local = time;
        foreach (var logo in logos)
        {
            if (local < logo.Seconds)
            {
                Place(logo, local);
                ui.Cover = logoPage;
                return;
            }
            local -= logo.Seconds;
        }
        ui.Cover = own ?? logoPage;
    }

    /// <summary>Картинка в момент local: кадр GIF, размер, прозрачность и движение.</summary>
    private void Place(Logo logo, float local)
    {
        if (logoPage.Root.Find("#pg-logo") is not { } image) return;
        var film = films.Get(logo.Image);
        var name = film is null ? logo.Image : $"{logo.Image}#{film.At(local)}";
        var size = renderer.Picture(name);
        float height = logo.Size * PageHeight, width = size.Y > 0 ? height * size.X / size.Y : height;
        if (width > WidePage * WidestPart) (width, height) = (WidePage * WidestPart, height * WidePage * WidestPart / width);
        image.Set("src", name);
        image.SetStyle("width", Px(width));
        image.SetStyle("height", Px(height));
        float fade = Math.Min(LongestFade, logo.Seconds / 3), shown = Math.Clamp(Math.Min(local / fade, (logo.Seconds - local) / fade), 0, 1);
        if (logo.Motion == "None") shown = 1;
        image.SetStyle("opacity", shown.ToString("0.###", CultureInfo.InvariantCulture));
        image.SetStyle("transform", logo.Motion switch
        {
            "Zoom" => $"scale({(.85f + .15f * shown).ToString("0.###", CultureInfo.InvariantCulture)})",
            "Slide" => $"translate({Px((1 - shown) * (local < logo.Seconds / 2 ? 80 : -80))}, 0px)",
            _ => "none",
        });
    }

    private static string Px(float value) => value.ToString("0.#", CultureInfo.InvariantCulture) + "px";

    private void Finish()
    {
        Done = true;
        ui.Cover = null;
        sounds.Dispose();
    }

    public void Dispose()
    {
        if (!Done) Finish();
    }

    private const string Html = """
        <style>
          #pg-splash { position: absolute; inset: 0; background: BACKGROUND; display: flex; align-items: center; justify-content: center }
        </style>
        <div id="pg-splash"><img id="pg-logo"></div>
        """;

    [GeneratedRegex("^#[0-9a-fA-F]{6}([0-9a-fA-F]{2})?$")]
    private static partial Regex Hex();
}
