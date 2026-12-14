using System.Globalization;
using System.Text.Json;

namespace PG;

/// <summary>Мелкие настройки игрока, как PlayerPrefs: громкость, язык. Записываются сразу.</summary>
public static class Prefs
{
    private static readonly Lock Gate = new();
    private static Dictionary<string, string> values = [];
    private static string? file;

    public static string GetString(string name, string otherwise = "")
    {
        lock (Gate) return values.GetValueOrDefault(name, otherwise);
    }

    public static void SetString(string name, string value)
    {
        lock (Gate)
        {
            if (values.TryGetValue(name, out var old) && old == value) return;
            values[name] = value;
            Save();
        }
    }

    public static float GetFloat(string name, float otherwise = 0) => float.TryParse(GetString(name), CultureInfo.InvariantCulture, out float value) ? value : otherwise;

    public static void SetFloat(string name, float value) => SetString(name, value.ToString(CultureInfo.InvariantCulture));

    public static int GetInt(string name, int otherwise = 0) => int.TryParse(GetString(name), CultureInfo.InvariantCulture, out int value) ? value : otherwise;

    public static void SetInt(string name, int value) => SetString(name, value.ToString(CultureInfo.InvariantCulture));

    public static bool HasKey(string name)
    {
        lock (Gate) return values.ContainsKey(name);
    }

    public static void DeleteKey(string name)
    {
        lock (Gate)
            if (values.Remove(name)) Save();
    }

    /// <summary>Папка, где лежат настройки (там же сохранения игры, SaveGame); null — нигде не хранить.</summary>
    internal static string? Folder
    {
        get
        {
            lock (Gate) return file is null ? null : Path.GetDirectoryName(file);
        }
    }

    /// <summary>Где лежат. null — нигде не хранить.</summary>
    internal static void Open(string? path)
    {
        lock (Gate)
        {
            (file, values) = (path, []);
            try
            {
                if (File.Exists(path))
                    values = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(path)) ?? [];
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
            {
                Console.Error.WriteLine($"prefs: {e.Message}");
            }
        }
    }

    private static void Save()
    {
        if (file is null) return;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            // сначала рядом, потом на место: выключили компьютер посреди записи — старое цело
            File.WriteAllText(file + ".new", JsonSerializer.Serialize(values));
            File.Move(file + ".new", file, true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Console.Error.WriteLine($"prefs: {e.Message}");
        }
    }
}
