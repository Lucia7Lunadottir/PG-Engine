using System.Text;
using System.Text.Json;
using Silk.NET.SDL;
using Window = Stride.Graphics.SDL.Window;

namespace PG.EditorHost;

/// <summary>Окно собранной игры: клавиши и мышь. Клавиши — по месту на клавиатуре, поэтому русская раскладка не мешает.</summary>
public sealed unsafe class PlayerWindow
{
    private const int LeftSystem = 227, RightSystem = 231;      // клавиша Windows

    private static readonly Dictionary<int, string> Names = Build();
    private static readonly Dictionary<string, string> Typed = new() { ["Backspace"] = "Backspace", ["Delete"] = "Delete", ["Left"] = "Left", ["Right"] = "Right", ["Home"] = "Home", ["End"] = "End", ["Enter"] = "Enter", ["Escape"] = "Escape" };

    private readonly Window window;
    private readonly SortedSet<string> held = [];
    private readonly Queue<string[]> states = new();        // нажатия между кадрами: быстрый щелчок не должен пропасть
    private readonly List<string> typed = [];
    private readonly StringBuilder text = new();
    private float dx, dy, wheel;
    private (float X, float Y) mouse, finger, swipe;
    private bool touch;
    private bool caught, released, changed;

    public PlayerWindow(Window window)
    {
        this.window = window;
        window.KeyDownActions += e => Key((int)e.Keysym.Scancode, true, e.Repeat != 0, (e.Keysym.Mod & 0x300) != 0);
        window.KeyUpActions += e => Key((int)e.Keysym.Scancode, false, false, false);
        window.PointerButtonPressActions += e => Click(Button(e.Button));
        window.PointerButtonReleaseActions += e => Press(Button(e.Button), false);
        window.MouseMoveActions += e =>
        {
            // первое движение после поимки — это прыжок к середине окна, а не рука
            if (fresh > 0) fresh--;
            else (dx, dy) = (dx + e.Xrel, dy + e.Yrel);
            changed = true;
            mouse = (e.X, e.Y);
        };
        window.MouseWheelActions += e => (wheel, changed) = (wheel + e.Y, true);
        // касания экрана (Steam Deck, планшет): 0…1 по окну, как SDL
        window.FingerPressActions += e => (touch, finger, changed) = (true, (e.X, e.Y), true);
        window.FingerMoveActions += e => (finger, swipe, changed) = ((e.X, e.Y), (swipe.X + e.Dx, swipe.Y + e.Dy), true);
        window.FingerReleaseActions += _ => (touch, changed) = (false, true);
        window.TextInputActions += e => (_, changed) = (text.Append(Read(e)), true);
        window.FocusLostActions += _ => Leave();
        window.FocusGainedActions += _ => released = false;
    }

    /// <summary>Alt+Enter: во весь экран и обратно.</summary>
    public event Action? FullscreenAsked;

    private static string Read(TextInputEvent e) => Encoding.UTF8.GetString(System.Runtime.InteropServices.MemoryMarshal.CreateReadOnlySpanFromNullTerminated(e.Text));

    private static string Button(int number) => number switch { 1 => "Mouse/Left", 2 => "Mouse/Middle", 3 => "Mouse/Right", 4 => "Mouse/Back", 5 => "Mouse/Forward", _ => $"Mouse/Button{number}" };

