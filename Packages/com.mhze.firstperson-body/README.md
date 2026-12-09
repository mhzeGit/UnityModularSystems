# First Person Body

A visible lower body for a first-person player: legs that step with foot IK, and footsteps that know what they stand on.

## Set up

1. Put a rigged character model (any rest pose, no Animator needed) under an empty **Body** object, and the Body under
   the player root (the object that turns with the view's yaw). Turn the model child so the character stands upright
   facing the Body's forward, with its hips over the Body's origin (a little behind it keeps the belly out of view).
2. Add **FirstPersonLegs** to the Body and assign the model, both legs' thigh, calf, foot and toe bones, and the bones
   to hide (e.g. the chest bone: chest, arms and head shrink to a point and only hips, belly and legs stay).
3. Add **Footsteps** with a **Footstep Surface Library** (`Create > MHZE > First Person Body`), an AudioSource routed to
   your sound effects mixer, and optionally a dust particle prefab (world space, no emission of its own: the steps emit).
4. With the MHZE First Person Controller installed, add **FirstPersonBodyLink**: the hips follow the camera pivot down
   when crouching and the body hides while seated (`FirstPersonSeat`). This part compiles only when that package is
   installed (`MHZE_FIRSTPERSON_BODY_FPC`).

## Legs (`FirstPersonLegs`)

- Each frame the bones are reset to the bind pose, then a two-bone IK puts each ankle over its foot point, knees bending
  forward and slightly out. The foot is laid flat on the ground normal (bind-pose toe splay kept, toes `Foot Pitch` down),
  with the step's roll on top.
- Walking: a stride phase advances with speed; the left foot lifts at phase 0 and the right at 0.5. A lifting foot aims
  at where its rest spot under the hip will be when it lands, plus half of what the body covers while it is planted,
  so the stance is centred. The stride grows with speed up to `Stride Length`, then the steps get quicker instead.
- Standing: a foot farther than `Idle Tolerance` from its rest spot (after turning on the spot) steps back, one at a time.
- Ground under each foot is a downward ray between `Max Step Up` above and `Max Step Down` below the player's feet,
  ignoring the player's own colliders and anything steeper than 60 degrees. The hips sink to the lowest foot's ground.
- In the air (no ground within 0.25 m for 0.12 s) the feet dangle under the body; touching down raises a landing step.
- `FootBone(isLeft)` and `ToeBone(isLeft)` give the leg's foot and toe bones (read-only), for effects that follow the real feet.
- `Stepped` (a `FootStep`: ground hit, which foot, landing or not, speed) fires when a foot lands. `Visible` hides the body
  and its steps.

### Step profile (`LegStepProfile`)

Procedural motion lives in a curve profile (`Create > MHZE > First Person Body > Leg Step Profile`; without one the
defaults below are used). All curves share x = swing time, 0 = the foot lifts, 1 = it lands (the footstep):

| Field | Meaning |
| --- | --- |
| `travel` | y = progress from the lift point (0) to the landing point (1) |
| `lift` | y = foot height as a fraction of `liftHeight`; ends at 0 |
| `roll` | y = sole tilt as a fraction of `rollDegrees`; +1 toes down (push off), -1 toes up (heel strike) |
| `duration` | seconds in the air at a slow walk; capped to `maxSwingShare` of the stride cycle when faster |
| `strideLength`, `slowestCycle` | longest stride (m per left+right cycle) and slowest cycle (s) |
| `idleTolerance` | standing: how far a foot may drift before it steps back |

The profile is read when each step starts, so edits apply from the next step, also in Play Mode.

## Footsteps (`Footsteps`, `FootstepSurfaceLibrary`, `FootstepSurface`)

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
