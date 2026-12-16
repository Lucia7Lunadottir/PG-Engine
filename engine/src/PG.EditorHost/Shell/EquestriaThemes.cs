using System.Text.Json.Nodes;

namespace PG.EditorHost.Shell;

/// <summary>
/// Тема персонажа Equestria OS — перенос с equestria_kit (themes.py, character_store.py, palette.py), чтобы редактор на C#
/// был в тех же цветах, что на Qt. Те же файлы и правила:
/// выбор приложения (~/.config/equestria-os/app-themes/&lt;app&gt;.json) или «как в системе» — персонаж из переключателя
/// (~/.local/share/EquestriaOS/Themes/state.json); персонажи — characters.d (системные и правки пользователя) и старый
/// characters.json; палитра — спроектированная у встроенных, выведенная из цветов Konsole у своих, поверх — UiPalette;
/// ещё темы из /usr/share/equestria-os/themes и ~/.config/equestria-os/themes. Нет ничего — Catppuccin Mocha.
/// </summary>
public static class EquestriaThemes
{
    private static readonly string[] Keys = ["base", "mantle", "crust", "surface0", "surface1", "surface2", "text", "subtext", "accent", "green", "red", "yellow"];
    private static readonly string[] PalKeys = [.. Keys, "accent2"];
    private const string Fallback = "#1e1e2e #181825 #11111b #313244 #45475a #585b70 #cdd6f4 #a6adc8 #cba6f7 #a6e3a1 #f38ba8 #f9e2af", DefaultName = "Catppuccin Mocha";

    private static readonly Dictionary<string, string> Designed = new()
    {
        ["sunset"] = "#1d1416 #171012 #100b0c #2b1d20 #38262a #4c3338 #fbeeea #d0aeab #ffcf33 #9fd67a #ff4d6d #ffe066 #ff5a4a",
        ["twilight"] = "#17141f #120f19 #0c0a12 #241f30 #302940 #433a57 #efe9fb #b5a9cc #b48cf0 #8fd9a8 #ff6b7f #f6d67a #e8689f",
        ["rainbow"] = "#121820 #0e131a #090d12 #1c2530 #263241 #354559 #eaf5ff #a6bdd1 #5cc2f2 #7ad98a #ff6464 #ffb648 #ffd75e",
        ["rarity"] = "#15141b #111016 #0b0a0f #211f2b #2c2939 #3e3a50 #f6f5fb #b9b6cc #9d8cf0 #8edcb2 #ff7a9a #f2df9a #6fd0f5",
        ["pinkie"] = "#1c1219 #170f14 #10090e #2b1c26 #382532 #4c3445 #fdedf5 #cfa9bd #f45ea6 #8fe0a6 #ff5c5c #ffd86b #68c8f0",
        ["applejack"] = "#1b1710 #16130d #0f0d09 #2a2418 #362e1f #4a402c #fdf3dc #cbb78f #f39a3d #8ccf5a #e0503f #ffe08a #8ccf5a",
        ["fluttershy"] = "#161a15 #121511 #0c0f0b #222820 #2d352a #3f4a3b #f6faee #b6c4ad #f4a6c8 #a8dc8a #ff7a8a #fbe58a #6fd3c7",
    };
    private static readonly Dictionary<string, (string Key, double Low, double High, string Usual)> Status = new()
    {
        ["green"] = ("green", 85, 165, "#a6e3a1"), ["red"] = ("red", 345, 375, "#f38ba8"), ["yellow"] = ("yellow", 40, 66, "#f9e2af"),
    };

    private static string Home => Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
    private static string Config => Path.Combine(Environment.GetEnvironmentVariable("XDG_CONFIG_HOME") is { Length: > 0 } c ? c : Path.Combine(Home, ".config"), "equestria-os");
    private static string UserDir => Path.Combine(Home, ".local", "share", "EquestriaOS", "Themes");
    private const string SystemDir = "/opt/equestria-os/equestria-os-character-theme";

