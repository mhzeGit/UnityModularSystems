// Defines a single prompt as a reusable asset. Stores the on-screen text (like "Press" and "to interact"), the input action it refers to, which binding group to use for keyboard+mouse vs gamepad, and where on screen it appears. Can convert the current input binding into a readable display string (e.g. "E") or extract the raw device-and-control-path info so the icon library can find the correct sprite.

using UnityEngine;
using UnityEngine.InputSystem;

namespace MHZE.InputPromptSystem
{
[CreateAssetMenu(fileName = "InputPromptDefinition", menuName = "Input Prompts/Input Prompt Definition")]
public class InputPromptDefinition : ScriptableObject
{
    [SerializeField] private string key;
    [SerializeField] private string prefixText = "Press";
    [SerializeField] private string suffixText = "to interact";
    [SerializeField] private InputActionReference inputAction;
    [SerializeField] private InputPromptLocation location = InputPromptLocation.Center;

    public string Key => key;
    public InputPromptLocation Location => location;
    public InputAction Action => inputAction != null ? inputAction.action : null;
    public string PrefixText => prefixText;
    public string SuffixText => suffixText;

    public string ResolveBinding(InputPromptManager.DeviceType deviceType, out string deviceLayoutName, out string controlPath)
    {
        return ResolveBindingText(deviceType, out deviceLayoutName, out controlPath);
    }

    public string BuildDisplayText(InputPromptManager.DeviceType deviceType)
    {
        var bindingText = ResolveBindingText(deviceType, out _, out _);
        return BuildDisplayText(bindingText);
    }

    public string BuildDisplayText(string bindingText)
    {
        if (string.IsNullOrWhiteSpace(bindingText))
        {
            return JoinNonEmpty(prefixText, suffixText);
        }

        return JoinNonEmpty(prefixText, bindingText, suffixText);
    }

    public bool TryResolveBindingMetadata(InputPromptManager.DeviceType deviceType, out string deviceLayoutName, out string controlPath)
    {
        _ = ResolveBinding(deviceType, out deviceLayoutName, out controlPath);
        return !string.IsNullOrWhiteSpace(controlPath);
    }

    private string ResolveBindingText(InputPromptManager.DeviceType deviceType, out string deviceLayoutName, out string controlPath)
    {
        deviceLayoutName = string.Empty;
        controlPath = string.Empty;

        if (inputAction == null || inputAction.action == null)
        {
            return string.Empty;
        }

        return PromptBindingResolver.Resolve(inputAction.action, deviceType, out deviceLayoutName, out controlPath);
    }

    private static string JoinNonEmpty(params string[] parts)
    {
        if (parts == null || parts.Length == 0)
        {
            return string.Empty;
        }

        var result = string.Empty;
        for (var i = 0; i < parts.Length; i++)
        {
            var part = parts[i];
            if (string.IsNullOrWhiteSpace(part))
            {
                continue;
            }

            result = string.IsNullOrEmpty(result) ? part.Trim() : $"{result} {part.Trim()}";
        }

        return result;
    }
}
}