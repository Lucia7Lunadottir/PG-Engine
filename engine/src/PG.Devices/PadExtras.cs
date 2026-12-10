using System.Numerics;
using SDL;
using static SDL.SDL3;

namespace PG.Devices;

/// <summary>
/// То, чего у геймпада нет в общей раскладке Xbox: задние кнопки (Steam Deck L4/R4/L5/R5, Elite, Edge), кнопки «Поделиться» и «Домой»,
/// нажатие тачпада, сами тачпады (PS, оба тачпада Deck), гироскоп и наклон, а ещё оси стиков по отдельности (её слова 10.12:
/// «меню Input… не поддерживает все типы устройств»).
/// </summary>
internal static unsafe class PadExtras
{
    private const float Gravity = 9.81f;
    private static Quaternion attitude = Quaternion.Identity;           // ориентация, накопленная по гироскопу (Pad/Attitude)
    private static long lastTicks;

    public static readonly (SDL_GamepadButton Button, string Name)[] Buttons =
    [
        (SDL_GamepadButton.SDL_GAMEPAD_BUTTON_LEFT_PADDLE1, "Pad/LeftPaddle1"), (SDL_GamepadButton.SDL_GAMEPAD_BUTTON_RIGHT_PADDLE1, "Pad/RightPaddle1"),
        (SDL_GamepadButton.SDL_GAMEPAD_BUTTON_LEFT_PADDLE2, "Pad/LeftPaddle2"), (SDL_GamepadButton.SDL_GAMEPAD_BUTTON_RIGHT_PADDLE2, "Pad/RightPaddle2"),
        (SDL_GamepadButton.SDL_GAMEPAD_BUTTON_MISC1, "Pad/Share"), (SDL_GamepadButton.SDL_GAMEPAD_BUTTON_GUIDE, "Pad/Home"),
        (SDL_GamepadButton.SDL_GAMEPAD_BUTTON_TOUCHPAD, "Pad/TouchpadPress"),
    ];

    /// <summary>Геймпад открыли: включить гироскоп и акселерометр, если они есть.</summary>
    public static void Open(SDL_Gamepad* pad)
    {
        foreach (var sensor in (SDL_SensorType[])[SDL_SensorType.SDL_SENSOR_GYRO, SDL_SensorType.SDL_SENSOR_ACCEL])
            if (SDL_GamepadHasSensor(pad, sensor)) SDL_SetGamepadSensorEnabled(pad, sensor, true);
    }

    public static void Read(SDL_Gamepad* pad, InputSnapshot now, Vector2 left, Vector2 right)
    {
        foreach (var (button, name) in Buttons) now.Set(name, SDL_GetGamepadButton(pad, button) ? 1f : 0f);
        now.Set("Pad/LeftStickX", left.X);
        now.Set("Pad/LeftStickY", left.Y);
        now.Set("Pad/RightStickX", right.X);
        now.Set("Pad/RightStickY", right.Y);
        Touchpads(pad, now);
        Motion(pad, now);
    }

    /// <summary>Касание тачпада: -1…1 по обеим осям, вверх — плюс; не касаются — ноль. У Steam Deck их два: Touchpad и Touchpad2.</summary>
    private static void Touchpads(SDL_Gamepad* pad, InputSnapshot now)
    {
        int count = SDL_GetNumGamepadTouchpads(pad);
        for (int t = 0; t < 2; t++)
        {
            string name = t == 0 ? "Pad/Touchpad" : "Pad/Touchpad2";
            bool down = false;
            float x = 0, y = 0, pressure = 0;
            if (t < count) SDL_GetGamepadTouchpadFinger(pad, t, 0, (SDLBool*)&down, &x, &y, &pressure);
            now.Set(name, down ? new Vector2(x * 2 - 1, 1 - y * 2) : Vector2.Zero);
            now.Set(name + "Touch", down ? 1f : 0f);
        }
    }

    /// <summary>Гироскоп — скорость поворота (рад/с): X — влево-вправо, Y — вверх-вниз, как мышь. Наклон — куда наклонили (−1…1).</summary>
    private static void Motion(SDL_Gamepad* pad, InputSnapshot now)
    {
        float* data = stackalloc float[3];
        long ticks = System.Diagnostics.Stopwatch.GetTimestamp();
        float dt = lastTicks == 0 ? 0 : Math.Min(.1f, (ticks - lastTicks) / (float)System.Diagnostics.Stopwatch.Frequency);
        lastTicks = ticks;
        if (SDL_GamepadSensorEnabled(pad, SDL_SensorType.SDL_SENSOR_GYRO) && SDL_GetGamepadSensorData(pad, SDL_SensorType.SDL_SENSOR_GYRO, data, 3))
        {
            var turn = new Vector3(data[0], data[1], data[2]);
            now.Set("Pad/Gyro", new Vector2(-data[1], data[0]));
            now.Set("Pad/GyroRoll", -data[2]);
            now.Set("Pad/Gyro3", turn);                                         // Vector3: рад/с по осям геймпада
            if (turn.LengthSquared() > 1e-8f && dt > 0)
                attitude = Quaternion.Normalize(attitude * Quaternion.CreateFromAxisAngle(Vector3.Normalize(turn), turn.Length() * dt));
            now.Set("Pad/Attitude", attitude);                                  // Quaternion: как повернули геймпад с начала
        }
        if (SDL_GamepadSensorEnabled(pad, SDL_SensorType.SDL_SENSOR_ACCEL) && SDL_GetGamepadSensorData(pad, SDL_SensorType.SDL_SENSOR_ACCEL, data, 3))
        {
            now.Set("Pad/Tilt", Vector2.Clamp(new Vector2(data[0], -data[2]) / Gravity, -Vector2.One, Vector2.One));
            now.Set("Pad/Accel", new Vector3(data[0], data[1], data[2]) / Gravity);     // Vector3: ускорение в g
        }
    }
}