    /// <summary>Цвета темы этого приложения (app — как имя приложения у Qt: «pg-engine»): роль → «#rrggbb».</summary>
    public static Dictionary<string, string> Current(string app)
    {
        var palettes = All();
        var own = Read(Path.Combine(Config, "app-themes", app + ".json")) is JsonObject choice ? (string?)choice["theme"] : null;
        string name = own is { Length: > 0 } && palettes.ContainsKey(own) ? own : SystemName(palettes);
        return palettes.GetValueOrDefault(name) ?? palettes[DefaultName];
    }

    private static string SystemName(Dictionary<string, Dictionary<string, string>> palettes)
    {
        var active = (string?)(Read(Path.Combine(UserDir, "state.json")) as JsonObject)?["active_character"];
        var c = Characters().FirstOrDefault(x => (string?)x["Id"] == active);
        var name = c is null ? (string?)(Read(Path.Combine(Config, "theme.json")) as JsonObject)?["theme"] : (string?)c["DisplayName"] ?? (string?)c["Id"];
        return name is { Length: > 0 } && palettes.ContainsKey(name) ? name : DefaultName;
    }

    /// <summary>Все темы по порядку источников, как ThemeRegistry: запасная, персонажи, системные, свои (поздние перекрывают).</summary>
    private static Dictionary<string, Dictionary<string, string>> All()
    {
        var fallback = Keys.Zip(Fallback.Split(' ')).ToDictionary(p => p.First, p => p.Second);
        var all = new Dictionary<string, Dictionary<string, string>> { [DefaultName] = fallback };
        foreach (var c in Characters())
            if (PaletteOf(c, fallback) is { } colors) all[(string?)c["DisplayName"] ?? (string)c["Id"]!] = colors;
        foreach (var folder in new[] { "/usr/share/equestria-os/themes", Path.Combine(Config, "themes") })
            if (Directory.Exists(folder))
                foreach (var file in Directory.GetFiles(folder, "*.json").Order(StringComparer.Ordinal))
                    if (Read(file) is JsonObject data)
                        all[(string?)data["name"] is { Length: > 0 } n ? n : Path.GetFileNameWithoutExtension(file)] = Merge(fallback, data["colors"] as JsonObject ?? data);
        return all;
    }

    private static Dictionary<string, string> Merge(Dictionary<string, string> fallback, JsonObject colors)
    {
        var merged = new Dictionary<string, string>(fallback);
        foreach (var (k, v) in colors)
            if ((Keys.Contains(k) || k.StartsWith("day_", StringComparison.Ordinal)) && (v as JsonValue)?.TryGetValue<string>(out var s) == true && IsHex(s!)) merged[k] = s!;
        return merged;
    }

    private static JsonNode? Read(string path)
    {
        try { return File.Exists(path) ? JsonNode.Parse(File.ReadAllText(path)) : null; }
        catch (Exception e) when (e is IOException or System.Text.Json.JsonException or UnauthorizedAccessException) { return null; }
    }

    // --- персонажи (character_store.py) -------------------------------------------------------------
    private static List<JsonObject> Legacy(string path) =>
        Read(path) is JsonObject d && d["Characters"] is JsonArray list ? [.. list.OfType<JsonObject>().Where(c => c["Id"] is not null)] : [];

    private static List<JsonObject> Dropins(string folder) => !Directory.Exists(folder) ? [] :
        [.. Directory.GetFiles(folder, "*.json").Order(StringComparer.Ordinal).Select(Read).OfType<JsonObject>().Where(c => c["Id"] is not null)];

    private static JsonObject MergeLayers(params JsonObject?[] layers)
    {
        var merged = new JsonObject();
        foreach (var layer in layers)
            foreach (var (k, v) in layer ?? []) merged[k] = v?.DeepClone();
        foreach (var k in merged.Where(p => p.Value is null || p.Key == "Deleted").Select(p => p.Key).ToList()) merged.Remove(k);
        return merged;
    }

