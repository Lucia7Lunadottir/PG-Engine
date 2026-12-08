using System.Runtime.InteropServices;

namespace PG.Sounds;

/// <summary>Вызовы engine/native/pg_audio.c. Порядок полей обязан совпадать.</summary>
internal static unsafe partial class Native
{
    private const string Library = "pgaudio";

    [StructLayout(LayoutKind.Sequential)]
    public struct BusDesc { public float Volume, Lowpass, Highpass, Echo, EchoTime, Chorus, Reverb, Size, Damp; }

    [StructLayout(LayoutKind.Sequential)]
    public struct VoiceDesc { public float Left, Right, Mono, Pitch, Open; public int Loop; }

    [LibraryImport(Library)] public static partial int pg_audio_open(int silent);
    [LibraryImport(Library)] public static partial void pg_audio_close();
    [LibraryImport(Library)] public static partial void pg_audio_run(int on);
    [LibraryImport(Library)] public static partial void pg_audio_read(float* to, int frames);
    [LibraryImport(Library)] public static partial int pg_bus_add(int parent);
    [LibraryImport(Library)] public static partial void pg_bus_set(int bus, BusDesc* d);
    [LibraryImport(Library)] public static partial float pg_bus_peak(int bus);
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)] public static partial int pg_voice_add(string path, int bus, int stream);
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)] public static partial int pg_sound_memory(string name, byte* data, int size);
    [LibraryImport(Library)] public static partial void pg_voice_remove(int voice);
    [LibraryImport(Library)] public static partial void pg_voice_set(int voice, VoiceDesc* d);
    [LibraryImport(Library)] public static partial void pg_voice_play(int voice, int on);
    [LibraryImport(Library)] public static partial void pg_voice_seek(int voice, float seconds);
    [LibraryImport(Library)] public static partial void pg_voice_loop(int voice, float start, float end);
    [LibraryImport(Library)] public static partial int pg_voice_state(int voice);
    [LibraryImport(Library)] public static partial float pg_voice_time(int voice, float* length);
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)] public static partial float pg_sound_peaks(string path, float* to, int count, int* rate, int* channels);
}
