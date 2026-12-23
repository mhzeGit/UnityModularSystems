# First Person Controller

A compact first-person controller (CharacterController or Rigidbody driver) with walking, running,
crouching, jumping, head motion, camera effects and scripted look and move. `FirstPersonController`
is the entry point; `FPCSettings` holds the tuning values.

The controller checks headroom across the capsule width before and during standing. In hold mode,
releasing crouch under a low ceiling keeps the player crouched until the capsule clears it.

## Gamepad look (1.9.0)

Mouse look stays a delta (`sensitivity` x `inputMultiplier`). When the Look action is driven by a stick (any
non-pointer device, `FPCInput.LookFromStick`), the deflection is turned into a turn rate instead:
`stickLookSpeed` degrees per second at full deflection (x yaw, y pitch), shaped by `stickLookCurve`
(x: deflection 0..1, y: share of the speed; flat near the centre for fine aim), times `Time.deltaTime` and the
runtime sensitivity multiplier. Invert-Y applies to both. An unlocked cursor relocks on a mouse click, the
gamepad's south button, right trigger or a right-stick push.

## Gamepad toggles (1.10.0)

On a gamepad, crouch and sprint are toggles by default (`FPCSettings.toggleCrouchOnGamepad`,
`toggleSprintOnGamepad`); keyboard buttons are unaffected. A toggled sprint ends on a second press,
on crouch, or when the player stops moving. Pressing sprint also ends a toggled crouch.

## Head motion (1.11.0)

The head dips with every step, sways with every stride, settles once after stopping and breathes while standing.
Assign an `FPCHeadMotionProfile` (**Create > First Person Controller > Head Motion Profile**) as `Head Motion` on the
`FPCSettings`; without one there is no such motion (the older `FPCHeadbobSettings` sine waves still work then).

- **Driven by the distance really walked**: the rhythm fits the speed, sideways and backwards too, and nothing happens
  against a wall or on a lift. The same at every frame rate.
- **The aim stays true**: the eyes are moved and tilted a little (roll), the view is never turned. Up is the world's up,
  also when looking down.
- **Fades by itself** when the game takes the walking or the view: `DisableControls`, `HoldBody`, `HoldLook`,
  `ForceLookAt`, a soft look lock, `EnableMove(false)`, `EnableLook(false)`, a seat. In the air the steps fade; the landing is
  the settings' own landing effect. `SetPosition` farther than 1 m away is a cut.
- `HeadMotionStrength` (0 = off, 1 = as in the profile) is for an options menu. `HeadMotionScale` (1 = unchanged) multiplies
  it for a moment of play, such as aiming: it applies at once, so ease it from the caller and set it back to 1 afterwards.
- `FootLanded()`: call it when a foot of a visible body lands (First Person Body: `FirstPersonLegs.Stepped`) and the dips fall
  on the steps. With quick little steps one dip spans two or three of them: `strideLength` decides how many.
- `FPCCarriedMotion` on an arm rig, torch or weapon under the camera lets it go along partly and late instead of being glued
  to the screen. Not for a weapon with a walking motion of its own.
- `HeadMotion` gives the offset, tilt and place in the stride (0 = left foot lands, 0.5 = right), so other motion can keep step.

The profile's curves (read live, so edits show at once in Play Mode):

| Field | x | y |
| --- | --- | --- |
| `stepDrop` | one dip, 0 = the foot lands | 0 = standing height, -1 = lowest; loops |
| `stepSway` | one stride (two dips), 0 = left foot lands | -1 = far left, 1 = far right; loops |
| `strideLength`, `dropHeight`, `swayWidth`, `leanAngle` | speed, m/s | metres per stride; metres; metres to each side; degrees |
| `settle`, `settleDepth` | time over `settleSeconds`; the speed he stopped from | share of the depth; metres |
| `breath`, `effort` | one breath; speed | 0 = out, 1 = in; how out of breath it makes him, 0 to 1 |

