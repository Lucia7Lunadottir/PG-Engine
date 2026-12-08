namespace PG.Sounds;

/// <summary>Колонки. Открываются, когда понадобился первый звук. Одни на весь процесс.</summary>
public sealed unsafe class AudioDevice : IDisposable
{
    public const int Rate = 48000;

    private readonly float[] block = new float[2 * 4800];

    /// <summary>true — звук считается, но никуда не идёт: проверки и компьютер без колонок.</summary>
    public bool Silent { get; }

    /// <summary>Сколько насчитано в последнем Advance: для проверок.</summary>
    public float[] Heard { get; private set; } = [];

    public AudioDevice(bool silent)
    {
        Silent = silent || Native.pg_audio_open(0) == 0;
        if (Silent && Native.pg_audio_open(1) == 0) throw new InvalidOperationException("no audio");
    }

    /// <summary>Без колонок время звука двигаем сами.</summary>
    public void Advance(float seconds)
    {
        if (!Silent) return;
        int left = (int)(seconds * Rate);
        while (left > 0)
        {
            int part = Math.Min(left, block.Length / 2);
            fixed (float* to = block) Native.pg_audio_read(to, part);
            Heard = block[..(part * 2)];
            left -= part;
        }
    }

    /// <summary>false — всё замерло: пауза.</summary>
    public void Run(bool on) => Native.pg_audio_run(on ? 1 : 0);

    public void Dispose()
    {
        Voice.Forget();
        Native.pg_audio_close();
    }

    /// <summary>Картинка звука и его длина; null — файл не читается.</summary>
    public static (float[] Peaks, float Length, int Rate, int Channels)? Look(string path, int count)
    {
        var peaks = new float[count];
        int rate = 0, channels = 0;
        fixed (float* to = peaks)
        {
            float length = Native.pg_sound_peaks(path, to, count, &rate, &channels);
            return length > 0 ? (peaks, length, rate, channels) : null;
        }
    }
}
