using System.Diagnostics;
using System.Globalization;
using System.Threading.Channels;
using Stride.Graphics;

namespace PG.Rendering.Assets;

/// <summary>
/// Видео как живая картинка: файл разбирает ffmpeg в своём процессе, а мы кладём свежий кадр в одну и ту же текстуру.
/// Поэтому видео годится везде, где годится картинка: текстура материала (телевизор в сцене), &lt;img&gt; на странице.
/// ffmpeg ищется рядом с движком (папка Engine собранной игры), потом в системе. Нет его — видео не показывается, в консоли одно предупреждение.
/// </summary>
public sealed class VideoFiles(GraphicsDevice device, Func<string, string?> find) : IDisposable
{
    public static readonly string[] Suffixes = [".mp4", ".webm", ".mkv", ".mov", ".avi", ".ogv", ".m4v"];

    private readonly Dictionary<string, VideoStream?> streams = [];
    private bool warned;

    public static bool Is(string name) => Suffixes.Any(s => name.EndsWith(s, StringComparison.OrdinalIgnoreCase));

    /// <summary>Текстура видео; null — не видео или его не прочитать.</summary>
    public Texture? Picture(string name) => Is(name) ? Get(name)?.Texture : null;

    /// <summary>Идущее видео файла; начинается при первом же вопросе и идёт по кругу, пока его не остановят.</summary>
    public VideoStream? Get(string name)
    {
        if (streams.TryGetValue(name, out var known) && known is not { Broken: true }) return known;
        known?.Dispose();
        VideoStream? made = null;
        if (find(name + PackedVideo.Suffix) is { } packed && PackedVideo.Read(PG.Core.GameFiles.ReadAllBytes(packed)) is { } video)
            return streams[name] = VideoStream.Open(device, video);       // собранная игра: кадры готовы, ffmpeg не нужен
        if (find(name) is { } found && Real(found) is { } path)
        {
            if (Program is { } ffmpeg) made = VideoStream.Open(device, ffmpeg, path);
            else if (!warned)
            {
                warned = true;
                Console.WriteLine("[Warning] Video: ffmpeg not found — put it next to the engine or install it");
            }
        }
        return streams[name] = made;
    }

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, string?> sounds = new();

