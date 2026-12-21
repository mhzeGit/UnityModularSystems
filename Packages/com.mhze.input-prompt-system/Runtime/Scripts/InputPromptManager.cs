// Central controller that manages all input prompts on screen. It follows InputDeviceTracker to know whether the player is using keyboard+mouse or a gamepad (and which gamepad), looks up the right binding icon from the icon library, and coordinates prompt visibility. UI management (pool, anchors, views) is delegated to InputPromptUI. Supports both predefined prompts from a collection and fully custom ones with your own text and icon. Automatically refreshes everything when the player switches input devices. Also drives the hold progress ring (ShowHoldProgress, CompleteHoldProgress, CancelHoldProgress) for hold-to-interact prompts.

using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace MHZE.InputPromptSystem
{
public class InputPromptManager : MonoBehaviour
{
    public enum DeviceType
    {
        KeyboardMouse,
        Gamepad
    }

    private abstract class ActivePrompt
    {
        public string PromptId;
        public InputPromptLocation Location;
        public InputPromptView View;
        public abstract void Refresh(DeviceType currentDevice, InputBindingIconLibrary iconLibrary, InputPromptUI promptUI);
    }

    private sealed class DefinitionPrompt : ActivePrompt
    {
        public InputPromptDefinition Definition;
        public bool HasTextOverride;
        public string OverridePrefix;
        public string OverrideSuffix;

        public override void Refresh(DeviceType currentDevice, InputBindingIconLibrary iconLibrary, InputPromptUI promptUI)
        {
            if (View == null)
            {
                return;
            }

            if (Definition == null)
            {
                promptUI?.ReleaseView(View);
                return;
            }

            var bindingText = Definition.ResolveBinding(currentDevice, out var deviceLayoutName, out var controlPath);
            Sprite icon = null;
            if (iconLibrary != null && !string.IsNullOrWhiteSpace(controlPath))
            {
                iconLibrary.TryGetIcon(deviceLayoutName, controlPath, out icon);
            }

            var prefix = HasTextOverride ? OverridePrefix : Definition.PrefixText;
            var suffix = HasTextOverride ? OverrideSuffix : Definition.SuffixText;

            if (icon == null)
            {
                // No icon for this control: name the key in the text so the prompt never reads "Press to interact".
                var shortText = Definition.Action != null
                    ? PromptBindingResolver.ResolveShort(Definition.Action, currentDevice)
                    : bindingText;
                var key = string.IsNullOrWhiteSpace(shortText) ? string.Empty : $"[{shortText}]";
                suffix = JoinNonEmpty(prefix, key, suffix);
                prefix = string.Empty;
            }

            View.SetContent(icon, prefix, suffix);
            View.SetVisible(true);
        }
    }

    private sealed class CustomPrompt : ActivePrompt
    {
        public string CustomPrefix;
        public string CustomSuffix;
        public Sprite CustomIcon;

        public override void Refresh(DeviceType currentDevice, InputBindingIconLibrary iconLibrary, InputPromptUI promptUI)
        {
            if (View == null)
            {
                return;
            }

            View.SetContent(CustomIcon, CustomPrefix, CustomSuffix);
            View.SetVisible(true);
        }
    }

    private sealed class ActionPrompt : ActivePrompt
    {
        public InputAction Action;
        public string Prefix;
        public string Suffix;

        public override void Refresh(DeviceType currentDevice, InputBindingIconLibrary iconLibrary, InputPromptUI promptUI)
        {
            if (View == null)
            {
                return;
            }

            PromptBindingResolver.Resolve(Action, currentDevice, out var layout, out var path);
            var bindingText = PromptBindingResolver.ResolveShort(Action, currentDevice);
            Sprite icon = null;
            if (iconLibrary != null && !string.IsNullOrWhiteSpace(path))
            {
                iconLibrary.TryGetIcon(layout, path, out icon);
            }

            if (icon != null)
            {
                View.SetContent(icon, Prefix, Suffix);
            }
            else
            {
                var key = string.IsNullOrWhiteSpace(bindingText) ? string.Empty : $"[{bindingText}]";
                View.SetContent(null, string.Empty, JoinNonEmpty(Prefix, key, Suffix));
            }

            View.SetVisible(true);
        }
    }

    [Header("Data")]
    [SerializeField] private InputPromptCollection inputPromptCollection;
    [SerializeField] private InputBindingIconLibrary bindingIconLibrary;

    [Header("UI")]
    [SerializeField] private InputPromptUI promptUI;

    [Header("Settings")]
    [SerializeField] private bool promptSystemEnabled = true;

    private readonly Dictionary<string, ActivePrompt> activePrompts = new();

    private DeviceType currentDevice = DeviceType.KeyboardMouse;

    public bool PromptSystemEnabled => promptSystemEnabled;

    /// <summary>The device kind prompts are showing icons for.</summary>
    public DeviceType CurrentDevice => currentDevice;

    /// <summary>The icon library prompts use; game scripts can use it for their own hints.</summary>
    public InputBindingIconLibrary BindingIconLibrary => bindingIconLibrary;

    private void OnEnable()
    {
        UnityEngine.InputSystem.InputSystem.onActionChange += HandleActionChange;
        InputDeviceTracker.Changed += HandleTrackerChanged;
        currentDevice = InputDeviceTracker.Current;
        RefreshAllPrompts();
    }

    private void OnDisable()
    {
        UnityEngine.InputSystem.InputSystem.onActionChange -= HandleActionChange;
        InputDeviceTracker.Changed -= HandleTrackerChanged;
    }

    private void HandleTrackerChanged(DeviceType deviceType)
    {
        // Also raised when the player picks up a different gamepad (Xbox to PlayStation): refresh the icons.
        currentDevice = deviceType;
        RefreshAllPrompts();
    }

    public void ShowPrompt(string promptKey)
    {
        ShowPrompt(promptKey, promptKey);
    }

    public void ShowPrompt(string promptKey, string promptId)
    {
        ShowPrompt(promptKey, promptId, string.Empty, string.Empty, false);
    }

    public void ShowPrompt(string promptKey, string promptId, string overridePrefix, string overrideSuffix)
    {
        ShowPrompt(promptKey, promptId, overridePrefix, overrideSuffix, true);
    }

    private void ShowPrompt(string promptKey, string promptId, string overridePrefix, string overrideSuffix, bool hasTextOverride)
    {
        if (!promptSystemEnabled)
        {
            return;
        }

        if (string.IsNullOrWhiteSpace(promptKey) || string.IsNullOrWhiteSpace(promptId))
        {
            Debug.LogWarning("[InputPromptManager] Prompt key and prompt id are required.");
            return;
        }

        if (inputPromptCollection == null)
        {
            Debug.LogWarning("[InputPromptManager] InputPromptCollection is not assigned.");
            return;
        }

        if (!inputPromptCollection.TryGetPrompt(promptKey, out var definition) || definition == null)
        {
            Debug.LogWarning($"[InputPromptManager] Prompt key '{promptKey}' was not found in InputPromptCollection.");
            return;
        }

        HidePrompt(promptId);
        HidePromptsAtLocation(definition.Location, promptId);

        var view = promptUI != null ? promptUI.GetView(definition.Location) : null;
        if (view == null)
        {
            return;
        }

        var prompt = new DefinitionPrompt
        {
            PromptId = promptId,
            Location = definition.Location,
            Definition = definition,
            View = view,
            HasTextOverride = hasTextOverride,
            OverridePrefix = overridePrefix,
            OverrideSuffix = overrideSuffix
        };

        activePrompts[promptId] = prompt;
        RefreshPrompt(prompt);
    }

    public void ShowCustomPrompt(string promptId, InputPromptLocation location, string text, Sprite icon = null)
    {
        ShowCustomPrompt(promptId, location, string.Empty, text, icon);
    }

    public void ShowCustomPrompt(string promptId, InputPromptLocation location, string prefix, string suffix, Sprite icon = null)
    {
        if (!promptSystemEnabled)
        {
            return;
        }

        if (string.IsNullOrWhiteSpace(promptId))
        {
            Debug.LogWarning("[InputPromptManager] Prompt id is required.");
            return;
        }

        HidePrompt(promptId);
        HidePromptsAtLocation(location, promptId);

        var view = promptUI != null ? promptUI.GetView(location) : null;
        if (view == null)
        {
            return;
        }

        var prompt = new CustomPrompt
        {
            PromptId = promptId,
            Location = location,
            View = view,
            CustomPrefix = prefix,
            CustomSuffix = suffix,
            CustomIcon = icon
        };

        activePrompts[promptId] = prompt;
        RefreshPrompt(prompt);
    }

    /// <summary>
    /// Shows a prompt for any input action, with the icon of its binding for the device in use (keyboard key,
    /// mouse button or gamepad button). The icon follows device switches while the prompt is up. With no icon in
    /// the library, the binding's name is shown in brackets between prefix and suffix.
    /// </summary>
    public void ShowActionPrompt(string promptId, InputPromptLocation location, InputAction action, string prefix, string suffix)
    {
        if (!promptSystemEnabled)
        {
            return;
        }

        if (string.IsNullOrWhiteSpace(promptId) || action == null)
        {
            Debug.LogWarning("[InputPromptManager] Prompt id and action are required.");
            return;
        }

        HidePrompt(promptId);
        HidePromptsAtLocation(location, promptId);

        var view = promptUI != null ? promptUI.GetView(location) : null;
        if (view == null)
        {
            return;
        }

        var prompt = new ActionPrompt
        {
            PromptId = promptId,
            Location = location,
            View = view,
            Action = action,
            Prefix = prefix,
            Suffix = suffix
        };

        activePrompts[promptId] = prompt;
        RefreshPrompt(prompt);
    }

    /// <summary>Icon and display text of the action's binding for the device in use, from this manager's library.</summary>
    public bool TryGetBindingIcon(InputAction action, out Sprite icon, out string bindingText)
    {
        return PromptBindingResolver.TryGetIcon(action, bindingIconLibrary, out icon, out bindingText);
    }

    public void HidePrompt(string promptId)
    {
        if (string.IsNullOrWhiteSpace(promptId))
        {
            return;
        }

        if (!activePrompts.TryGetValue(promptId, out var prompt))
        {
            return;
        }

        if (promptUI != null)
        {
            promptUI.ReleaseView(prompt.View);
        }

        activePrompts.Remove(promptId);
    }

    // A screen anchor can only display one prompt at a time. Without this, an interact prompt and a
    // use prompt (or any two prompts sharing a location) can both be shown by unrelated systems at the
    // same time and their views pile up on top of each other in the same anchor instead of the newer
    // one replacing the older one.
    private void HidePromptsAtLocation(InputPromptLocation location, string exceptPromptId)
    {
        if (activePrompts.Count == 0)
        {
            return;
        }

        List<string> conflicting = null;
        foreach (var kvp in activePrompts)
        {
            if (kvp.Key == exceptPromptId || kvp.Value.Location != location)
            {
                continue;
            }

            (conflicting ??= new List<string>()).Add(kvp.Key);
        }

        if (conflicting == null)
        {
            return;
        }

        for (var i = 0; i < conflicting.Count; i++)
        {
            HidePrompt(conflicting[i]);
        }
    }

    /// <summary>Shows the ring around the screen centre and fills it over <paramref name="holdSeconds"/> of game time.</summary>
    public void ShowHoldProgress(float holdSeconds)
    {
        if (!promptSystemEnabled || promptUI == null)
        {
            return;
        }

        promptUI.HoldRing.Begin(holdSeconds);
    }

    /// <summary>Sets the ring's fill (0 to 1) directly, for holds whose progress is not plain time.</summary>
    public void SetHoldProgress(float normalized)
    {
        if (promptUI == null)
        {
            return;
        }

        promptUI.HoldRing.SetProgress(normalized);
    }

    /// <summary>The hold succeeded: the ring fills and bursts away.</summary>
    public void CompleteHoldProgress()
    {
        if (promptUI == null)
        {
            return;
        }

        promptUI.HoldRing.Complete();
    }

    /// <summary>The hold was let go or interrupted: the ring drains away.</summary>
    public void CancelHoldProgress()
    {
        if (promptUI == null)
        {
            return;
        }

        promptUI.HoldRing.Cancel();
    }

    public void HidePromptByKey(string promptKey)
    {
        HidePrompt(promptKey);
    }

    public void HideAllPrompts()
    {
        if (promptUI != null)
        {
            promptUI.ReleaseAllViews();
        }

        activePrompts.Clear();
    }

    public void SetPromptSystemEnabled(bool enabled)
    {
        promptSystemEnabled = enabled;

        if (!enabled)
        {
            HideAllPrompts();
            if (promptUI != null)
            {
                promptUI.HoldRing.HideImmediate();
            }
        }
    }

    private void Update()
    {
        // Poll every frame so a single button press switches the icons; the tracker raises Changed.
        InputDeviceTracker.Poll();
    }

    private void RefreshAllPrompts()
    {
        if (activePrompts.Count == 0)
        {
            return;
        }

        foreach (var prompt in activePrompts.Values)
        {
            RefreshPrompt(prompt);
        }
    }

    private void RefreshPrompt(ActivePrompt prompt)
    {
        if (prompt?.View == null)
        {
            return;
        }

        prompt.Refresh(currentDevice, bindingIconLibrary, promptUI);
    }

    private static string JoinNonEmpty(params string[] parts)
    {
        var result = string.Empty;
        for (var i = 0; i < parts.Length; i++)
        {
            if (string.IsNullOrWhiteSpace(parts[i]))
            {
                continue;
            }

            result = result.Length == 0 ? parts[i].Trim() : $"{result} {parts[i].Trim()}";
        }

        return result;
    }

    private void HandleActionChange(object changedObject, InputActionChange change)
    {
        if (change != InputActionChange.BoundControlsChanged)
        {
            return;
        }

        if (activePrompts.Count == 0)
        {
            return;
        }

        RefreshAllPrompts();
    }
}
}
