using System.Text.Json;
using PG.Core;

namespace PG.Sounds;

/// <summary>Паспорт звука: файл рядом с ним, «музыка.mp3.meta». В нём метки петли, которые ставят в «Свойствах».</summary>
internal static class SoundMeta
{
    public static (float Start, float End) Loop(string path)
    {
        try
        {
            if (!GameFiles.Exists(path + ".meta")) return default;
            using var json = JsonDocument.Parse(GameFiles.ReadAllBytes(path + ".meta"));
            var c = new ComponentReader(json.RootElement);
            return (Math.Max(0, c.Float("loop_start", 0)), Math.Max(0, c.Float("loop_end", 0)));
        }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException)
        {
            return default;
        }
    }
}
