using System.Numerics;
using SDL;
using static SDL.SDL3;

namespace PG.Devices;

/// <summary>Подключённый геймпад.</summary>
public sealed record GamepadInfo(int Id, string Name, DeviceKind Kind);

/// <summary>
/// Геймпады через SDL3: любой приводится к одной раскладке, вид (Xbox, PlayStation…) SDL узнаёт сам.
/// Подключать и отключать можно на ходу. Играет тот, на котором нажали последним.
/// </summary>
public sealed unsafe class Gamepads : IDisposable
{
    private const float AxisMax = 32767f, WakePoint = .4f;

    private static readonly (SDL_GamepadButton Button, string Name)[] Buttons =
    [
        (SDL_GamepadButton.SDL_GAMEPAD_BUTTON_SOUTH, "Pad/South"), (SDL_GamepadButton.SDL_GAMEPAD_BUTTON_EAST, "Pad/East"),
        (SDL_GamepadButton.SDL_GAMEPAD_BUTTON_WEST, "Pad/West"), (SDL_GamepadButton.SDL_GAMEPAD_BUTTON_NORTH, "Pad/North"),
        (SDL_GamepadButton.SDL_GAMEPAD_BUTTON_LEFT_SHOULDER, "Pad/LeftShoulder"), (SDL_GamepadButton.SDL_GAMEPAD_BUTTON_RIGHT_SHOULDER, "Pad/RightShoulder"),
        (SDL_GamepadButton.SDL_GAMEPAD_BUTTON_LEFT_STICK, "Pad/LeftStickPress"), (SDL_GamepadButton.SDL_GAMEPAD_BUTTON_RIGHT_STICK, "Pad/RightStickPress"),
        (SDL_GamepadButton.SDL_GAMEPAD_BUTTON_START, "Pad/Start"), (SDL_GamepadButton.SDL_GAMEPAD_BUTTON_BACK, "Pad/Back"),
        (SDL_GamepadButton.SDL_GAMEPAD_BUTTON_DPAD_UP, "Pad/DPadUp"), (SDL_GamepadButton.SDL_GAMEPAD_BUTTON_DPAD_DOWN, "Pad/DPadDown"),
        (SDL_GamepadButton.SDL_GAMEPAD_BUTTON_DPAD_LEFT, "Pad/DPadLeft"), (SDL_GamepadButton.SDL_GAMEPAD_BUTTON_DPAD_RIGHT, "Pad/DPadRight"),
    ];

    private readonly Dictionary<SDL_JoystickID, nint> open = [];
    private readonly HashSet<SDL_JoystickID> here = [];
    private readonly List<SDL_JoystickID> gone = [];
    private SDL_JoystickID active;
    private readonly Joysticks joysticks = new();

    public Gamepads()
    {
        // игра читает геймпад, даже когда активно окно редактора
        SDL_SetHint(SDL_HINT_JOYSTICK_ALLOW_BACKGROUND_EVENTS, "1"u8);
        // окон SDL не открывает, а Ctrl+C оставляет программе
        SDL_SetHint(SDL_HINT_NO_SIGNAL_HANDLERS, "1"u8);
        Available = SDL_InitSubSystem(SDL_InitFlags.SDL_INIT_GAMEPAD);
        if (!Available) Console.Error.WriteLine($"PG: gamepads are not available: {SDL_GetError()}");
    }

    public bool Available { get; }

    public IReadOnlyList<GamepadInfo> Connected =>
        open.Select(p => new GamepadInfo((int)p.Key, SDL_GetGamepadName((SDL_Gamepad*)p.Value) ?? "", Kind((SDL_Gamepad*)p.Value))).ToList();

    /// <summary>Записать в снимок состояние геймпада, которым играют.</summary>
    public void Update(InputSnapshot now)
    {
        if (!Available) return;
        SDL_UpdateGamepads();
        joysticks.Update(now);              // джойстики и рули — отдельно: у них нет раскладки геймпада
        OpenNew();
        foreach (var (id, pad) in open)
            if (id != active && IsUsed((SDL_Gamepad*)pad)) active = id;
        if (!open.TryGetValue(active, out var current))
        {
            now.Clear("Pad/");
            if (now.Device != DeviceKind.Keyboard) now.Device = DeviceKind.Keyboard;
            active = default;
            foreach (var id in open.Keys)
            {
                active = id;
                break;
            }
            return;
        }
        Read((SDL_Gamepad*)current, now);
        if (IsUsed((SDL_Gamepad*)current)) now.Device = Kind((SDL_Gamepad*)current);
    }

    /// <summary>Вибрация геймпада, которым играют; сила от 0 до 1.</summary>
    public void Rumble(float low, float high, float seconds)
    {
        static ushort Power(float v) => (ushort)(Math.Clamp(v, 0f, 1f) * ushort.MaxValue);
        if (Available && open.TryGetValue(active, out var pad))
            SDL_RumbleGamepad((SDL_Gamepad*)pad, Power(low), Power(high), (uint)(Math.Clamp(seconds, 0f, 60f) * 1000));
    }

