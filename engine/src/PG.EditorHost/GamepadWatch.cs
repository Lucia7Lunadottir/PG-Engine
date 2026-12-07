using System.Text.Json;
using PG.Devices;

namespace PG.EditorHost;

/// <summary>Для вкладки «Управление»: какие геймпады подключены и что на них нажато. Без графики.</summary>
public static class GamepadWatch
{
    private const int Period = 16;
    private const float Noticeable = .5f;

    private static readonly string[] Controls =
    [
        "Pad/South", "Pad/East", "Pad/West", "Pad/North", "Pad/LeftShoulder", "Pad/RightShoulder", "Pad/LeftStickPress", "Pad/RightStickPress",
        "Pad/Start", "Pad/Back", "Pad/DPadUp", "Pad/DPadDown", "Pad/DPadLeft", "Pad/DPadRight", "Pad/LeftTrigger", "Pad/RightTrigger", "Pad/LeftStick", "Pad/RightStick",
    ];

    /// <summary>Работает, пока редактор не закроет stdin.</summary>
    public static void Run(TextReader input, TextWriter output)
    {
        var open = true;
        new Thread(() => { while (input.ReadLine() is not null) { } Volatile.Write(ref open, false); }) { IsBackground = true }.Start();
        using var pads = new Gamepads();
        var now = new InputSnapshot();
        var last = "";
        while (Volatile.Read(ref open))
        {
            pads.Update(now);
            var text = JsonSerializer.Serialize(new
            {
                type = "gamepads",
                pads = pads.Connected.Select(p => new { name = p.Name, kind = p.Kind.ToString() }),
                pressed = Controls.Where(c => now.Vector(c).Length() > Noticeable),
            });
            if (text != last)
            {
                output.WriteLine(last = text);
                output.Flush();
            }
            Thread.Sleep(Period);
        }
    }
}
