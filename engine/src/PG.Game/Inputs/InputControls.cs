namespace PG;

/// <summary>
/// Все устройства управления и их кнопки и оси — для вкладки «Управление» редактора (выбор, что нажимать), как список
/// контролов в Input System. Имя контрола — то же, что в привязке действия: «Key/Space», «Pad/South», «Mouse/Left».
/// Вид группы: button — кнопка, axis — ось, vector — две оси, vector3, quaternion, integer.
/// Сборка движка пишет этот список для редактора (--controls → data/generated/input_controls.json).
/// </summary>
public static class InputControls
{
    public static readonly InputDevice[] Devices =
    [
        new("keyboard",
        [
            new("letters", "button",
            [
                "Key/A", "Key/B", "Key/C", "Key/D", "Key/E", "Key/F", "Key/G", "Key/H", "Key/I", "Key/J",
                "Key/K", "Key/L", "Key/M", "Key/N", "Key/O", "Key/P", "Key/Q", "Key/R", "Key/S", "Key/T",
                "Key/U", "Key/V", "Key/W", "Key/X", "Key/Y", "Key/Z",
            ]),
            new("digits", "button",
            [
                "Key/1", "Key/2", "Key/3", "Key/4", "Key/5", "Key/6", "Key/7", "Key/8", "Key/9", "Key/0",
            ]),
            new("special", "button",
            [
                "Key/Shift", "Key/Control", "Key/Alt", "Key/Super", "Key/Space", "Key/Enter", "Key/Tab",
                "Key/Escape", "Key/Backspace", "Key/CapsLock", "Key/Menu",
            ]),
            new("arrows", "button",
            [
                "Key/Up", "Key/Down", "Key/Left", "Key/Right", "Key/Home", "Key/End", "Key/PageUp",
                "Key/PageDown", "Key/Insert", "Key/Delete",
            ]),
            new("signs", "button",
            [
                "Key/Minus", "Key/Equal", "Key/BracketLeft", "Key/BracketRight", "Key/Backslash",
                "Key/Semicolon", "Key/Apostrophe", "Key/QuoteLeft", "Key/Comma", "Key/Period", "Key/Slash",
            ]),
            new("numpad", "button",
            [
                "Key/Numpad0", "Key/Numpad1", "Key/Numpad2", "Key/Numpad3", "Key/Numpad4", "Key/Numpad5",
                "Key/Numpad6", "Key/Numpad7", "Key/Numpad8", "Key/Numpad9", "Key/NumpadPlus",
                "Key/NumpadMinus", "Key/NumpadMultiply", "Key/NumpadDivide", "Key/NumpadPeriod",
                "Key/NumpadEnter", "Key/NumLock",
            ]),
            new("functions", "button",
            [
                "Key/F1", "Key/F2", "Key/F3", "Key/F4", "Key/F5", "Key/F6", "Key/F7", "Key/F8", "Key/F9",
                "Key/F10", "Key/F11", "Key/F12", "Key/F13", "Key/F14", "Key/F15", "Key/F16", "Key/F17",
                "Key/F18", "Key/F19", "Key/F20", "Key/F21", "Key/F22", "Key/F23", "Key/F24",
            ]),
            new("system", "button", ["Key/PrintScreen", "Key/ScrollLock", "Key/Pause"]),
        ]),
        new("mouse",
        [
            new("buttons", "button",
            [
                "Mouse/Left", "Mouse/Right", "Mouse/Middle", "Mouse/Back", "Mouse/Forward",
            ]),
            new("movement", "vector", ["Mouse/Delta", "Mouse/Position"]),
            new("wheel", "axis", ["Mouse/Wheel"]),
        ]),
        new("gamepad",
        [
            new("face", "button", ["Pad/South", "Pad/East", "Pad/West", "Pad/North"]),
            new("shoulders", "button", ["Pad/LeftShoulder", "Pad/RightShoulder"]),
            new("triggers", "axis", ["Pad/LeftTrigger", "Pad/RightTrigger"]),
            new("sticks", "vector", ["Pad/LeftStick", "Pad/RightStick"]),
            new("stick_axes", "axis",
            [
                "Pad/LeftStickX", "Pad/LeftStickY", "Pad/RightStickX", "Pad/RightStickY",
            ]),
            new("stick_press", "button", ["Pad/LeftStickPress", "Pad/RightStickPress"]),
            new("dpad", "button", ["Pad/DPadUp", "Pad/DPadDown", "Pad/DPadLeft", "Pad/DPadRight"]),
            new("dpad_vector", "vector", ["Pad/DPad"]),
            new("menu", "button", ["Pad/Start", "Pad/Back", "Pad/Home", "Pad/Share"]),
            new("paddles", "button",
            [
                "Pad/LeftPaddle1", "Pad/RightPaddle1", "Pad/LeftPaddle2", "Pad/RightPaddle2",
            ]),
            new("touchpads", "vector", ["Pad/Touchpad", "Pad/Touchpad2"]),
            new("touchpad_buttons", "button", ["Pad/TouchpadPress", "Pad/TouchpadTouch", "Pad/Touchpad2Touch"]),
            new("motion", "vector", ["Pad/Gyro", "Pad/Tilt"]),
            new("motion_axes", "axis", ["Pad/GyroRoll"]),
            new("motion_vector3", "vector3", ["Pad/Gyro3", "Pad/Accel"]),
            new("motion_rotation", "quaternion", ["Pad/Attitude"]),
        ]),
        new("joystick",
        [
            new("buttons", "button",
            [
                "Joy/Button1", "Joy/Button2", "Joy/Button3", "Joy/Button4", "Joy/Button5", "Joy/Button6",
                "Joy/Button7", "Joy/Button8", "Joy/Button9", "Joy/Button10", "Joy/Button11",
                "Joy/Button12", "Joy/Button13", "Joy/Button14", "Joy/Button15", "Joy/Button16",
                "Joy/Button17", "Joy/Button18", "Joy/Button19", "Joy/Button20", "Joy/Button21",
                "Joy/Button22", "Joy/Button23", "Joy/Button24", "Joy/Button25", "Joy/Button26",
                "Joy/Button27", "Joy/Button28", "Joy/Button29", "Joy/Button30", "Joy/Button31",
                "Joy/Button32",
            ]),
            new("axes", "axis",
            [
                "Joy/Axis1", "Joy/Axis2", "Joy/Axis3", "Joy/Axis4", "Joy/Axis5", "Joy/Axis6", "Joy/Axis7",
                "Joy/Axis8",
            ]),
            new("hat", "vector", ["Joy/Hat"]),
        ]),
        new("touch",
        [
            new("touch", "button", ["Touch/Press"]),
            new("movement", "vector", ["Touch/Position", "Touch/Delta"]),
            new("phase", "integer", ["Touch/Phase"]),
        ]),
    ];
}

/// <summary>Устройство: клавиатура, мышь, геймпад, джойстик, касание.</summary>
public sealed record InputDevice(string Name, InputControlGroup[] Groups);

/// <summary>Группа контролов устройства: буквы, стрелки, стики…</summary>
public sealed record InputControlGroup(string Name, string Kind, string[] Controls);