    private void Key(int code, bool down, bool repeat, bool alt)
    {
        if (down && code is LeftSystem or RightSystem) LetGo();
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

    private int fresh;

    private void Click(string name)
    {
        if (released)
        {
            released = false;       // этот щелчок только возвращает в игру
            return;
        }
        Press(name, true);
    }

    /// <summary>Игрок здесь: окно активно, и он не ушёл в меню системы.</summary>
    public bool Active => window.Focused && !released;

    /// <summary>
    /// Клавиша Windows: сейчас откроется меню системы. Фокус при этом отнимают не всегда, поэтому мышь отпускаем сами.
    /// Обратно её берёт щелчок по игре или возвращение в окно.
    /// </summary>
    private void LetGo()
    {
        released = true;
        Leave();
    }

    /// <summary>Ушли из окна — ничего не залипло, мышь на свободе. Сразу, а не в следующем кадре: у свёрнутого окна его может и не быть.</summary>
    private void Leave()
    {
        held.Clear();
        states.Enqueue([]);
        changed = true;
        Hold(false);
    }

    /// <summary>Мышь крутит камерой: спрятать и не выпускать.</summary>
    public void Catch(bool hero)
    {
        Hold(hero && Active);
    }

    /// <summary>Поймана ли мышь: тогда курсора не видно.</summary>
    public bool Caught => caught;

    private void Hold(bool on)
    {
        if (on == caught) return;
        (caught, changed, fresh) = (on, true, on ? 1 : 0);
        Window.SDL.SetRelativeMouseMode(on ? SdlBool.True : SdlBool.False);
    }

    /// <summary>Значок окна.</summary>
    public void Show(byte[] icon)
    {
        if (StbImageSharp.ImageResult.FromMemory(icon, StbImageSharp.ColorComponents.RedGreenBlueAlpha) is not { } image)
            return;
        fixed (byte* pixels = image.Data)
        {
            var surface = Window.SDL.CreateRGBSurfaceFrom(pixels, image.Width, image.Height, 32, image.Width * 4, 0x000000ff, 0x0000ff00, 0x00ff0000, 0xff000000);
            if (surface is null) return;
            Window.SDL.SetWindowIcon((Silk.NET.SDL.Window*)window.SdlHandle, surface);
            Window.SDL.FreeSurface(surface);
        }
    }

    /// <summary>Что нажато, тем же сообщением, что от редактора; null — с прошлого раза ничего не менялось.</summary>
    public JsonElement? Pressed()
    {
        if (!changed && states.Count == 0) return null;
        var all = new Dictionary<string, object> { ["type"] = "input", ["pressed"] = states.TryDequeue(out var state) ? state : held.ToArray(), ["dx"] = dx, ["dy"] = dy, ["wheel"] = wheel, ["text"] = text.ToString(), ["typed"] = typed.ToArray() };
        var size = window.ClientSize;
        if (!caught && size.Width > 0 && size.Height > 0)
            (all["x"], all["y"]) = (mouse.X / size.Width, mouse.Y / size.Height);
        (all["touch"], all["tx"], all["ty"], all["tdx"], all["tdy"]) = (touch ? 1 : 0, finger.X, finger.Y, swipe.X * 2, swipe.Y * 2);
        (dx, dy, wheel, changed, swipe) = (0, 0, 0, states.Count > 0, (0, 0));
        text.Clear();
        typed.Clear();
        return JsonSerializer.SerializeToElement(all);
    }

    /// <summary>Номера клавиш одинаковы на всех клавиатурах (USB HID).</summary>
    private static Dictionary<int, string> Build()
    {
        var all = new Dictionary<int, string>();
        for (int i = 0; i < 26; i++) all[4 + i] = ((char)('A' + i)).ToString();
        for (int i = 0; i < 10; i++) (all[30 + i], all[89 + i]) = (((i + 1) % 10).ToString(), $"Numpad{(i + 1) % 10}");     // цифровой блок — свои клавиши
        for (int i = 0; i < 12; i++) (all[58 + i], all[104 + i]) = ($"F{i + 1}", $"F{i + 13}");
        (all[70], all[71], all[72], all[83], all[101]) = ("PrintScreen", "ScrollLock", "Pause", "NumLock", "Menu");
        (all[84], all[85], all[86], all[87], all[99]) = ("NumpadDivide", "NumpadMultiply", "NumpadMinus", "NumpadPlus", "NumpadPeriod");
        string[] row = ["Enter", "Escape", "Backspace", "Tab", "Space", "Minus", "Equal", "BracketLeft", "BracketRight", "Backslash"];
        for (int i = 0; i < row.Length; i++) all[40 + i] = row[i];
        string[] signs = ["Semicolon", "Apostrophe", "QuoteLeft", "Comma", "Period", "Slash", "CapsLock"];
        for (int i = 0; i < signs.Length; i++) all[51 + i] = signs[i];
        string[] block = ["Insert", "Home", "PageUp", "Delete", "End", "PageDown", "Right", "Left", "Down", "Up"];
        for (int i = 0; i < block.Length; i++) all[73 + i] = block[i];
        all[88] = "NumpadEnter";
        (all[224], all[225], all[226], all[228], all[229], all[230]) = ("Control", "Shift", "Alt", "Control", "Shift", "Alt");
        (all[227], all[231]) = ("Super", "Super");
        return all;
    }
}
