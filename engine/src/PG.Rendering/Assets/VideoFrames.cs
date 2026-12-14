using System.Diagnostics;
using System.Threading.Channels;

namespace PG.Rendering.Assets;

/// <summary>
/// Откуда видеопоток берёт кадры (RGBA, уже нужного размера). В редакторе — ffmpeg в своём процессе; в собранной игре —
/// кадры, которые сборка заранее положила в файл .pgvideo (её решение 11.12: ffmpeg в игре не нужен ни на какой системе).
/// Run идёт в своём потоке и кладёт кадры в очередь, пока они есть или пока не позвали Stop.
/// </summary>
public abstract class VideoFrames
{
    public abstract void Run(Channel<byte[]> queue, int width, int height);

    public abstract void Stop();

    /// <summary>Положить кадр, дождавшись места; false — очередь закрыли (видео остановили).</summary>
    protected static bool Put(Channel<byte[]> queue, byte[] frame)
    {
        if (!queue.Writer.WaitToWriteAsync().AsTask().GetAwaiter().GetResult()) return false;
        return queue.Writer.TryWrite(frame);
    }
}

/// <summary>Кадры от ffmpeg: так видео идёт в редакторе (ffmpeg у того, кто делает игру).</summary>
public sealed class FfmpegFrames(string ffmpeg, string path) : VideoFrames
{
    private Process? process;

    public override void Run(Channel<byte[]> queue, int width, int height)
    {
        try
        {
            process = Process.Start(new ProcessStartInfo(ffmpeg, ["-v", "error", "-nostdin", "-i", path, "-an", "-vf", $"scale={width}:{height}", "-pix_fmt", "rgba", "-f", "rawvideo", "-"])
                { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false });
            if (process is null) return;
            process.ErrorDataReceived += (_, _) => { };
            process.BeginErrorReadLine();
            var stream = process.StandardOutput.BaseStream;
            int size = width * height * 4;
            while (true)
            {
                var frame = new byte[size];
                int got = 0;
                while (got < size && stream.Read(frame, got, size - got) is var n and > 0) got += n;
                if (got < size || !Put(queue, frame)) break;
            }
        }
        catch (Exception e) when (e is IOException or ObjectDisposedException or ChannelClosedException or System.ComponentModel.Win32Exception or InvalidOperationException) { }
    }

    public override void Stop()
    {
        try
        {
            if (process is { HasExited: false }) process.Kill();
        }
        catch (InvalidOperationException) { }
        process?.Dispose();
        process = null;
    }
}

/// <summary>Кадры из .pgvideo: JPEG по одному, разбирает stb — так видео идёт в собранной игре.</summary>
public sealed class PackedFrames(PackedVideo video) : VideoFrames
{
    private volatile bool stopped;

    public override void Run(Channel<byte[]> queue, int width, int height)
    {
        stopped = false;
        try
        {
            for (int i = 0; i < video.Count && !stopped; i++)
            {
                var image = StbImageSharp.ImageResult.FromMemory(video.Frame(i), StbImageSharp.ColorComponents.RedGreenBlueAlpha);
                if (image.Width != width || image.Height != height || !Put(queue, image.Data)) break;
            }
        }
        catch (Exception e) when (e is ChannelClosedException or InvalidOperationException or ArgumentException) { }
    }

    public override void Stop() => stopped = true;
}

/// <summary>
/// Файл .pgvideo: «PGV1», ширина, высота, кадров в секунду, число кадров, где начинается каждый кадр (и конец последнего),
/// потом сами JPEG подряд. Пишет его сборка игры (editor/pg_editor/core/video_pack.py), звук лежит рядом: «ролик.mp4.ogg».
/// </summary>
public sealed class PackedVideo
{
    public const string Suffix = ".pgvideo";
    private readonly byte[] data;
    private readonly long[] starts;

    public int Width { get; }
    public int Height { get; }
    public float Rate { get; }
    public int Count => starts.Length - 1;
    public float Length => Count / Rate;

    private PackedVideo(byte[] data, int width, int height, float rate, long[] starts) => (this.data, Width, Height, Rate, this.starts) = (data, width, height, rate, starts);

    /// <summary>null — не .pgvideo или файл испорчен.</summary>
    public static PackedVideo? Read(byte[] data)
    {
        if (data.Length < 20 || data[0] != 'P' || data[1] != 'G' || data[2] != 'V' || data[3] != '1')
            return null;
        int width = BitConverter.ToInt32(data, 4), height = BitConverter.ToInt32(data, 8), count = BitConverter.ToInt32(data, 16);
        float rate = BitConverter.ToSingle(data, 12);
        if (width <= 0 || height <= 0 || rate <= 0 || count <= 0 || 20 + (count + 1) * 8L > data.Length)
            return null;
        var starts = new long[count + 1];
        for (int i = 0; i <= count; i++) starts[i] = BitConverter.ToInt64(data, 20 + i * 8);
        if (starts[^1] > data.Length || starts.Zip(starts.Skip(1)).Any(p => p.Second < p.First)) return null;
        return new PackedVideo(data, width, height, rate, starts);
    }

    public byte[] Frame(int i) => data[(int)starts[i]..(int)starts[i + 1]];
}
