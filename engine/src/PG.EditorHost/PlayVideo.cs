using System.Diagnostics;
using System.Globalization;
using PG.Pages;
using PG.Rendering.Assets;
using PG.Rendering.Interface;
using PG.Sounds;

namespace PG.EditorHost;

/// <summary>
/// Ролик на весь экран (Video.Play): страница поверх всего, на ней кадр видео; звук ролика — отдельной дорожкой.
/// Звук достаёт тот же ffmpeg во временный .wav: так его играет обычный звук движка.
/// </summary>
public sealed class PlayVideo(PlayUi ui, UiRenderer renderer, AssetLibrary assets) : IVideoControl, IDisposable
{
    private const float SkipAfter = .3f, PageHeight = PlayUi.Height, PageWidth = PlayUi.Height * 16 / 9;

    private UiDocument? page;
    private VideoStream? stream;
    private PreviewSounds? sound;
    private string file = "", heard = "";
    private bool skippable;
    private Task<string?>? extracting;

    public bool Playing => stream is not null;

    public void Play(string name, bool skip)
    {
        Stop();
        assets.Videos.Restart(name);                   // ролик всегда с начала
        if (assets.Videos.Get(name) is not { } found) return;
        (stream, file, skippable, found.Loop) = (found, name, skip, false);
        page = new UiDocument(HtmlReader.Read(Html, _ => null), renderer);
        if (page.Root.Find("#pg-video") is { } image)
        {
            float scale = Math.Min(PageWidth / found.Width, PageHeight / found.Height);
            image.Set("src", name);
            image.SetStyle("width", Px(found.Width * scale));
            image.SetStyle("height", Px(found.Height * scale));
        }
        ui.Cover = page;
        if (assets.Find(name) is { } path) extracting = Task.Run(() => Extract(PG.Core.GameFiles.IsPacked(path) ? Unpacked(path) : path));
    }

    private static string Px(float v) => v.ToString("0.#", CultureInfo.InvariantCulture) + "px";

    /// <summary>Раз в кадр: delta — настоящее время; pressed — нажали что-нибудь.</summary>
    public void Step(float delta, bool pressed)
    {
        if (stream is null) return;
        if (extracting is { IsCompleted: true } done)
        {
            heard = done.Result ?? "";
            extracting = null;
            if (heard.Length > 0) sound = new PreviewSounds(n => n, Environment.GetEnvironmentVariable("PG_SILENT") == "1");
        }
        if (sound is not null) sound.Timed(new TimedSound("video", heard, stream.Time, 1, "Music", null, true));
        sound?.Step(delta);
        if (stream.Ended || (pressed && skippable && stream.Time > SkipAfter)) Stop();
    }

    public void Stop()
    {
        if (page is not null && ReferenceEquals(ui.Cover, page)) ui.Cover = null;
        page = null;
        if (file.Length > 0) assets.Videos.Restart(file);          // ffmpeg ролика больше не нужен
        (stream, file) = (null, "");
        sound?.Dispose();
        sound = null;
        extracting = null;
    }

    private static string Unpacked(string path)
    {
        var copy = Path.Combine(Path.GetTempPath(), $"pg-video-{Environment.ProcessId}", Path.GetFileName(path));
        Directory.CreateDirectory(Path.GetDirectoryName(copy)!);
        if (!File.Exists(copy)) File.WriteAllBytes(copy, PG.Core.GameFiles.ReadAllBytes(path));
        return copy;
    }

    /// <summary>Звук ролика — во временный .wav; null — в ролике нет звука или нет ffmpeg.</summary>
    private static string? Extract(string path)
    {
        if (VideoFiles.Program is not { } ffmpeg) return null;
        var wav = Path.Combine(Path.GetTempPath(), $"pg-video-{Environment.ProcessId}-{Math.Abs(path.GetHashCode())}.wav");
        try
        {
            using var run = Process.Start(new ProcessStartInfo(ffmpeg, ["-v", "error", "-nostdin", "-y", "-i", path, "-vn", "-ac", "2", "-ar", "48000", wav])
                { UseShellExecute = false, RedirectStandardError = true });
            if (run is null) return null;
            run.StandardError.ReadToEnd();
            run.WaitForExit();
            return run.ExitCode == 0 && File.Exists(wav) && new FileInfo(wav).Length > 64 ? wav : null;
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or IOException)
        {
            return null;
        }
    }

    public void Dispose() => Stop();

    private const string Html = """
        <style>
          #pg-cut { position: absolute; inset: 0; background: #000000; display: flex; align-items: center; justify-content: center }
        </style>
        <div id="pg-cut"><img id="pg-video"></div>
        """;
}
