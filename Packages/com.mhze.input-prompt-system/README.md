# Input Prompt System

On-screen input prompts ("Press [E] to open") that follow the player's device: keyboard and mouse or
gamepad, with binding icons from an `InputBindingIconLibrary`. Prompts are `InputPromptDefinition`
assets gathered in an `InputPromptCollection`, shown by `InputPromptManager` at the left, centre or
right anchor of an `InputPromptUI` canvas.

## Device tracking and gamepad icons (1.2.0)

`InputDeviceTracker` (static) knows whether the player last used keyboard and mouse or a gamepad, and which
gamepad. It switches on the first press, stick push or mouse move of the other device (every frame, nothing is
missed) and raises `Changed`, also when the player picks up a different pad. Read `Current`, `IsGamepad`,
`LastGamepad` or `GamepadLayout` from any script. `InputPromptManager` follows it and refreshes every prompt.

The icon library matches the real pad: an entry's layout scores by how close it is to the device's layout, so a
`DualShockGamepad` entry beats a `Gamepad` entry on a DualShock 4 or DualSense, and Xbox pads use `Gamepad`.
Give the library entries for `Gamepad` (Xbox art) and `DualShockGamepad` (PlayStation art) with control paths
`buttonSouth`, `buttonEast`, `buttonWest`, `buttonNorth`, `leftShoulder`, `rightShoulder`, `leftTrigger`,
`rightTrigger`, `start`, `select`, `leftStick`, `rightStick`, `leftStickPress`, `rightStickPress`, `dpad`,
`dpad/up`, `dpad/down`, `dpad/left`, `dpad/right`. Usage bindings (`*/{Submit}`, `*/{Cancel}`) map to the south
and east buttons on a pad.

When the library has no icon, the prompt names the button in brackets ("Press [Y] to interact"), never
"Press to interact".

### Prompts and hints for any action

```csharp
promptManager.ShowActionPrompt("eat", InputPromptLocation.Center, eatAction, "Press", "to eat"); // icon follows the device
promptManager.TryGetBindingIcon(action, out Sprite icon, out string text);                       // for your own UI
PromptBindingResolver.ResolveShort(action);   // "E", "LMB" / "Y", "RT" (Xbox) / "Triangle", "R2" (PlayStation)
PromptBindingResolver.GamepadControlName("buttonSouth", InputDeviceTracker.GamepadLayout); // "A" or "Cross"
```

Binding lookup ignores interactions (a Hold binding reads "E", not "Hold E") and follows rebinds.

## Hold progress ring (1.1.0)

For hold-to-interact actions, a ring around the centre of the screen fills while the key is held and
shows how much of the hold is left. Keep the normal prompt (with its key icon) on screen and drive the
ring from the hold:

```csharp
promptManager.ShowHoldProgress(holdSeconds); // hold started: ring pops in and fills over holdSeconds
promptManager.CompleteHoldProgress();        // hold finished: ring bursts outward and fades
promptManager.CancelHoldProgress();          // let go early: ring drains, shrinks and fades
promptManager.SetHoldProgress(0.4f);         // optional: drive the fill yourself (stops the auto fill)
```

The fill advances with game time (`Time.deltaTime`), like a hold timer; the pop, burst and drain use
real time so they finish even if the completed interaction pauses the game.

`InputPromptUI` creates the ring (`InputPromptHoldRing`) at the centre of its root canvas the first
time it is needed, or uses the one assigned to its `Hold Ring` field. The ring generates its own
anti-aliased textures (dark outline, track, radial fill, rounded caps), so it needs no art.

### Tuning: `InputPromptHoldRingProfile`

Size, colours and the three motions live in an `InputPromptHoldRingProfile` asset
(`Create > Input Prompts > Hold Ring Profile`). Assign it on the ring, or name it
`InputPromptHoldRingProfile` and put it in any `Resources/` folder; without one, built-in defaults are
used. The profile is read when a hold starts, so edits apply from the next hold, also in Play Mode.

| Field | Meaning |
| --- | --- |
| `diameter`, `thickness`, `outlineWidth`, `offset` | Ring size in canvas units (1920x1080 reference), offset from screen centre |
| `outlineColor`, `trackColor`, `fillColor` | Dark outline, empty track, fill colour by progress (gradient, left = start) |
| `appearDuration` + `appearCurve`, `appearStartScale` | Pop-in. y: 0 = invisible at the start scale, 1 = full size and opaque; above 1 overshoots |
| `completeDuration` + `completeCurve`, `completeScale` | Burst. y: 0 = full ring at rest, 1 = grown to the complete scale and faded out |
| `cancelDuration` + `cancelCurve`, `cancelScale` | Drain. y: 0 = as it was when let go, 1 = drained, shrunk and faded out |

The fill itself is never eased: it always shows the true share of the hold.
