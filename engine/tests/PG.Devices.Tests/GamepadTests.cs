using System.Numerics;
using SDL;
using Xunit;
using static SDL.SDL3;

namespace PG.Devices.Tests;

/// <summary>Виртуальные геймпады SDL с кодами настоящих устройств.</summary>
public sealed unsafe class GamepadTests : IDisposable
{
    private readonly Gamepads pads = new();
    private readonly InputSnapshot now = new();
    private readonly List<SDL_JoystickID> made = [];

    /// <summary>Без настоящих геймпадов: разработчица может играть, пока идут тесты.</summary>
    private IEnumerable<GamepadInfo> Virtual => pads.Connected.Where(p => made.Contains((SDL_JoystickID)(uint)p.Id));

    private SDL_Joystick* Plug(ushort vendor, ushort product)
    {
        SDL_VirtualJoystickDesc desc = default;
        desc.version = (uint)sizeof(SDL_VirtualJoystickDesc);
        desc.type = (ushort)SDL_JoystickType.SDL_JOYSTICK_TYPE_GAMEPAD;
        desc.vendor_id = vendor;
        desc.product_id = product;
        desc.naxes = (ushort)SDL_GamepadAxis.SDL_GAMEPAD_AXIS_COUNT;
        desc.nbuttons = (ushort)SDL_GamepadButton.SDL_GAMEPAD_BUTTON_COUNT;
        var id = SDL_AttachVirtualJoystick(&desc);
        Assert.NotEqual(default, id);
        made.Add(id);
        return SDL_OpenJoystick(id);
    }

    private static void Press(SDL_Joystick* stick, SDL_GamepadButton button, bool down = true) =>
        SDL_SetJoystickVirtualButton(stick, (int)button, down);

    private static void Push(SDL_Joystick* stick, SDL_GamepadAxis axis, short value) => SDL_SetJoystickVirtualAxis(stick, (int)axis, value);

    public void Dispose()
    {
        foreach (var id in made) SDL_DetachVirtualJoystick(id);
        pads.Dispose();
    }

    [Fact]
    public void WorksWithoutGamepads()
    {
        Assert.True(pads.Available);
        pads.Update(now);
        if (pads.Connected.Count > 0) return;       // подключён настоящий
        Assert.Equal(DeviceKind.Keyboard, now.Device);
        Assert.Equal(Vector2.Zero, now.Vector("Pad/LeftStick"));
    }

    [Theory]
    [InlineData(0x045e, 0x028e, DeviceKind.Xbox)]           // Xbox 360
    [InlineData(0x045e, 0x0b12, DeviceKind.Xbox)]           // Xbox Series
    [InlineData(0x045e, 0x02ea, DeviceKind.Xbox)]           // Xbox One S
    [InlineData(0x054c, 0x09cc, DeviceKind.PlayStation)]    // DualShock 4
    [InlineData(0x054c, 0x0ce6, DeviceKind.PlayStation)]    // DualSense
    [InlineData(0x057e, 0x2009, DeviceKind.Nintendo)]       // Switch Pro
    [InlineData(0x1234, 0x5678, DeviceKind.Gamepad)]        // неизвестный
    public void KnowsKindAndReadsEverything(int vendor, int product, DeviceKind kind)
    {
        var stick = Plug((ushort)vendor, (ushort)product);
        // первое положение оси SDL принимает за покой, поэтому сначала чуть шевелим
        foreach (short first in new short[] { 0, 9000, 0 })
        {
            for (var axis = SDL_GamepadAxis.SDL_GAMEPAD_AXIS_LEFTX; axis <= SDL_GamepadAxis.SDL_GAMEPAD_AXIS_RIGHTY; axis++) Push(stick, axis, first);
            Push(stick, SDL_GamepadAxis.SDL_GAMEPAD_AXIS_RIGHT_TRIGGER, (short)(first == 0 ? -32768 : 0));
            Push(stick, SDL_GamepadAxis.SDL_GAMEPAD_AXIS_LEFT_TRIGGER, (short)(first == 0 ? -32768 : 0));
            pads.Update(now);
        }
        Press(stick, SDL_GamepadButton.SDL_GAMEPAD_BUTTON_SOUTH);
        Push(stick, SDL_GamepadAxis.SDL_GAMEPAD_AXIS_LEFTX, 32767);
        Push(stick, SDL_GamepadAxis.SDL_GAMEPAD_AXIS_RIGHTY, -32768);
        Push(stick, SDL_GamepadAxis.SDL_GAMEPAD_AXIS_RIGHT_TRIGGER, 32767);
        Push(stick, SDL_GamepadAxis.SDL_GAMEPAD_AXIS_LEFT_TRIGGER, -32768);
        Press(stick, SDL_GamepadButton.SDL_GAMEPAD_BUTTON_DPAD_UP);
        for (int i = 0; i < 3; i++) pads.Update(now);
        Assert.Equal(kind, now.Device);
        Assert.Equal(kind, Assert.Single(Virtual).Kind);
        Assert.Equal(1f, now.Value("Pad/South"));
        Assert.Equal(0f, now.Value("Pad/East"));
        Assert.Equal(1f, now.Vector("Pad/LeftStick").X, 2);
        Assert.Equal(1f, now.Vector("Pad/RightStick").Y, 2);        // вверх — плюс
        Assert.Equal(1f, now.Value("Pad/RightTrigger"), 2);
        Assert.Equal(0f, now.Value("Pad/LeftTrigger"), 2);
        Assert.Equal(1f, now.Vector("Pad/DPad").Y);
    }

    [Fact]
    public void LastUsedGamepadWinsAndUnpluggingReleases()
    {
        var xbox = Plug(0x045e, 0x0b12);
        var sony = Plug(0x054c, 0x0ce6);
        Press(xbox, SDL_GamepadButton.SDL_GAMEPAD_BUTTON_SOUTH);
        for (int i = 0; i < 3; i++) pads.Update(now);
        Assert.Equal(DeviceKind.Xbox, now.Device);
        Press(xbox, SDL_GamepadButton.SDL_GAMEPAD_BUTTON_SOUTH, false);
        pads.Update(now);
        Press(sony, SDL_GamepadButton.SDL_GAMEPAD_BUTTON_EAST);
        for (int i = 0; i < 3; i++) pads.Update(now);
        Assert.Equal(DeviceKind.PlayStation, now.Device);
        Assert.Equal(1f, now.Value("Pad/East"));
        SDL_DetachVirtualJoystick(made[1]);                          // выдернули прямо с нажатой кнопкой
        for (int i = 0; i < 4; i++) pads.Update(now);
        Assert.Equal(0f, now.Value("Pad/East"));
        Assert.Single(Virtual);
    }
}
