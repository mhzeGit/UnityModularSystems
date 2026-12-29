# First Person Body

A visible lower body for a first-person player: legs that step with foot IK, and footsteps that know what they stand on.

## Set up

1. Put a rigged character model (any rest pose, no Animator needed) under an empty **Body** object, and the Body under
   the player root (the object that turns with the view's yaw). Turn the model child so the character stands upright
   facing the Body's forward, with its hips over the Body's origin (about 0.1 m behind it keeps the chest under the eyes).
2. Add **FirstPersonLegs** to the Body and assign the model, both legs' thigh, calf, foot and toe bones, and the bones
   to hide (e.g. the neck and both collarbones: head and arms shrink to a point, so looking down shows the chest, belly
   and legs; a separate first-person arm stays the visible arm).
3. Add **Footsteps** with a **Footstep Surface Library** (`Create > MHZE > First Person Body`), an AudioSource routed to
   your sound effects mixer, and optionally a dust particle prefab (world space, no emission of its own: the steps emit).
4. With the MHZE First Person Controller installed, add **FirstPersonBodyLink**: the hips follow the camera pivot down
   when crouching, the body moves with the controller's smoothed camera (`View`) so it stays put in view, and the body
   hides while seated (`FirstPersonSeat`). This part compiles only when that package is
   installed (`MHZE_FIRSTPERSON_BODY_FPC`).

## Legs (`FirstPersonLegs`)

- Each frame the bones are reset to the bind pose, then a two-bone IK puts each ankle over its foot point, knees bending
  forward and slightly out. The foot is laid flat on the ground normal (bind-pose toe splay kept, toes `Foot Pitch` down),
  with the step's roll on top.
- Walking: a planted foot never slides. It stays where it landed until the body has carried it half the stance,
  `min(2 x stepReach, speed x maxStanceTime)`, behind its rest spot under the hip (the leg stretched back), then swings to
  half the stance ahead. The swing lasts `duration`, or `swingShare` of the other foot's planted time if that is less, and
  a foot lifts only while the other is down, so one foot is always on the ground and both are for a moment each step (a
  walk, not a hop). A foot lands short of half the stance when the other is due to lift soon, which keeps the left and
  right steps evenly spaced. The first step when starting to move
  goes at once. A lifting foot aims at where its rest spot will be when it lands, plus half the stance, and re-aims every
  frame, so speeding up, stopping or turning mid-step lands right. A planted foot farther than `maxReach` from its rest
  spot (a fast turn) steps at once; if the other foot is still in the air then, that swing lands sooner instead, so the
  planted leg never stretches. The step rate follows from the reach: steps per second = speed / ((1 + swingShare) x
  stepReach), so longer legs (`Leg Scale`) with a longer `stepReach` take fewer steps.
- Running (1.11.0): with `mostSteps` set, he takes no more steps a second than that. When the reach alone would need more, both feet
  leave the ground for a moment between two steps: each foot still lands `stepReach` ahead and lifts as far behind, one step time
  after the other. Steps differ in time and weight (`timingVariation`, `weightVariation`, `heavyEvery`; more on stairs and with
  `Roughness`), and after stopping the feet come back under him in quick small steps (`stopStepDuration`).
- `TryGetNextStep` tells which foot lands next, in how many seconds and how hard, for motion that has to meet it (a head motion).
- On steep stairs the ground under the middle of the body is lower than the feet: `Standing`, set by the controller link, keeps the legs
  walking there instead of taking the air pose.
- `Leg Scale` lengthens the thighs and calves (the shoes keep their size); the hips rise to match.
- The hips sink (up to `Max Stride Drop`) so a planted foot far ahead or behind is reached with a bent knee instead of a
  stretched leg. A planted foot still out of reach behind raises its heel, pivoting on the toe joint, instead of
  being dragged: the toes stay where they were planted.
- `View` (optional, with `Eye`): the camera the player sees through. When it trails the eyes (smoothing, head bob) the
  body moves sideways with it, up to `Max View Lag`, so it does not slide around the view; height stays with the player.
  `Look Down Shift` (curve: x = how far the view looks down, y = metres) moves the visible body back as the view looks down
  (0.22 m straight down by default), so the cut-off chest stays out of view; the feet's rest spots move back with it, so
  the legs stay under the hips (standing, the feet step back to them).
- Standing: a foot farther than `Idle Tolerance` from its rest spot (after turning on the spot) steps back, one at a time.
- Ground under each foot is a downward ray between `Max Step Up` above and `Max Step Down` below the player's feet,
  ignoring the player's own colliders and anything steeper than 60 degrees. The hips sink to the lowest foot's ground.
- In the air (no ground within 0.25 m for 0.12 s) the legs take the air pose of the `Air Profile` (`LegAirProfile`, below);
  touching down raises a landing step and the knees give (a hip dip that grows with the fall speed).
- Climbing: off the ground and hanging still (`climbAfter`, 0.2 s) with a wall within `wallReach` in front of the hips, the
  feet go onto the wall: each foot stays on its hold while the body climbs past it and steps once it is `stepReach` below
  its rest height (`footHeight` above the player's feet) or the leg can no longer reach it (a long pull), one foot at a
  time, lifting out from the wall. A foot stands with the ball of the foot on the rung or ledge top nearest its rest
  height (from `holdBelow` under to `holdSearch` over it; the rest height is low, under the hips, below the hands), else presses its toes against the wall there; the knees point at
  the wall. A wall farther than `wallGap` from the hips makes them lean in toward it (up to `maxLean`), so the feet reach. Climbing ends when the wall is gone (over the top), the body falls
  faster than `letGoSpeed`, or it touches ground. Nothing to call: any script that holds the player still in front of a
  wall (a ladder, a climbing wall) gets it. `IsClimbing` tells. While climbing, the bones in `Climb Hidden Bones` (e.g. the lowest spine
  bone) shrink to nothing, so the torso leaning in toward the wall does not block the view; the hips and legs stay.
- `FootBone(isLeft)` and `ToeBone(isLeft)` give the leg's foot and toe bones (read-only), for effects that follow the real feet.
- `Stepped` (a `FootStep`: ground hit, which foot, landing or not, speed, weight) fires when a foot lands.
- Hiding: setting `Visible` off moves the body back out of view, then hides it and its steps; on again, it moves back in
  with its feet starting where the player stands. With `Eye` set it also hides by itself while the eyes are below
  `Hide Below Eye` (0.65) of their standing height (a deep crouch or crawl, lying on the floor), and shows again above
  `Show Above Eye` (0.75). Scripted moments hide it with `Hide(owner)` and show it with `Unhide(owner)` (several owners
  may hide it at once; a destroyed owner stops counting). `IsShown` is true while the body is on screen in place. The motion is a curve profile
  (`Create > MHZE > First Person Body > Body Hide Profile`): x = time over `duration` (0.35 s), y = share of `distance`
  (0.7 m) moved back, 0 = in place, 1 = fully back, where it disappears; showing plays it backwards. Default: ease in.

### Kicking (`Kick`, `LegKickProfile`)

`Kick(target, profile, leftLeg)` takes one foot off the ground, brings the knee up, drives the ball of the foot to a world
point with the sole ahead and brings it back; the other foot stays down and the hips go into it. It returns false while the
body is hidden, off the ground or already kicking. `IsKicking` says while it runs; `SolePoint(isLeft)` is the ball of a foot.
The game lands its blow at `LegKickProfile.contact` (share of `duration`), when the foot is there. A target farther than the
leg reaches is met as nearly as it can be. All motion is in the profile's curves (`reach`, `chamber`, `hips`); without a
profile the defaults are used (0.45 s).

### Air profile (`LegAirProfile`)

`Create > MHZE > First Person Body > Leg Air Profile`. Read when each jump, fall or climb starts.

- `tuck` (x = vertical speed m/s, y = share of `tuckHeight` 0.3 m, plus `tuckForward`): knees up while rising (y 1 at
  +3 m/s), half at the top, legs reaching down for the ground when falling fast (y 0 at -8 m/s).
- `split` (x = seconds in the air, y = share of `splitDistance` 0.18 m): the foot still down at take-off trails, the
  other leads, like a stride held in the air.
- `toePoint` (22 degrees) toes down; `trail` (0.04 s) the feet trail the body's horizontal movement; `follow` (12/s) how
  quickly they ease into the pose.
- Long fall: after `pedalAfter` (0.4 s) of falling faster than 1 m/s the legs pedal: `pedal` (x = time along one pedal
  of `pedalPeriod` 0.75 s, looping; y = -1..1 share of `pedalDistance`, the left foot forward, the right mirrored; the
  forward foot lifts).
- Landing: `landDip` (x = time over `landTime` 0.35 s, y = share of the dip) with the dip `dipPerSpeed` x fall speed, at
  most `maxLandDip` (0.15 m).
- Climbing (above): `climbAfter`, `wallReach` (1.5 m), `wallGap` (0.45 m), `maxLean` (0.5 m), `footHeight` (0.15 m),
  `stepReach` (0.3 m), `holdSearch` (0.5 m), `holdBelow` (0.15 m), `stepTime` (0.28 s; the step's
  travel, lift and roll curves are the Step Profile's, the lift out from the wall), `letGoSpeed`.

### Step profile (`LegStepProfile`)

Procedural motion lives in a curve profile (`Create > MHZE > First Person Body > Leg Step Profile`; without one the
defaults below are used). All curves share x = swing time, 0 = the foot lifts, 1 = it lands (the footstep):

| Field | Meaning |
| --- | --- |
| `travel` | y = progress from the lift point (0) to the landing point (1) |
| `lift` | y = foot height as a fraction of `liftHeight`; ends at 0 |
| `roll` | y = sole tilt as a fraction of `rollDegrees`; +1 toes down (push off), -1 toes up (heel strike) |
| `duration` | longest a foot is in the air for one step; faster movement swings quicker so one foot stays down |
| `stepReach` | how far ahead of its rest spot a foot lands, and how far behind it lifts (m); longer = fewer steps |
| `maxReach` | a planted foot is never left farther than this from its rest spot: it steps, or the other lands sooner (m) |
| `swingShare` | a swing takes at most this share of a foot's planted time; the rest both feet are down |
| `maxStanceTime` | longest a foot stays planted while moving (s); slow walking takes shorter steps |
| `idleTolerance` | standing: how far a foot may drift before it steps back |
| `mostSteps` | x = speed (m/s), y = the most steps a second; no keys = one foot is always down |
| `runLiftHeight` | how much higher the feet lift while running (m) |
| `timingVariation`, `weightVariation`, `heavyEvery`, `heavyWeight`, `roughGround` | how much steps differ in time and in how hard they land; one in about `heavyEvery` is a heavy one; `roughGround` = how much more on stairs and when exhausted |
| `stopStepDuration` | the quick small steps after stopping (s); 0 = `duration` |

The profile is read when each step starts, so edits apply from the next step, also in Play Mode.

## Footsteps (`Footsteps`, `FootstepSurfaceLibrary`, `FootstepSurface`)

A surface can also have its own clips for running (`runningSpeed` and faster) and for landing, and a scuff played when the
player stops (`scuffFromSpeed`); empty lists keep the walking clips and no scuff.

The library lists surfaces top to bottom; the first is the default. A surface has name keywords, clips (one at random,
never the same twice running), volume, a pitch range, a dust colour and a dust count. The surface under a landing foot is,
in order: a `FootstepSurface` tag on the collider or a parent (by surface name); the strongest terrain layer at that
point; the material of the hit sub-mesh (mesh colliders with several materials use the hit triangle), by its name and its
main texture's name; the collider's physic material name; the collider's object name; else the default. Results are
cached per collider and sub-mesh. The first matching surface wins, so list specific surfaces (carpet, rug) before general
ones (wood).

Loudness rises from `Slow Volume` to full at `Full Speed`; a landing scales with the fall speed up to `Landing Volume`
and drops the pitch. Dust is emitted from one instance of the dust prefab at the foot, coloured by the surface.

## Tests

`Tests/Editor/FootstepSurfaceLibraryTests.cs`: keyword order, tag override, default, no repeated clip.
