using System.Numerics;
using SDL;
using static SDL.SDL3;

namespace PG.Devices;

/// <summary>
/// Джойстики, рули, педали, аркадные стики — всё, что SDL не узнаёт как геймпад. Раскладки у них нет, поэтому кнопки и оси по номерам:
/// Joy/Button1…, Joy/Axis1… (−1…1), Joy/Hat (крестовина, вектор). Играет тот, которым пользовались последним.
/// </summary>
public sealed unsafe class Joysticks : IDisposable
{
    public const int MostButtons = 32, MostAxes = 8;
    private const float AxisMax = 32767f, WakePoint = .5f;

    private readonly Dictionary<SDL_JoystickID, nint> open = [];
    private SDL_JoystickID active;

    public void Update(InputSnapshot now)
    {
        SDL_UpdateJoysticks();
        Refresh();
        foreach (var (id, stick) in open)
            if (Used((SDL_Joystick*)stick)) active = id;
        now.Clear("Joy/");
        if (open.TryGetValue(active, out var current)) Read((SDL_Joystick*)current, now);
    }

    private void Refresh()
    {
        int count;
        var list = SDL_GetJoysticks(&count);
        if (list is null) return;
        var here = new HashSet<SDL_JoystickID>();
        for (int i = 0; i < count; i++)
        {
            here.Add(list[i]);
            if (open.ContainsKey(list[i]) || SDL_IsGamepad(list[i])) continue;      // геймпады читает Gamepads
            var stick = SDL_OpenJoystick(list[i]);
            if (stick is not null) open[list[i]] = (nint)stick;
        }
        SDL_free(list);
        foreach (var id in open.Keys.Where(k => !here.Contains(k)).ToList())
        {
            SDL_CloseJoystick((SDL_Joystick*)open[id]);
            open.Remove(id);
        }
    }

    private static void Read(SDL_Joystick* stick, InputSnapshot now)
    {
        int buttons = Math.Min(SDL_GetNumJoystickButtons(stick), MostButtons), axes = Math.Min(SDL_GetNumJoystickAxes(stick), MostAxes);
        for (int b = 0; b < buttons; b++)
            now.Set($"Joy/Button{b + 1}", SDL_GetJoystickButton(stick, b) ? 1f : 0f);
        for (int a = 0; a < axes; a++)
            now.Set($"Joy/Axis{a + 1}", Math.Clamp(SDL_GetJoystickAxis(stick, a) / AxisMax, -1f, 1f));
        if (SDL_GetNumJoystickHats(stick) > 0)
        {
            int hat = SDL_GetJoystickHat(stick, 0);
            now.Set("Joy/Hat", new Vector2(((hat & SDL_HAT_RIGHT) != 0 ? 1 : 0) - ((hat & SDL_HAT_LEFT) != 0 ? 1 : 0), ((hat & SDL_HAT_UP) != 0 ? 1 : 0) - ((hat & SDL_HAT_DOWN) != 0 ? 1 : 0)));
        }
    }

    private static bool Used(SDL_Joystick* stick)
    {
        for (int b = 0; b < Math.Min(SDL_GetNumJoystickButtons(stick), MostButtons); b++)
            if (SDL_GetJoystickButton(stick, b)) return true;
        return SDL_GetNumJoystickHats(stick) > 0 && SDL_GetJoystickHat(stick, 0) != 0;
    }

    public void Dispose()
    {
        foreach (var stick in open.Values) SDL_CloseJoystick((SDL_Joystick*)stick);
        open.Clear();
    }
}
