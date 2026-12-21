// Finds the binding of an input action that belongs to a device kind (keyboard and mouse, or gamepad) and turns it
// into display text plus the device layout and control path an InputBindingIconLibrary needs to find its icon.
// A generic "Gamepad" binding is reported with the layout of the gamepad actually in use, so a PlayStation pad gets
// PlayStation icons. Used by InputPromptDefinition, InputPromptManager and any game script that draws its own hint.

using UnityEngine;
using UnityEngine.InputSystem;

namespace MHZE.InputPromptSystem
{
/// <summary>Resolves an action's binding for keyboard and mouse or gamepad, with icon lookup.</summary>
public static class PromptBindingResolver
{
    public const string KeyboardMouseBindingGroup = "Keyboard&Mouse";
    public const string GamepadBindingGroup = "Gamepad";

    /// <summary>Display text of the action's binding for the device kind, with the layout and control path for icon lookup.</summary>
    public static string Resolve(InputAction action, InputPromptManager.DeviceType deviceType, out string deviceLayoutName, out string controlPath)
    {
        deviceLayoutName = string.Empty;
        controlPath = string.Empty;
        if (action == null)
        {
            return string.Empty;
        }

        var group = deviceType == InputPromptManager.DeviceType.Gamepad ? GamepadBindingGroup : KeyboardMouseBindingGroup;
        var index = FindBindingIndex(action, group);
        if (index < 0)
        {
            index = FindFallbackBindingIndex(action, deviceType);
        }

        if (index < 0)
        {
            return string.Empty;
        }

        var text = action.GetBindingDisplayString(
            index,
            out deviceLayoutName,
            out controlPath,
            InputBinding.DisplayStringOptions.DontUseShortDisplayNames | InputBinding.DisplayStringOptions.DontIncludeInteractions);

        if (deviceType == InputPromptManager.DeviceType.Gamepad)
        {
            // A usage binding ("*/{Submit}", "*/{Cancel}") is the pad's south or east button.
            var path = action.bindings[index].effectivePath ?? string.Empty;
            if (path.Contains("{Submit}"))
            {
                controlPath = "buttonSouth";
                deviceLayoutName = string.Empty;
            }
            else if (path.Contains("{Cancel}") || path.Contains("{Back}"))
            {
                controlPath = "buttonEast";
                deviceLayoutName = string.Empty;
            }

            // A generic "<Gamepad>/..." binding is reported with the layout of whichever pad the Input System finds
            // first; the icon must match the pad the player is actually holding.
            if (IsGenericGamepadLayout(deviceLayoutName) || path.StartsWith("<Gamepad>") || path.StartsWith("*/"))
            {
                deviceLayoutName = InputDeviceTracker.GamepadLayout;
            }
        }

        return text;
    }

    /// <summary>Resolves the action for the device kind the player is using now.</summary>
    public static string Resolve(InputAction action, out string deviceLayoutName, out string controlPath)
    {
        return Resolve(action, InputDeviceTracker.Current, out deviceLayoutName, out controlPath);
    }

    /// <summary>
    /// The icon and display text of the action's binding for the device in use. Returns false when the library has
    /// no icon; <paramref name="bindingText"/> is still filled so the caller can show the key name instead.
    /// </summary>
    public static bool TryGetIcon(InputAction action, InputBindingIconLibrary library, out Sprite icon, out string bindingText)
    {
        icon = null;
        bindingText = Resolve(action, out var layout, out var path);
        return library != null && !string.IsNullOrWhiteSpace(path) && library.TryGetIcon(layout, path, out icon);
    }

    /// <summary>
    /// Short name of the action's binding for the device kind, as a player reads it on screen: "E", "LMB", "Space"
    /// on keyboard and mouse; "A", "RT", "LB" on an Xbox-style pad; "Cross", "R2", "L1" on a PlayStation pad.
    /// </summary>
    public static string ResolveShort(InputAction action, InputPromptManager.DeviceType deviceType)
    {
        var text = Resolve(action, deviceType, out var layout, out var path);
        if (deviceType == InputPromptManager.DeviceType.Gamepad)
        {
            var name = GamepadControlName(path, layout);
            return string.IsNullOrEmpty(name) ? text : name;
        }

        if (action == null || string.IsNullOrEmpty(path))
        {
            return text;
        }

        var group = KeyboardMouseBindingGroup;
        var index = FindBindingIndex(action, group);
        if (index < 0)
        {
            index = FindFallbackBindingIndex(action, deviceType);
        }

        return index >= 0 ? action.GetBindingDisplayString(index, InputBinding.DisplayStringOptions.DontIncludeInteractions) : text;
    }

    /// <summary>Short name of the action's binding for the device the player is using now.</summary>
    public static string ResolveShort(InputAction action)
    {
        return ResolveShort(action, InputDeviceTracker.Current);
    }

    /// <summary>True when the layout is a PlayStation pad (DualShock or DualSense).</summary>
    public static bool IsPlayStationLayout(string layout)
    {
        return LayoutIs(layout, "DualShockGamepad") || LayoutIs(layout, "DualSenseGamepadHID");
    }