    private static List<JsonObject> Characters()
    {
        var system = new Dictionary<string, JsonObject>();
        foreach (var e in Legacy(Path.Combine(SystemDir, "characters.json")).Concat(Dropins(Path.Combine(SystemDir, "characters.d"))))
            system[(string)e["Id"]!] = MergeLayers(system.GetValueOrDefault((string)e["Id"]!), e);
        var legacyUser = Read(Path.Combine(UserDir, "characters.json")) is JsonObject ? Legacy(Path.Combine(UserDir, "characters.json")) : null;
        var legacyById = (legacyUser ?? []).ToDictionary(e => (string)e["Id"]!);
        var dropins = Dropins(Path.Combine(UserDir, "characters.d")).GroupBy(e => (string)e["Id"]!).ToDictionary(g => g.Key, g => g.Last());
        var deleted = dropins.Where(d => d.Value["Deleted"] is JsonValue v && v.GetValue<bool>()).Select(d => d.Key).ToHashSet();
        if (legacyUser is not null)
            foreach (var id in system.Keys.Where(id => Designed.ContainsKey(id) && !legacyById.ContainsKey(id))) deleted.Add(id);
        var ids = system.Keys.Concat(legacyById.Keys.Where(i => !system.ContainsKey(i))).Concat(dropins.Keys.Where(i => !system.ContainsKey(i) && !legacyById.ContainsKey(i)));
        return [.. ids.Where(id => !deleted.Contains(id)).Select(id => MergeLayers(system.GetValueOrDefault(id), legacyById.GetValueOrDefault(id), dropins.GetValueOrDefault(id)))];
    }

    // --- палитра персонажа (themes.py CharacterThemes) -------------------------------------------------
    private static Dictionary<string, string>? PaletteOf(JsonObject c, Dictionary<string, string> fallback)
    {
        var id = (string?)c["Id"] ?? "";
        Dictionary<string, string>? pal = Designed.TryGetValue(id, out var designed)
            ? PalKeys.Zip(designed.Split(' ')).ToDictionary(p => p.First, p => p.Second)
            : Derived(c);
        if (id == "pinkie" && pal is not null) pal["accent_text"] = "#f7b6d4";
        if (c["UiPalette"] is JsonObject own && own.Count > 0)
        {
            pal = new Dictionary<string, string>(pal ?? fallback);
            foreach (var (k, v) in own)
                if ((PalKeys.Contains(k) || k.EndsWith("_text", StringComparison.Ordinal)) && (v as JsonValue)?.TryGetValue<string>(out var s) == true && IsHex(s!)) pal[k] = s!;
        }
        return pal;
    }

    private static Dictionary<string, string>? Derived(JsonObject c)
    {
        var k = c["KonsoleTheme"] as JsonObject ?? [];
        string? bg = Rgb(k["Background"]), fg = Rgb(k["Foreground"]), acc = Rgb(c["AccentColor"]);
        if (bg is null || fg is null || acc is null) return null;
        bg = Desaturate(bg, .55);
        var ansi = k.Where(p => p.Key.StartsWith("Color", StringComparison.Ordinal)).Select(p => Rgb(p.Value)).ToList();
        var status = Status.ToDictionary(s => s.Key, s => ansi.FirstOrDefault(h => h is not null && Fits(h, s.Value.Low, s.Value.High)) ?? s.Value.Usual);
        var second = Second(acc, ansi) ?? Mix(acc, fg, .40);
        var (primary, brand) = (acc, second);
        if (HueGap(acc, status["red"]) < 25 && HueGap(second, status["red"]) > 25) (primary, brand) = (second, acc);
        string Surface(double kf, double ka) => Mix(Mix(bg, fg, kf), primary, ka);
        var pal = new Dictionary<string, string>
        {
            ["base"] = bg, ["mantle"] = Mix(bg, "#000000", .18), ["crust"] = Mix(bg, "#000000", .35), ["surface0"] = Surface(.06, .04), ["surface1"] = Surface(.11, .05),
            ["surface2"] = Surface(.20, .07), ["text"] = fg, ["subtext"] = Mix(fg, bg, .22), ["accent"] = primary, ["accent2"] = brand,
        };
        foreach (var (key, value) in status) pal[key] = value;
        return pal;
    }

