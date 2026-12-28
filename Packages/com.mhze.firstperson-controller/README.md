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
on crouch, or when the player stops moving. Pressing sprint also ends a toggled crouch. While the game
stands still (`Time.timeScale` 0, a pause menu) nothing is read: a run that was switched on or a button that is held goes on
afterwards, and a crouch button pressed meanwhile belongs to the menu. Leave the sprint and crouch actions enabled for it.
`FirstPersonController.RunsByDefault` (off) turns it round for a part of the game, a fight say: moving means running and the
same button makes the player walk. `EnableRun(false)` and crouching still stop it, and it comes back without a press.
`SpeedFovScale` takes the wider view of running back where the player starts and stops all the time.

For a part of the game where walking is never wanted (a chase, 1.18.0): with `SprintButtonWalks` false the button does nothing while he runs by
default, so a habit of holding it does no harm. `HoldToCrouch` makes crouch a held button on every device, over both toggle settings;
a toggle that is on then ends. `KeepCrouched` holds him down as if the button were held, for a slide that must be long enough
even after a tap; read `IsCrouchButtonHeld`, `IsCrouchButtonPressed`, `HasRoomToStand` for it. `FullStickAt` (1) is how far a stick must be
pushed for the full speed. By default none of them changes anything, and they are the game's to set back.

## Head motion (1.14.0)

The head moves as a real one does: six movements over a stride (up, side, forward, nod, turn, lean), a landing with weight on
every footfall, the body leaning into a start, a stop and a turn, no two steps alike, and breathing while standing.
Assign an `FPCHeadMotionProfile` (**Create > First Person Controller > Head Motion Profile**) as `Head Motion` on the
`FPCSettings`; without one there is no such motion (the older `FPCHeadbobSettings` sine waves still work then).

- **Versions.** A profile holds whole versions of the walking and running and plays the one in `version` (big buttons on top of
  its inspector, also in Play Mode). A new profile has three, `FPCHeadMotionPresets`: natural, heavy, and rough like a body
  camera. Their strides are those of real people from the CMU motion capture database.
- **Stronger or weaker**: `strength` for everything, `location`, `rotation`, `impact` and `unevenness` for a part of it. 1 = as the
  version was made, up to 3. `roll` is the tilt to the left and right alone, from every source (stride, landing, turning, strafing):
  0.33 by default, because the 1 of real people is a lot on a screen.
- **Soft or hard landings**: `landingSoftness`, 0 to 1, default 0.7. 0 plays the curves as they are: a dead stop and a short shake.
  Above it knees, hips and neck give way: the fall runs out over about a tenth of a second into a round low point, the turning comes a little later, the
  shake becomes one slow nod. The size stays about the same (`cushionKeepsSize`), only the suddenness goes: running in the
  heavy version from 7 g to about 3 g; people measured 2 g. `cushionSeconds` and `cushionNodLonger` say how much 1 is. What is carried follows the softened head.
- **The feet lead.** With a visible body (First Person Body: `FirstPersonLegs`), call every frame `FootComing(left, seconds,
  interval, weight)` with its `TryGetNextStep`, and `FootLanded(left, weight)` on its `Stepped`: the head falls with the foot
  and takes the blow when it lands. Without calls, or when they stop, the distance really walked sets the rhythm
  (`strideLength`), the feet land by themselves and `stopSteps` adds the small steps after stopping. The stride goes a little faster or slower to keep
  step (`keepsStep`); it never stops to wait for a foot, which looked like a hang at every step. Nothing happens against a
  wall or on a lift. The same at every frame rate.
- **Calm eyes**: a version's `steadyDistance` (metres, 0 = off) turns the picture against the movement of the head, so the point he looks at that far ahead
  stays still, as real eyes do. Much turning while running makes players sick; travel does not.
- **One flowing move**: a landing that starts when the foot is down is a second fall after the first. For a step that sinks and rises in one, put the whole
  step into `up` (lowest about 0.07 s after the foot) and leave the four landing numbers at 0. `settleSeconds` lets the steps die down slowly when he stops.
- **Long frames**: after one longer than `longestFrame` the head goes on from where the picture was. The camera follows the body evenly at frames of any length.
- Landing on the ground again within `FPCSettings.landingAgainSeconds` (running down stairs) keeps `landingAgainShare` of the landing effect and blends with the last one.
- **The camera's own local pose is yours.** All this controller adds (steps, landings, tilt) sits on the object that carries the camera, written anew every
  frame. A script may push the camera itself for a while (`localPosition += blow`, later `-= blow`: a shot, a hit) or pose it, at any moment of the frame,
  also while he lands or is placed somewhere: nothing is left behind. Where he looks without all that: the body's yaw and the camera pivot's pitch.