    public static bool IsVideo(string name) => Suffixes.Any(s => name.EndsWith(s, StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// Звук ролика — во временный .wav (один раз на файл), чтобы его играл обычный звук движка: ролик в Clip у AudioSource —
    /// телевизор звучит в 3D от себя (её список 09.12). null — в ролике нет звука или нет ffmpeg.
    /// </summary>
    /// <summary>
    /// Звук ролика по имени: в собранной игре — «ролик.mp4.ogg», который положила сборка; в редакторе — через ffmpeg.
    /// </summary>
    public string? SoundOf(string name) => find(name + ".ogg") is { } ogg ? Real(ogg) : find(name) is { } path ? AudioOf(path) : null;

    public static string? AudioOf(string path) => sounds.GetOrAdd(path, static p => Real(p) is { } real ? Extract(real) : null);

    private static string? Extract(string path)
    {
        if (Program is not { } ffmpeg) return null;
        var wav = Path.Combine(Path.GetTempPath(), $"pg-video-{Environment.ProcessId}-{Convert.ToHexString(System.Security.Cryptography.SHA1.HashData(System.Text.Encoding.UTF8.GetBytes(path)))[..12]}.wav");
        try
        {
            using var run = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(ffmpeg, ["-v", "error", "-nostdin", "-y", "-i", path, "-vn", "-ac", "2", "-ar", "48000", wav])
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

    /// <summary>
    /// Путь, который откроет ffmpeg. В защищённой сборке файл зашифрован внутри Game.pgpack: кладём его копию во временную папку.
    /// </summary>
    private static string? Real(string path)
    {
        if (!PG.Core.GameFiles.IsPacked(path)) return File.Exists(path) ? path : null;
        var copy = Path.Combine(Path.GetTempPath(), $"pg-video-{Environment.ProcessId}", Path.GetFileName(path));
        if (!File.Exists(copy))
        {
            Directory.CreateDirectory(Path.GetDirectoryName(copy)!);
            File.WriteAllBytes(copy, PG.Core.GameFiles.ReadAllBytes(path));
        }
        return copy;
    }

    /// <summary>Раз в кадр: свежие кадры — в текстуры. delta — настоящее время.</summary>
    public void Step(CommandList commands, float delta)
    {
        foreach (var stream in streams.Values) stream?.Step(commands, delta);
    }

    /// <summary>Начать файл сначала.</summary>
    public void Restart(string name)
    {
        if (streams.Remove(name, out var old)) old?.Dispose();
    }

    public void Dispose()
    {
        foreach (var stream in streams.Values) stream?.Dispose();
        streams.Clear();
    }

    private static string? program;

    /// <summary>Где ffmpeg: рядом с движком или в системе.</summary>
    public static string? Program => program ??= Locate("ffmpeg");

    internal static string? Locate(string name)
    {
        var exe = OperatingSystem.IsWindows() ? name + ".exe" : name;
        var near = Path.Combine(AppContext.BaseDirectory, exe);
        if (File.Exists(near)) return near;
        foreach (var folder in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator))
            if (folder.Length > 0 && File.Exists(Path.Combine(folder, exe))) return Path.Combine(folder, exe);
        return null;
    }
}

/// <summary>Одно идущее видео. Кадры даёт источник (VideoFrames) в своём потоке; главный берёт тот, что подходит по времени.</summary>
public sealed class VideoStream : IDisposable
{
    private const int Widest = 1280, Ahead = 4;

    private readonly VideoFrames source;
    private Channel<byte[]> frames = Channel.CreateBounded<byte[]>(Ahead);       // у каждого круга своя очередь
    private float time;
    private int shown = -1;

    private VideoStream(VideoFrames source, int width, int height, float rate, float length, Texture texture)
    {
        (this.source, Width, Height, Rate, Length, Texture) = (source, width, height, rate, length, texture);
        Start();
    }

    public int Width { get; }
    public int Height { get; }
    public float Rate { get; }

    /// <summary>Секунд; 0 — неизвестно.</summary>
    public float Length { get; }

    public Texture Texture { get; }

    /// <summary>По кругу (телевизор) или один раз (ролик).</summary>
    public bool Loop { get; set; } = true;

    /// <summary>Дошло до конца (у видео без круга).</summary>
    public bool Ended { get; private set; }

    /// <summary>Источник кадров не запустился.</summary>
    public bool Broken { get; private set; }

    public float Time => time;

    /// <summary>Видео через ffmpeg (редактор): размер, частота и длина — у ffprobe.</summary>
    public static VideoStream? Open(GraphicsDevice device, string ffmpeg, string path)
    {
        if (Probe(ffmpeg, path) is not { } about) return null;
        int width = about.Width, height = about.Height;
        if (width > Widest)
            (width, height) = (Widest, Math.Max(2, (int)MathF.Round(height * (float)Widest / width / 2) * 2));
        var texture = Texture.New2D(device, width, height, PixelFormat.R8G8B8A8_UNorm_SRgb, TextureFlags.ShaderResource);
        return new VideoStream(new FfmpegFrames(ffmpeg, path), width, height, about.Rate, about.Length, texture);
    }

    /// <summary>Видео из .pgvideo (собранная игра): кадры уже нужного размера, ffmpeg не нужен.</summary>
    public static VideoStream Open(GraphicsDevice device, PackedVideo video)
    {
        var texture = Texture.New2D(device, video.Width, video.Height, PixelFormat.R8G8B8A8_UNorm_SRgb, TextureFlags.ShaderResource);
        return new VideoStream(new PackedFrames(video), video.Width, video.Height, video.Rate, video.Length, texture);
    }

    /// <summary>Размер, кадров в секунду и длина — у ffprobe рядом с ffmpeg.</summary>
    private static (int Width, int Height, float Rate, float Length)? Probe(string ffmpeg, string path)
    {
        var probe = Path.Combine(Path.GetDirectoryName(ffmpeg) ?? "", OperatingSystem.IsWindows() ? "ffprobe.exe" : "ffprobe");
        if (!File.Exists(probe)) probe = VideoFiles.Locate("ffprobe") ?? probe;
        try
        {
            using var run = Process.Start(new ProcessStartInfo(probe, ["-v", "error", "-select_streams", "v:0", "-show_entries", "stream=width,height,r_frame_rate:format=duration", "-of", "default=nw=1", path])
                { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false });
            if (run is null) return null;
            var lines = run.StandardOutput.ReadToEnd().Split('\n', StringSplitOptions.TrimEntries).Where(l => l.Contains('=')).ToDictionary(l => l[..l.IndexOf('=')], l => l[(l.IndexOf('=') + 1)..]);
            run.WaitForExit(5000);
            if (!int.TryParse(lines.GetValueOrDefault("width"), out int w) || !int.TryParse(lines.GetValueOrDefault("height"), out int h) || w <= 0 || h <= 0)
                return null;
            var rate = lines.GetValueOrDefault("r_frame_rate", "30/1").Split('/');
            float fps = rate.Length == 2 && float.TryParse(rate[0], CultureInfo.InvariantCulture, out var a) && float.TryParse(rate[1], CultureInfo.InvariantCulture, out var b) && b > 0 ? a / b : 30;
            float.TryParse(lines.GetValueOrDefault("duration", "0"), CultureInfo.InvariantCulture, out var length);
            return (w, h, Math.Clamp(fps, 1, 240), length);
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or IOException or InvalidOperationException)
        {
            return null;
        }
    }

    private void Start()
    {
        var (queue, from) = (frames, source);
        new Thread(() =>
        {
            from.Run(queue, Width, Height);
            queue.Writer.TryComplete();
        }) { IsBackground = true, Name = "video" }.Start();       // кадры готовит свой поток, пока главный рисует
    }

    /// <summary>Кадр, которому пора: берём из очереди всё до него, показываем последний.</summary>
    public void Step(CommandList commands, float delta)
    {
        if (Ended || Broken) return;
        time += Math.Max(0, delta);
        int wanted = (int)(time * Rate);
        byte[]? newest = null;
        while (shown < wanted && frames.Reader.TryRead(out var frame))
        {
            newest = frame;
            shown++;
        }
        if (newest is not null) Texture.SetData(commands, newest);
        if (frames.Reader.Completion.IsCompleted && shown < wanted) Finished();
    }

    private void Finished()
    {
        if (!Loop)
        {
            Ended = true;
            return;
        }
        source.Stop();
        (time, shown) = (0, -1);
        frames.Writer.TryComplete();
        frames = Channel.CreateBounded<byte[]>(Ahead);
        Start();                        // по кругу: с начала
    }

    public void Dispose()
    {
        frames.Writer.TryComplete();
        source.Stop();
        Texture.Dispose();
    }
}