    /// <summary>True when the layout is a Nintendo Switch Pro controller (A and B, X and Y swap places).</summary>
    public static bool IsSwitchLayout(string layout)
    {
        return LayoutIs(layout, "SwitchProControllerHID");
    }

    /// <summary>
    /// The name printed on a gamepad control for this pad family, from a control path such as "buttonSouth",
    /// "rightTrigger" or "dpad/up". Empty for paths it does not know.
    /// </summary>
    public static string GamepadControlName(string controlPath, string layout)
    {
        if (string.IsNullOrEmpty(controlPath))
        {
            return string.Empty;
        }

        var ps = IsPlayStationLayout(layout);
        var nx = !ps && IsSwitchLayout(layout);
        switch (controlPath.Trim().ToLowerInvariant())
        {
            case "buttonsouth": return ps ? "Cross" : nx ? "B" : "A";
            case "buttoneast": return ps ? "Circle" : nx ? "A" : "B";
            case "buttonwest": return ps ? "Square" : nx ? "Y" : "X";
            case "buttonnorth": return ps ? "Triangle" : nx ? "X" : "Y";
            case "leftshoulder": return ps ? "L1" : nx ? "L" : "LB";
            case "rightshoulder": return ps ? "R1" : nx ? "R" : "RB";
            case "lefttrigger": return ps ? "L2" : nx ? "ZL" : "LT";
            case "righttrigger": return ps ? "R2" : nx ? "ZR" : "RT";
            case "leftstickpress": return ps || nx ? "L3" : "LS";
            case "rightstickpress": return ps || nx ? "R3" : "RS";
            case "start": return ps ? "Options" : nx ? "+" : "Menu";
            case "select": return ps ? "Share" : nx ? "-" : "View";
            case "leftstick": return "Left Stick";
            case "rightstick": return "Right Stick";
            case "dpad": return "D-Pad";
            case "dpad/up": return "D-Pad Up";
            case "dpad/down": return "D-Pad Down";
            case "dpad/left": return "D-Pad Left";
            case "dpad/right": return "D-Pad Right";
            default: return string.Empty;
        }
    }

    private static bool LayoutIs(string layout, string family)
    {
        if (string.IsNullOrEmpty(layout))
        {
            return false;
        }

        if (string.Equals(layout, family, System.StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        try
        {
            return UnityEngine.InputSystem.InputSystem.IsFirstLayoutBasedOnSecond(layout, family);
        }
        catch (System.Exception)
        {
            return false;
        }
    }

    private static bool IsGenericGamepadLayout(string layout)
    {
        return string.IsNullOrEmpty(layout) || string.Equals(layout, "Gamepad", System.StringComparison.OrdinalIgnoreCase);
    }

    private static int FindBindingIndex(InputAction action, string group)
    {
        var bindings = action.bindings;
        for (var i = 0; i < bindings.Count; i++)
        {
            var binding = bindings[i];
            if (binding.isComposite || binding.isPartOfComposite)
            {
                continue;
            }

            if (HasBindingGroup(binding.groups, group) && MatchesDevice(binding.effectivePath, group == GamepadBindingGroup
                    ? InputPromptManager.DeviceType.Gamepad
                    : InputPromptManager.DeviceType.KeyboardMouse))
            {
                return i;
            }
        }

        return -1;
    }

    private static int FindFallbackBindingIndex(InputAction action, InputPromptManager.DeviceType deviceType)
    {
        var bindings = action.bindings;
        for (var i = 0; i < bindings.Count; i++)
        {
            var binding = bindings[i];
            if (binding.isComposite || binding.isPartOfComposite)
            {
                continue;
            }

            if (MatchesDevice(binding.effectivePath, deviceType))
            {
                return i;
            }
        }

        return -1;
    }

    private static bool HasBindingGroup(string groups, string group)
    {
        if (string.IsNullOrEmpty(groups))
        {
            return false;
        }

        foreach (var part in groups.Split(';'))
        {
            if (part.Trim() == group)
            {
                return true;
            }
        }

        return false;
    }

    // A binding belongs to a device kind by its path; a rebind can move it to another device, so the group alone
    // is not enough. Paths with no device ("*/{Submit}") match either kind.
    private static bool MatchesDevice(string path, InputPromptManager.DeviceType deviceType)
    {
        if (string.IsNullOrEmpty(path))
        {
            return false;
        }

        var isPad = path.Contains("<Gamepad>") || path.Contains("<XInputController>") || path.Contains("<DualShockGamepad>")
                    || path.Contains("<DualSenseGamepadHID>") || path.Contains("<SwitchProControllerHID>");
        var isKeyMouse = path.Contains("<Keyboard>") || path.Contains("<Mouse>") || path.Contains("<Pointer>");
        if (!isPad && !isKeyMouse)
        {
            return true;
        }

        return deviceType == InputPromptManager.DeviceType.Gamepad ? isPad : isKeyMouse;
    }
}
}