    private void OpenNew()
    {
        int count;
        var list = SDL_GetGamepads(&count);
        if (list is null) return;
        here.Clear();
        gone.Clear();
        for (int i = 0; i < count; i++)
        {
            here.Add(list[i]);
            if (open.ContainsKey(list[i])) continue;
            var pad = SDL_OpenGamepad(list[i]);
            if (pad is null) continue;
            open[list[i]] = (nint)pad;
            PadExtras.Open(pad);
        }
        SDL_free(list);
        foreach (var id in open.Keys)
            if (!here.Contains(id)) gone.Add(id);
        foreach (var id in gone)
        {
            SDL_CloseGamepad((SDL_Gamepad*)open[id]);
            open.Remove(id);
        }
    }

    private static void Read(SDL_Gamepad* pad, InputSnapshot now)
    {
        foreach (var (button, name) in Buttons) now.Set(name, SDL_GetGamepadButton(pad, button) ? 1f : 0f);
        now.Set("Pad/LeftTrigger", Axis(pad, SDL_GamepadAxis.SDL_GAMEPAD_AXIS_LEFT_TRIGGER));
        now.Set("Pad/RightTrigger", Axis(pad, SDL_GamepadAxis.SDL_GAMEPAD_AXIS_RIGHT_TRIGGER));
        now.Set("Pad/LeftStick", Stick(pad, SDL_GamepadAxis.SDL_GAMEPAD_AXIS_LEFTX, SDL_GamepadAxis.SDL_GAMEPAD_AXIS_LEFTY));
        now.Set("Pad/RightStick", Stick(pad, SDL_GamepadAxis.SDL_GAMEPAD_AXIS_RIGHTX, SDL_GamepadAxis.SDL_GAMEPAD_AXIS_RIGHTY));
        now.Set("Pad/DPad", new Vector2(now.Value("Pad/DPadRight") - now.Value("Pad/DPadLeft"), now.Value("Pad/DPadUp") - now.Value("Pad/DPadDown")));
        PadExtras.Read(pad, now, now.Vector("Pad/LeftStick"), now.Vector("Pad/RightStick"));
    }

    private static float Axis(SDL_Gamepad* pad, SDL_GamepadAxis axis) => Math.Clamp(SDL_GetGamepadAxis(pad, axis) / AxisMax, -1f, 1f);

    /// <summary>У SDL вверх — минус, в игре вверх — плюс.</summary>
    private static Vector2 Stick(SDL_Gamepad* pad, SDL_GamepadAxis x, SDL_GamepadAxis y) => new(Axis(pad, x), -Axis(pad, y));

    private static bool IsUsed(SDL_Gamepad* pad)
    {
        foreach (var (button, _) in Buttons.Concat(PadExtras.Buttons))
            if (SDL_GetGamepadButton(pad, button)) return true;
        for (var axis = SDL_GamepadAxis.SDL_GAMEPAD_AXIS_LEFTX; axis < SDL_GamepadAxis.SDL_GAMEPAD_AXIS_COUNT; axis++)
            if (MathF.Abs(Axis(pad, axis)) > WakePoint) return true;
        return false;
    }

    private static DeviceKind Kind(SDL_Gamepad* pad) => (SDL_GetGamepadName(pad) ?? "").Contains("Steam Deck", StringComparison.OrdinalIgnoreCase) ? DeviceKind.SteamDeck : SDL_GetRealGamepadType(pad) switch
    {
        SDL_GamepadType.SDL_GAMEPAD_TYPE_XBOX360 or SDL_GamepadType.SDL_GAMEPAD_TYPE_XBOXONE => DeviceKind.Xbox,
        SDL_GamepadType.SDL_GAMEPAD_TYPE_PS3 or SDL_GamepadType.SDL_GAMEPAD_TYPE_PS4 or SDL_GamepadType.SDL_GAMEPAD_TYPE_PS5 => DeviceKind.PlayStation,
        SDL_GamepadType.SDL_GAMEPAD_TYPE_NINTENDO_SWITCH_PRO or SDL_GamepadType.SDL_GAMEPAD_TYPE_NINTENDO_SWITCH_JOYCON_PAIR
            or SDL_GamepadType.SDL_GAMEPAD_TYPE_NINTENDO_SWITCH_JOYCON_LEFT or SDL_GamepadType.SDL_GAMEPAD_TYPE_NINTENDO_SWITCH_JOYCON_RIGHT => DeviceKind.Nintendo,
        _ => DeviceKind.Gamepad,
    };

    public void Dispose()
    {
        foreach (var pad in open.Values) SDL_CloseGamepad((SDL_Gamepad*)pad);
        open.Clear();
        joysticks.Dispose();
        if (Available) SDL_QuitSubSystem(SDL_InitFlags.SDL_INIT_GAMEPAD);
    }
}
