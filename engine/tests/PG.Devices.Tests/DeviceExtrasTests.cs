using System.Numerics;
using SDL;
using Xunit;
using static SDL.SDL3;

namespace PG.Devices.Tests;

/// <summary>
/// Её слова 10.12: меню Input «не поддерживает все типы устройств». Задние кнопки, тачпад, гироскоп, оси стиков по отдельности,
/// джойстик без раскладки геймпада — на виртуальных устройствах SDL.
/// </summary>
public sealed unsafe class DeviceExtrasTests : IDisposable
{
    private readonly Gamepads pads = new();
    private readonly InputSnapshot now = new();
    private readonly List<SDL_JoystickID> made = [];

    private SDL_Joystick* Plug(SDL_JoystickType type, ushort vendor, ushort product, int axes, int buttons, int hats, bool extras)
    {
        SDL_VirtualJoystickDesc desc = default;
        desc.version = (uint)sizeof(SDL_VirtualJoystickDesc);
        desc.type = (ushort)type;
        (desc.vendor_id, desc.product_id, desc.naxes, desc.nbuttons, desc.nhats) = (vendor, product, (ushort)axes, (ushort)buttons, (ushort)hats);
        SDL_VirtualJoystickTouchpadDesc touchpad = default;
        touchpad.nfingers = 1;
        SDL_VirtualJoystickSensorDesc* sensors = stackalloc SDL_VirtualJoystickSensorDesc[1];
        sensors[0].type = SDL_SensorType.SDL_SENSOR_GYRO;
        sensors[0].rate = 200;
        if (extras)
        {
            desc.ntouchpads = 1;
            desc.touchpads = &touchpad;
            desc.nsensors = 1;
            desc.sensors = sensors;
        }
        var id = SDL_AttachVirtualJoystick(&desc);
        Assert.NotEqual(default, id);
        made.Add(id);
        return SDL_OpenJoystick(id);
    }

    public void Dispose()
    {
        foreach (var id in made) SDL_DetachVirtualJoystick(id);
        pads.Dispose();
    }

    private void Settle()
    {
        for (int i = 0; i < 3; i++) pads.Update(now);
    }

    [Fact]
    public void Back_buttons_touchpad_gyro_and_single_stick_axes()
    {
        var stick = Plug(SDL_JoystickType.SDL_JOYSTICK_TYPE_GAMEPAD, 0x28de, 0x1205, (int)SDL_GamepadAxis.SDL_GAMEPAD_AXIS_COUNT, (int)SDL_GamepadButton.SDL_GAMEPAD_BUTTON_COUNT, 0, true);
        foreach (short first in new short[] { 0, 9000, 0 })
        {
            SDL_SetJoystickVirtualAxis(stick, (int)SDL_GamepadAxis.SDL_GAMEPAD_AXIS_LEFTX, first);
            pads.Update(now);
        }
        SDL_SetJoystickVirtualButton(stick, (int)SDL_GamepadButton.SDL_GAMEPAD_BUTTON_LEFT_PADDLE1, true);
        SDL_SetJoystickVirtualAxis(stick, (int)SDL_GamepadAxis.SDL_GAMEPAD_AXIS_LEFTX, 32767);
        SDL_SetJoystickVirtualTouchpad(stick, 0, 0, true, .75f, .25f, 1);
        float* gyro = stackalloc float[] { .5f, 3f, 0 };
        SDL_SendJoystickVirtualSensorData(stick, SDL_SensorType.SDL_SENSOR_GYRO, 0, gyro, 3);
        Settle();
        Assert.Equal(1f, now.Value("Pad/LeftPaddle1"));             // L4 на Steam Deck
        Assert.Equal(1f, now.Value("Pad/LeftStickX"), 2);           // ось стика отдельно
        Assert.Equal(new Vector2(.5f, .5f), now.Vector("Pad/Touchpad"));       // правее и выше середины
        Assert.Equal(1f, now.Value("Pad/TouchpadTouch"));
        Assert.Equal(-3f, now.Vector("Pad/Gyro").X, 2);             // повернули — как мышью
        var turn = now.Full("Pad/Gyro3");
        Assert.Equal(new Vector3(.5f, 3f, 0), new Vector3(turn.X, turn.Y, turn.Z));     // Vector3: все три оси
        var attitude = now.Full("Pad/Attitude");
        Assert.True(new Vector3(attitude.X, attitude.Y, attitude.Z).Length() > 0, "ориентация не сдвинулась");     // Quaternion: геймпад повернулся
        Assert.Contains("Pad/LeftPaddle1", now.Active(.5f));        // «нажми, чтобы назначить» его услышит
    }

    [Fact]
    public void A_flight_stick_without_a_gamepad_layout()
    {
        var stick = Plug(SDL_JoystickType.SDL_JOYSTICK_TYPE_FLIGHT_STICK, 0x1234, 0x9999, 4, 12, 1, false);
        foreach (short first in new short[] { 0, 9000, 0 })
        {
            SDL_SetJoystickVirtualAxis(stick, 1, first);
            pads.Update(now);
        }
        SDL_SetJoystickVirtualButton(stick, 2, true);
        SDL_SetJoystickVirtualAxis(stick, 1, -32768);
        SDL_SetJoystickVirtualHat(stick, 0, (byte)(SDL_HAT_UP | SDL_HAT_RIGHT));
        Settle();
        Assert.Equal(1f, now.Value("Joy/Button3"));
        Assert.Equal(-1f, now.Value("Joy/Axis2"), 2);
        Assert.Equal(new Vector2(1, 1), now.Vector("Joy/Hat"));
    }
}
