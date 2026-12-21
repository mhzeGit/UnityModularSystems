// Knows which kind of device the player is using right now: keyboard and mouse, or a gamepad, and which gamepad
// (so a PlayStation pad gets PlayStation icons). Any script can read Current or listen to Changed. It polls once
// per frame the first time it is asked in that frame; InputPromptManager asks every frame, so a single press is
// never missed while a manager is in the scene.

using System;
using UnityEngine;
using UnityEngine.InputSystem;

namespace MHZE.InputPromptSystem
{
/// <summary>Tracks whether the player last used keyboard and mouse or a gamepad, and which gamepad.</summary>
public static class InputDeviceTracker
{
    // Stick and trigger travel that counts as "the player is using the pad" (above drift on worn sticks).
    private const float StickThreshold = 0.4f;
    private const float TriggerThreshold = 0.4f;

    // Mouse travel in one frame that counts as "the player moved the mouse" (ignores sub-pixel jitter).
    private const float MouseMoveThreshold = 3f;

    private static int lastPolledFrame = -1;
    private static bool initialised;
    private static InputPromptManager.DeviceType current = InputPromptManager.DeviceType.KeyboardMouse;
    private static Gamepad lastGamepad;

    /// <summary>Raised when the player switches between keyboard and mouse and a gamepad, or between two gamepads.</summary>
    public static event Action<InputPromptManager.DeviceType> Changed;

    /// <summary>The device kind the player used last.</summary>
    public static InputPromptManager.DeviceType Current
    {
        get
        {
            Poll();
            return current;
        }
    }

    /// <summary>True while the player is on a gamepad.</summary>
    public static bool IsGamepad => Current == InputPromptManager.DeviceType.Gamepad;

    /// <summary>The gamepad the player used last, or the current one; null when none is connected.</summary>
    public static Gamepad LastGamepad
    {
        get
        {
            Poll();
            if (lastGamepad != null && lastGamepad.added)
            {
                return lastGamepad;
            }

            return Gamepad.current;
        }
    }

    /// <summary>Layout name of the gamepad in use (e.g. DualShock4GamepadHID, XInputControllerWindows), or "Gamepad".</summary>
    public static string GamepadLayout
    {
        get
        {
            var pad = LastGamepad;
            return pad != null ? pad.layout : "Gamepad";
        }
    }

    /// <summary>Forces the device kind, e.g. for tests or a settings toggle. Raises Changed when it differs.</summary>
    public static void Set(InputPromptManager.DeviceType deviceType)
    {
        initialised = true;
        if (current == deviceType)
        {
            return;
        }

        current = deviceType;
        Changed?.Invoke(current);
    }

    /// <summary>Looks at this frame's input once; later calls in the same frame return at once.</summary>
    public static void Poll()
    {
        var frame = Time.frameCount;
        if (frame == lastPolledFrame)
        {
            return;
        }

        lastPolledFrame = frame;

        if (!initialised)
        {
            initialised = true;
            current = Keyboard.current == null && Mouse.current == null && Gamepad.all.Count > 0
                ? InputPromptManager.DeviceType.Gamepad
                : InputPromptManager.DeviceType.KeyboardMouse;
        }

        var usedPad = FindUsedGamepad();
        if (usedPad != null)
        {
            var padChanged = usedPad != lastGamepad;
            lastGamepad = usedPad;
            if (current != InputPromptManager.DeviceType.Gamepad)
            {
                current = InputPromptManager.DeviceType.Gamepad;
                Changed?.Invoke(current);
            }
            else if (padChanged)
            {
                Changed?.Invoke(current);
            }

            return;
        }

        if (current == InputPromptManager.DeviceType.Gamepad)
        {
            if (WasKeyboardOrMouseUsed() || Gamepad.all.Count == 0)
            {
                current = InputPromptManager.DeviceType.KeyboardMouse;
                Changed?.Invoke(current);
            }
        }
    }

    private static Gamepad FindUsedGamepad()
    {
        var pads = Gamepad.all;
        for (var i = 0; i < pads.Count; i++)
        {
            if (WasUsed(pads[i]))
            {
                return pads[i];
            }
        }

        return null;
    }

    private static bool WasUsed(Gamepad pad)
    {
        if (pad == null)
        {
            return false;
        }

        if (pad.buttonSouth.wasPressedThisFrame
            || pad.buttonEast.wasPressedThisFrame
            || pad.buttonWest.wasPressedThisFrame
            || pad.buttonNorth.wasPressedThisFrame
            || pad.leftShoulder.wasPressedThisFrame
            || pad.rightShoulder.wasPressedThisFrame
            || pad.startButton.wasPressedThisFrame
            || pad.selectButton.wasPressedThisFrame
            || pad.leftStickButton.wasPressedThisFrame
            || pad.rightStickButton.wasPressedThisFrame
            || pad.dpad.up.wasPressedThisFrame
            || pad.dpad.down.wasPressedThisFrame
            || pad.dpad.left.wasPressedThisFrame
            || pad.dpad.right.wasPressedThisFrame)
        {
            return true;
        }

        return pad.leftTrigger.ReadValue() > TriggerThreshold
               || pad.rightTrigger.ReadValue() > TriggerThreshold
               || pad.leftStick.ReadValue().sqrMagnitude > StickThreshold * StickThreshold
               || pad.rightStick.ReadValue().sqrMagnitude > StickThreshold * StickThreshold;
    }

    private static bool WasKeyboardOrMouseUsed()
    {
        var keyboard = Keyboard.current;
        if (keyboard != null && keyboard.anyKey.wasPressedThisFrame)
        {
            return true;
        }

        var mouse = Mouse.current;
        if (mouse == null)
        {
            return false;
        }

        return mouse.leftButton.wasPressedThisFrame
               || mouse.rightButton.wasPressedThisFrame
               || mouse.middleButton.wasPressedThisFrame
               || mouse.forwardButton.wasPressedThisFrame
               || mouse.backButton.wasPressedThisFrame
               || mouse.scroll.ReadValue().sqrMagnitude > 0.0001f
               || mouse.delta.ReadValue().sqrMagnitude > MouseMoveThreshold * MouseMoveThreshold;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        lastPolledFrame = -1;
        initialised = false;
        current = InputPromptManager.DeviceType.KeyboardMouse;
        lastGamepad = null;
        Changed = null;
    }
}
}
