using System.Diagnostics;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;

namespace PG.Editor.Core;

/// <summary>
/// Ролики — в кадры при сборке игры (перенос с editor core/video_pack.py; её 11.12: ffmpeg в игре не нужен). Каждый видеофайл
/// едет в игру как «ролик.mp4.pgvideo» (кадры JPEG) и «ролик.mp4.ogg» (звук). ffmpeg нужен только тому, кто собирает игру,
/// как инструмент — в игру он не попадает. Переведённое помнится в кэше по содержимому. Формат .pgvideo: «PGV1», ширина,
/// высота (int32), кадров в секунду (float32), число кадров (int32), начала кадров и конец последнего (int64), JPEG подряд.
/// </summary>
public static class VideoPack
{
    public static readonly string[] Suffixes = [".mp4", ".webm", ".mkv", ".mov", ".avi", ".ogv", ".m4v"];
    private const int Widest = 1280, Fastest = 30, Quality = 4, Version = 1;

    public static bool IsVideo(string path) => Suffixes.Contains(Path.GetExtension(path).ToLowerInvariant());

    /// <summary>ffmpeg / ffprobe у того, кто собирает игру; null — нет.</summary>
    public static string? Tool(string name) =>
        (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator).Select(d => Path.Combine(d, name)).FirstOrDefault(File.Exists);

    /// <summary>Размер кадров — как в движке (VideoStream.Open): шире 1280 не нужно.</summary>
    public static (int, int) Size(int width, int height) =>
        width > Widest ? (Widest, Math.Max(2, (int)Math.Round(height * (double)Widest / width / 2, MidpointRounding.ToEven) * 2)) : (width, height);

    private static (int Code, string Out) Run(string file, params string[] args)
    {
        var start = new ProcessStartInfo(file) { RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var a in args) start.ArgumentList.Add(a);
        using var process = Process.Start(start)!;
        var output = process.StandardOutput.ReadToEnd();
        process.StandardError.ReadToEnd();
        process.WaitForExit(3_600_000);
        return (process.ExitCode, output);
    }

    public static (int Width, int Height, double Rate) Probe(string path, string ffprobe)
    {
        var (_, output) = Run(ffprobe, "-v", "error", "-select_streams", "v:0", "-show_entries", "stream=width,height,r_frame_rate", "-of", "json", path);
        var stream = (JsonNode.Parse(output.Length > 0 ? output : "{}")?["streams"] as JsonArray)?.FirstOrDefault() as JsonObject ?? [];
        var rate = (Records.Text(stream["r_frame_rate"]) ?? "30/1").Split('/');
        double bottom = rate.Length > 1 && double.TryParse(rate[1], CultureInfo.InvariantCulture, out var b) ? b : 1;
        double fps = bottom != 0 ? double.Parse(rate[0], CultureInfo.InvariantCulture) / bottom : 30;
        if (Section.Number(stream["width"]) is not { } width || width == 0) throw new FormatException("build.video_unreadable");
        return ((int)width, (int)Section.Number(stream["height"])!, Math.Min(Math.Max(fps, 1), Fastest));
    }

    /// <summary>Перевести ролик: (путь .pgvideo, путь .ogg или null). Готовое из кэша — сразу.</summary>
    public static (string Frames, string? Sound) Pack(string source, string cache)
    {
        var (ffmpeg, ffprobe) = (Tool("ffmpeg"), Tool("ffprobe"));
        if (ffmpeg is null || ffprobe is null) throw new InvalidOperationException("build.video_no_ffmpeg");
        var digest = Convert.ToHexStringLower(SHA1.HashData([.. File.ReadAllBytes(source), .. Encoding.UTF8.GetBytes($"|{Version}|{Widest}|{Fastest}|{Quality}")]));
        string done = Path.Combine(cache, digest + ".pgvideo"), sound = Path.Combine(cache, digest + ".ogg");
        if (File.Exists(done)) return (done, File.Exists(sound) ? sound : null);
        Directory.CreateDirectory(cache);
        var (w, h, rate) = Probe(source, ffprobe);
        var (width, height) = Size(w, h);
        var work = Directory.CreateTempSubdirectory("pg-video").FullName;
        try
        {
            Run(ffmpeg, "-v", "error", "-nostdin", "-y", "-i", source, "-an", "-vf", $"scale={width}:{height},fps={rate.ToString("G6", CultureInfo.InvariantCulture)}",
                "-q:v", Quality.ToString(CultureInfo.InvariantCulture), "-f", "image2", Path.Combine(work, "%06d.jpg"));
            var frames = Directory.GetFiles(work, "*.jpg").Order(StringComparer.Ordinal).Select(File.ReadAllBytes).ToList();
            if (frames.Count == 0) throw new FormatException("build.video_unreadable");
            File.WriteAllBytes(done, FileOf(width, height, (float)rate, frames));
        }
        finally
        {
            Directory.Delete(work, true);
        }
        if (Run(ffmpeg, "-v", "error", "-nostdin", "-y", "-i", source, "-vn", "-c:a", "libvorbis", "-q:a", "4", sound).Code != 0) File.Delete(sound);    // звука нет — и не надо
        return (done, File.Exists(sound) ? sound : null);
    }

    public static byte[] FileOf(int width, int height, float rate, IReadOnlyList<byte[]> frames)
    {
        using var output = new MemoryStream();
        using var w = new BinaryWriter(output);
        w.Write("PGV1"u8);
        w.Write(width);
        w.Write(height);
        w.Write(rate);
        w.Write(frames.Count);
        long at = 20 + (frames.Count + 1) * 8L;
        foreach (var f in frames)
        {
            w.Write(at);
            at += f.Length;
        }
        w.Write(at);
        foreach (var f in frames) w.Write(f);
        w.Flush();
        return output.ToArray();
    }

    /// <summary>Файлы игры [(имя в игре, путь)]: ролики заменены на .pgvideo и .ogg, остальное как было.</summary>
    public static List<(string Name, string Path)> ConvertAll(IEnumerable<(string Name, string Path)> files, string cache)
    {
        var result = new List<(string, string)>();
        foreach (var (name, path) in files)
        {
            if (!IsVideo(path))
            {
                result.Add((name, path));
                continue;
            }
            var (frames, sound) = Pack(path, cache);
            result.Add((name + ".pgvideo", frames));
            if (sound is not null) result.Add((name + ".ogg", sound));
        }
        return result;
    }
}