    private static string? Second(string acc, List<string?> ansi)
    {
        double ah = Hls(acc).H;
        string? best = null;
        double bestSat = .45;
        foreach (var h in ansi)
        {
            if (h is null) continue;
            var (hue, light, sat) = Hls(h);
            double d = Math.Abs(hue - ah) % 360;
            if (Math.Min(d, 360 - d) > 25 && light is > .35 and < .85 && sat > bestSat) (best, bestSat) = (h, sat);
        }
        return best;
    }

    private static bool Fits(string h, double lo, double hi)
    {
        var (hue, light, sat) = Hls(h);
        return sat > .45 && light is > .3 and < .85 && (lo <= hue && hue <= hi || lo <= hue + 360 && hue + 360 <= hi);
    }

    // --- цвета ------------------------------------------------------------------------------------------
    private static bool IsHex(string v) => v.StartsWith('#') && v.Length is 4 or 7 or 9 && v[1..].All(Uri.IsHexDigit);

    private static string? Rgb(JsonNode? node)
    {
        if ((node as JsonValue)?.TryGetValue<string>(out var v) != true) return null;
        v = v!.Trim();
        if (v.StartsWith('#')) return IsHex(v) ? v.ToLowerInvariant() : null;
        var parts = v.Split(',');
        if (parts.Length < 3 || !parts.Take(3).All(p => int.TryParse(p.Trim(), out _))) return null;
        return "#" + string.Concat(parts.Take(3).Select(p => Math.Clamp(int.Parse(p.Trim()), 0, 255).ToString("x2")));
    }

    private static (int R, int G, int B) Parts(string h) => (Convert.ToInt32(h[1..3], 16), Convert.ToInt32(h[3..5], 16), Convert.ToInt32(h[5..7], 16));

    private static string Mix(string a, string b, double k)
    {
        var (ar, ag, ab) = Parts(a);
        var (br, bg, bb) = Parts(b);
        static int R(double x) => (int)Math.Round(x, MidpointRounding.ToEven);
        return $"#{R(ar + (br - ar) * k):x2}{R(ag + (bg - ag) * k):x2}{R(ab + (bb - ab) * k):x2}";
    }

    /// <summary>Оттенок (градусы), светлота, насыщенность — как colorsys.rgb_to_hls.</summary>
    private static (double H, double L, double S) Hls(string h)
    {
        var (r8, g8, b8) = Parts(h);
        double r = r8 / 255.0, g = g8 / 255.0, b = b8 / 255.0, max = Math.Max(r, Math.Max(g, b)), min = Math.Min(r, Math.Min(g, b)), l = (max + min) / 2;
        if (max == min) return (0, l, 0);
        double d = max - min, s = l <= .5 ? d / (max + min) : d / (2 - max - min);
        double rc = (max - r) / d, gc = (max - g) / d, bc = (max - b) / d;
        double hue = r == max ? bc - gc : g == max ? 2 + rc - bc : 4 + gc - rc;
        return ((hue / 6 % 1 + 1) % 1 * 360, l, s);
    }

    private static double HueGap(string a, string b)
    {
        double d = Math.Abs(Hls(a).H - Hls(b).H) % 360;
        return Math.Min(d, 360 - d);
    }

    private static string Desaturate(string h, double k)
    {
        var (hue, l, s) = Hls(h);
        s *= 1 - k;
        double V(double m1, double m2, double t)
        {
            t = (t % 1 + 1) % 1;
            return t < 1 / 6.0 ? m1 + (m2 - m1) * t * 6 : t < .5 ? m2 : t < 2 / 3.0 ? m1 + (m2 - m1) * (2 / 3.0 - t) * 6 : m1;
        }
        double hh = hue / 360, m2 = l <= .5 ? l * (1 + s) : l + s - l * s, m1 = 2 * l - m2;
        double r = s == 0 ? l : V(m1, m2, hh + 1 / 3.0), g = s == 0 ? l : V(m1, m2, hh), b = s == 0 ? l : V(m1, m2, hh - 1 / 3.0);
        static int R(double x) => Math.Clamp((int)Math.Round(x * 255, MidpointRounding.ToEven), 0, 255);
        return $"#{R(r):x2}{R(g):x2}{R(b):x2}";
    }
}
