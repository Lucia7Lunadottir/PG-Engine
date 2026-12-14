namespace PG;

/// <summary>Как подписать кнопку игроку.</summary>
public static class ControlNames
{
    // кнопка: Xbox, PlayStation, Nintendo. На Nintendo A и B стоят наоборот
    private static readonly Dictionary<string, string[]> Pad = new()
    {
        ["South"] = ["A", "✕", "B"], ["East"] = ["B", "○", "A"], ["West"] = ["X", "□", "Y"], ["North"] = ["Y", "△", "X"],
        ["LeftShoulder"] = ["LB", "L1", "L"], ["RightShoulder"] = ["RB", "R1", "R"], ["LeftTrigger"] = ["LT", "L2", "ZL"], ["RightTrigger"] = ["RT", "R2", "ZR"],
        ["LeftStickPress"] = ["LS", "L3", "LS"], ["RightStickPress"] = ["RS", "R3", "RS"], ["Start"] = ["Menu", "Options", "+"], ["Back"] = ["View", "Create", "−"],
        ["DPadUp"] = ["↑", "↑", "↑"], ["DPadDown"] = ["↓", "↓", "↓"], ["DPadLeft"] = ["←", "←", "←"], ["DPadRight"] = ["→", "→", "→"],
        ["LeftStick"] = ["L", "L", "L"], ["RightStick"] = ["R", "R", "R"], ["DPad"] = ["✚", "✚", "✚"],
    };

    public static string Of(string path, DeviceKind device)
    {
        var name = path[(path.IndexOf('/') + 1)..];
        if (!path.StartsWith("Pad/", StringComparison.Ordinal))
            return path switch { "Mouse/Left" => "LMB", "Mouse/Right" => "RMB", "Mouse/Middle" => "MMB", _ => name };
        return Pad.TryGetValue(name, out var names) ? names[device switch { DeviceKind.PlayStation => 1, DeviceKind.Nintendo => 2, _ => 0 }] : name;
    }
}