- **The aim stays true.** The position is on the camera all the time; nod, turn and lean are on it only while the picture is
  drawn (`Application.onBeforeRender` to the end of rendering). Rays, shots and scripts that read or pose the camera meet the look the
  player chose. That point moves a little in the picture: add `AimOnScreen` (half screen heights from the middle) to a
  crosshair and it marks it exactly. Something that must match the drawn picture but is made before it (a planar mirror) turns
  its camera by `PictureTurn`. A script that draws the player's camera itself (a photo, a film) gets the turned picture too.
- **Fades by itself** when the game takes the walking or the view: `DisableControls`, `HoldBody`, `HoldLook`,
  `ForceLookAt`, a soft look lock, `EnableMove(false)`, `EnableLook(false)`, a seat. In the air the steps fade; the landing is
  the settings' own landing effect. `SetPosition` farther than 1 m away is a cut. With the component switched off while time
  stands still (a pause menu) the picture stays as it is.
- `HeadMotionStrength` (0 = off, 1 = as in the profile) is for an options menu. `HeadMotionScale` (1 = unchanged) multiplies
  it for a moment of play, such as aiming: it applies at once, so ease it from the caller and set it back to 1 afterwards.
- `FPCCarriedMotion` on an arm rig, torch or weapon straight under the camera gives it a weight: it comes after the head and
  swings a little past it (`carriedShare`, `carriedSwing`, `carriedHold`) instead of being glued to the screen.
- `HeadMotion` gives the offset, turn and place in the stride (0 = left foot lands, 0.5 = right), so other motion can keep step.

The profile's curves (read live, so edits show at once in Play Mode). In a version:

| Field | x | y |
| --- | --- | --- |
| `walk`, `run`: `up`, `side`, `forward`, `nod`, `turn`, `lean` | one stride: 0 = left foot lands, 0.5 = right; loops | metres and degrees |
| `landing` | seconds after a foot landed | 1 = the gait's `landingDrop`, `landingNod`, `landingLean`, `landingForward`; below 0 = thrown back |
| `start.move`, `stop.move`, `turn.move` | seconds after a change of speed | 1 = `metres`, `drop`, `degrees` for each metre per second |

Shared by the versions: `sizeBySpeed`, `runBySpeed` and `strideLength` (x = speed), `stopSteps`, `breath`, `shift` and `effort`. Everything
else is a plain number with a tooltip.

Changed since 1.11.0: a profile made with it takes the new defaults (its old curves are gone), and `FootLanded` wants to know which foot.

## Scripted control

- `ForceLookAt`, `StopForceLook`: turn the view toward a point or transform (measured from the player's feet), along `FPCSettings.forceLookCurve`
  and with the speed the view already has. With a duration the player's own look adds on top all the while; without one the view is held until
  `StopForceLook`, which lets it slow down instead of stopping dead and gives the look back at once.
  `SetRotation` ends one with a duration. While the controls are off it does not turn him: use `TurnView` then.
- `ForceMoveTo`, `StopForceMove`: walk the player to a position.
- `SetPosition` moves the player and leaves the view alone (safe every frame while they look around);
  `SetRotation` and `SetPositionAndRotation` also set where they face.
- `HoldBody(owner)` / `ReleaseBody(owner)` stop walking, jumping, gravity and motion effects for a scripted
  moment while looking keeps working. Prefer this to `DisableControls` for scripted moments.
- `HoldLook(owner)` / `ReleaseLook(owner)` hold the view still while the player uses the mouse cursor on UI
  (answer buttons, a picker): look input is ignored and a click does not recapture the cursor; walking keeps
  working. The caller shows the cursor. The dialog package does this for its questions by itself.
- `TurnView(yaw, pitch)` turns the view by a delta with the player's own look input added on top;
  `CameraRoll` banks it (set back to 0 it levels out in a moment). Together with `HoldBody` they drive a camera ride the player can still look around in.
- `EnableControls` / `DisableControls` switch every input off or on (looking too).
- `EnableMove`, `EnableRun`, `EnableJump`, `EnableCrouch`, `EnableLook` switch one input.
- **No jumps at a hand-over.** When a script takes or places the player within a metre of where he is, the eyes catch up with the body, what shows
  of a jump or a landing runs out, and the field of view goes on from the last picture. A `SetPosition` farther away is a cut: everything starts clean.
- `CameraHeightOffset` raises or lowers the eyes (metres, negative lowers).
- `WalkSpeedHere` / `RunSpeedHere` set the walk and run speed (m/s) for one place (a slow house, say); 0 = the
  settings. Set them back to 0 on leaving.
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
cannot constrain a new scene position. A lock cannot start while a forced look is still turning; one that has arrived hands over to it.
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
