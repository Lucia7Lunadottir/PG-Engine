using System.Text;
using System.Text.Json;
using Silk.NET.SDL;
using Window = Stride.Graphics.SDL.Window;

namespace PG.EditorHost;

/// <summary>Окно собранной игры: клавиши и мышь. Клавиши — по месту на клавиатуре, поэтому русская раскладка не мешает.</summary>
public sealed unsafe class PlayerWindow
{
    private static readonly Dictionary<int, string> Names = Build();
    private static readonly Dictionary<string, string> Typed = new() { ["Backspace"] = "Backspace", ["Delete"] = "Delete", ["Left"] = "Left", ["Right"] = "Right", ["Home"] = "Home", ["End"] = "End", ["Enter"] = "Enter", ["Escape"] = "Escape" };

    private readonly Window window;
    private readonly SortedSet<string> held = [];
    private readonly Queue<string[]> states = new();        // нажатия между кадрами: быстрый щелчок не должен пропасть
    private readonly List<string> typed = [];
    private readonly StringBuilder text = new();
    private float dx, dy, wheel;
    private (float X, float Y) mouse;
    private bool caught, focused = true, changed;

    public PlayerWindow(Window window)
    {
        this.window = window;
        window.KeyDownActions += e => Key((int)e.Keysym.Scancode, true, e.Repeat != 0, (e.Keysym.Mod & 0x300) != 0);
        window.KeyUpActions += e => Key((int)e.Keysym.Scancode, false, false, false);
        window.PointerButtonPressActions += e => Press(Button(e.Button), true);
        window.PointerButtonReleaseActions += e => Press(Button(e.Button), false);
        window.MouseMoveActions += e =>
        {
            (dx, dy, changed) = (dx + e.Xrel, dy + e.Yrel, true);
            mouse = (e.X, e.Y);
        };
        window.MouseWheelActions += e => (wheel, changed) = (wheel + e.Y, true);
        window.TextInputActions += e => (_, changed) = (text.Append(Read(e)), true);
        window.FocusLostActions += _ => Leave();
        window.FocusGainedActions += _ => focused = true;
    }

    /// <summary>Alt+Enter: во весь экран и обратно.</summary>
    public event Action? FullscreenAsked;

    private static string Read(TextInputEvent e) => Encoding.UTF8.GetString(System.Runtime.InteropServices.MemoryMarshal.CreateReadOnlySpanFromNullTerminated(e.Text));

    private static string Button(int number) => number switch { 1 => "Mouse/Left", 2 => "Mouse/Middle", 3 => "Mouse/Right", _ => $"Mouse/Button{number}" };

    private void Key(int code, bool down, bool repeat, bool alt)
    {
        if (!Names.TryGetValue(code, out var name)) return;
        if (down && Typed.TryGetValue(name, out var known))
        {
            typed.Add(known);
            changed = true;
        }
        if (repeat) return;
        if (down && alt && name == "Enter") FullscreenAsked?.Invoke();
        else Press($"Key/{name}", down);
    }

    private void Press(string name, bool down)
    {
        if (down ? !held.Add(name) : !held.Remove(name)) return;
        states.Enqueue([.. held]);
        changed = true;
    }

    /// <summary>Ушли из окна — ничего не залипло.</summary>
    private void Leave()
    {
        held.Clear();
        states.Enqueue([]);
        (focused, changed) = (false, true);
    }

    /// <summary>Мышь крутит камерой: спрятать и не выпускать.</summary>
    public void Catch(bool wanted)
    {
        wanted &= focused;
        if (wanted == caught) return;
        caught = wanted;
        Window.SDL.SetRelativeMouseMode(wanted ? SdlBool.True : SdlBool.False);
        changed = true;
    }

    /// <summary>Что нажато, тем же сообщением, что от редактора; null — с прошлого раза ничего не менялось.</summary>
    public JsonElement? Pressed()
    {
        if (!changed && states.Count == 0) return null;
        var all = new Dictionary<string, object> { ["type"] = "input", ["pressed"] = states.TryDequeue(out var state) ? state : held.ToArray(), ["dx"] = dx, ["dy"] = dy, ["wheel"] = wheel, ["text"] = text.ToString(), ["typed"] = typed.ToArray() };
        var size = window.ClientSize;
        if (!caught && size.Width > 0 && size.Height > 0) (all["x"], all["y"]) = (mouse.X / size.Width, mouse.Y / size.Height);
        (dx, dy, wheel, changed) = (0, 0, 0, states.Count > 0);
        text.Clear();
        typed.Clear();
        return JsonSerializer.SerializeToElement(all);
    }

    /// <summary>Номера клавиш одинаковы на всех клавиатурах (USB HID).</summary>
    private static Dictionary<int, string> Build()
    {
        var all = new Dictionary<int, string>();
        for (int i = 0; i < 26; i++) all[4 + i] = ((char)('A' + i)).ToString();
        for (int i = 0; i < 10; i++) all[30 + i] = all[89 + i] = ((i + 1) % 10).ToString();
        for (int i = 0; i < 12; i++) all[58 + i] = $"F{i + 1}";
        string[] row = ["Enter", "Escape", "Backspace", "Tab", "Space", "Minus", "Equal", "BracketLeft", "BracketRight", "Backslash"];
        for (int i = 0; i < row.Length; i++) all[40 + i] = row[i];
        string[] signs = ["Semicolon", "Apostrophe", "QuoteLeft", "Comma", "Period", "Slash", "CapsLock"];
        for (int i = 0; i < signs.Length; i++) all[51 + i] = signs[i];
        string[] block = ["Insert", "Home", "PageUp", "Delete", "End", "PageDown", "Right", "Left", "Down", "Up"];
        for (int i = 0; i < block.Length; i++) all[73 + i] = block[i];
        all[88] = "Enter";
        (all[224], all[225], all[226], all[228], all[229], all[230]) = ("Control", "Shift", "Alt", "Control", "Shift", "Alt");
        return all;
    }
}