`crouchedShare`, `stepVariation`, the breathing's lengths and heights (`x` rested, `y` out of breath) and all fade times are
plain numbers with tooltips.

## Scripted control

- `ForceLookAt`, `StopForceLook`: turn the view toward a point or transform.
- `ForceMoveTo`, `StopForceMove`: walk the player to a position.
- `SetPosition` moves the player and leaves the view alone (safe every frame while they look around);
  `SetRotation` and `SetPositionAndRotation` also set where they face.
- `HoldBody(owner)` / `ReleaseBody(owner)` stop walking, jumping, gravity and motion effects for a scripted
  moment while looking keeps working. Prefer this to `DisableControls` for scripted moments.
- `HoldLook(owner)` / `ReleaseLook(owner)` hold the view still while the player uses the mouse cursor on UI
  (answer buttons, a picker): look input is ignored and a click does not recapture the cursor; walking keeps
  working. The caller shows the cursor. The dialog package does this for its questions by itself.
- `TurnView(yaw, pitch)` turns the view by a delta with the player's own look input added on top;
  `CameraRoll` banks it. Together with `HoldBody` they drive a camera ride the player can still look around in.
- `EnableControls` / `DisableControls` switch every input off or on (looking too).
- `EnableMove`, `EnableRun`, `EnableJump`, `EnableCrouch`, `EnableLook` switch one input.
- `CameraHeightOffset` raises or lowers the eyes (metres, negative lowers).
- `SpeedMultiplier` scales walk, run and crouch speed (1 = unchanged), for sticky or heavy ground; the
  acceleration still applies, so a change eases in. Set it back to 1 afterwards.

## Soft camera lock

Call `controller.TryBeginSoftLookLock(owner, new Vector2(6f, 4f), .12f)` to anchor a temporary
look limit at the current yaw and pitch. Mouse sensitivity and invert-Y still apply. Input moves the
view with progressively stronger resistance toward the limits, with smooth camera response. Turning
back responds immediately, even after repeatedly pushing against a limit. Zero locks an axis fully.
Limits must be finite, nonnegative and below 180 degrees; smoothing must be finite and nonnegative.

Call `controller.EndSoftLookLock(owner)` on completion and cancellation. It keeps the displayed
orientation, discards pending rotation, and restores unrestricted looking without a snap.
`IsSoftLookLocked` reports whether a limit is active. A second owner cannot replace or release an
active lock (`TryBeginSoftLookLock` returns false); repeating the same owner leaves its anchor intact.
Forced look, teleport/synchronization and disabling the controller clear the lock so an old anchor
cannot constrain a new scene position. A lock cannot start during forced look or its return.
Control disabling (for example pause) preserves the lock, and zero-time frames do not accumulate input.

## Seated posture

`FirstPersonSeat` sits the player down: walking, running, jumping and crouching are switched off,
looking and every other system (interaction, pickup) keep working, and the eye drops to a seated
height. The controller, its collider and its settings are not modified.

```csharp
FirstPersonSeat seat = FirstPersonSeat.For(controller);   // adds the component when missing
seat.SitDown(stool);                                       // stool: a transform on top of the seat
// ...
seat.StandUp(exitPoint);                                   // feet on exitPoint, inputs restored
seat.Cancel(exitPoint);                                    // the same, instantly (resets, rewinds)
```

- The seat transform's **position** is the top of the seat, where the feet would rest if the
  player stood on it. Give the seat a collider so the capsule is held there. Its **forward** is
  the way the player faces when they sit; `SitDown(seat, false)` moves them without turning the view.
- `Seated` and `StoodUp` fire when the movement has finished; `IsSeated` is true from the moment
  `SitDown` is called until `StandUp` is called.
- The eyes drop through `FirstPersonController.CameraHeightOffset` (added to the crouch camera height
  every frame), so interaction rays and look tests start from the seated eye. `Eye Height Above Seat`
  and `Standing Eye Height` set how far they drop.
