# Robot fan grate

Cuts a finger guard for a computer fan through a plate: round ended slots across the fan's opening, straight (Slots) or
in rings broken by spokes (Rings), and optionally the fan's four mounting holes. Every slot is Slot width wide with
full round ends and at least Web width from the next, so a router cuts the whole grate with an end mill as wide as a
slot (1/4 in. by default).

| File | What it is |
| --- | --- |
| `robotFanGrate.fs` | The feature: its dialog, each fan's size (`fanSpec`), where the slots go (`fanGrateLayout`), and sketching them (`sketchFanGrate`) |
| `robotFanGrateIcon.ts`, `robotFanGrateIcon.svg` | Its icon (`fs gen` writes the `.svg`): the plate icon with three slots through it (see `docs/featurescripts/icons.md`) |
| `../../fs/tests/featurescript/fanGrate_test.fs` | Tests of the fans' sizes and the layout: slots stay inside the opening, are a web apart, and rings leave spokes a web wide |
| `../../fs/tests/featurescript/fs-eval-sketch.test.ts` | Tests of the sketch: each slot is one smooth closed loop whose ends are the end mill's radius, inside the opening, and the mounting holes are on the fan's square |

## Changelog

Unreleased.

## Strings

| String | Where |
| --- | --- |
| Robot fan grate | feature name |
| Cut slots for a fan to blow through, narrow enough to keep fingers out. | feature description |

### Descriptions and hidden parameters

No parameter has a description, and none is hidden. Spokes shows only for Rings, and Fit (and its Clearance, for a
custom fit) only with Mounting holes.

### Errors, warnings, and info

| Message | Kind | When | Highlights | Closest std error |
| --- | --- | --- | --- | --- |
| Select a sketch point, circle, or mate connector to use. | error | no location, or one that isn't a point, circle or mate connector | `location` | Select faces to remove. |
| Select a face to cut. | error | no Face to cut | `face` | Select faces to remove. |
| No slots fit in the fan's opening, decrease slot width or web width. | error | the layout has no slots | `slotWidth`, `webWidth` | Selected offset is too large, decrease the value. |
| Failed to cut fan grate. | error | the boolean cutting the slots fails | `face` | Failed to fillet selections. |

## How it works

### Execution order

There is no editing logic or manipulator. The body:

1. Finds the location and Face to cut (`verifyNonemptyLocation`, `verifyNonemptyQuery`), and the part owning the face.
2. Builds the grate's plane: the location's origin projected onto the face's plane, normal to the face, with x along
   the location's x axis laid flat on the face (the face's own perpendicular if that's normal to it). The fan's sides,
   and so its mounting holes, run along this x axis.
3. Lays the slots out (`fanGrateLayout`), and fails if there are none.
4. Sketches them on that plane (`sketchFanGrate`), turned by Angle, with the mounting holes if asked. Angle turns
   only the slots: the holes stay on the fan's sides.
5. Extrudes the sketch's regions into the part, as deep as the part's bounding box is across, and subtracts them.
6. Deletes the sketch.

### Functions

- `fanSpec`: a fan's opening (its size less 4 mm, about what its blades sweep), its mounting holes' spacing (40 mm:
  32, 60 mm: 50, 80 mm: 71.5, 92 mm: 82.5, 120 mm: 105) and their screw (M3 for 40 mm, M4 for the rest).
- `fanGrateLayout`: the slots, centered on the fan, with no part studio. Slots: as many parallel slots, a slot and a
  web apart, as fit across the opening, each as long as the opening allows (its round ends touch the opening at most).
  Rings: rings a slot and a web apart, from the outside in, each cut into one slot per spoke. Between neighbouring
  slots' round ends the chord is a web wide, so each spoke is Web width at its narrowest. A ring stops the layout when
  its spokes would leave its slots no length.
- `sketchFanGrate`: a straight slot is two lines and two half circles, a ring's slot two concentric arcs and two half
  circles; a slot with no length is a circle. Mounting holes are `fastenerHoleDiameter`'s hole for the fan's screw, at
  the Fit chosen.

### Checks and tries

The one `try` is around the boolean: when it fails, nothing was cut, so it shows the tools and the sketch and fails
with "Failed to cut fan grate.". There are no fallbacks.

## Issues found

- A circle as the location takes its x axis from the circle's coordinate system, which may not be its sketch's x axis
  (unverified in Onshape): the fan may come out turned.
- The evaluator's geometry has no `evPlane` or `evMateConnector`, so the feature itself isn't built in a test, only its
  sketch and a plate cut with it.
