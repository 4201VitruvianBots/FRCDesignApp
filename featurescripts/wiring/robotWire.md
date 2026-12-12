# Robot wire

Routes one cable between two devices (or ports, or any two mate connectors), through wire mounts, with straight runs and bends no
tighter than its minimum bend radius, and builds it as one part: two conductors side by side for CAN and power, one
for Ethernet, in the wire type's colors, at its gauge, with its mass (see `wiring.md`). Picking a whole device (its
mate connector or model, or a Robot motor's motor) routes to its closest port of the wire's type that no earlier wire
uses.

## Changelog

Unreleased.

## Strings

| String | Where |
| --- | --- |
| Robot wire | feature name |
| Route a wire between two devices' ports, through wire mounts. `<CREDIT>` | feature description |
| A device, a motor, a port's point, or a mate connector. | From's and To's description |
| A zip tie, or its mount's mate connector. | Mount's description |
| How far the wire runs straight out of a mate connector that isn't a device's port. | Lead length's description |
| `<wire type>: <from device> <port> to <to device> <port>` (`mate connector` for one that isn't a port) | the part's name |
| `Length <in.> in. (<mm> mm), cut <in.> in. (<mm> mm)` | the part's description |
| its length times its mass per length | the part's mass |

### Errors, warnings, and info

| Message | Kind | When | Highlights | Closest std error |
| --- | --- | --- | --- | --- |
| Select a device or port to route from and to. | error | From or To empty | `from` or `to` | none |
| The highlighted `<motor>` has no wiring ports. | error | a Robot motor's motor that isn't a built-in device | `from` or `to`, the motor | none |
| The highlighted `<device>` has no free port for this wire type. | error | a device with none of the wire's type left | `from` or `to`, `wireType`, the device | none |
| The highlighted part or point isn't a device, motor or port. | error | a part or point with no device, motor or port attribute | `from` or `to`, the part | none |
| From and To are the same port. | error | both ends are one port | `from`, `to` | none |
| Wire type doesn't match the highlighted port. | error | a port takes another wire type | `from` or `to`, `wireType` | none |
| Select a mount. | error | an empty mount | the mount | none |
| Selected part is not a zip tie or wire mount. | error | a mount pick without `wiringZipTie` or `wiringMount` | the mount | none |
| Wire turns back on itself at the highlighted corner. Select mounts in order. | error | a corner turns 180° | `mounts`, the corner's two segments | none |
| Minimum bend radius doesn't fit along the highlighted segment. Move its mounts apart. | error | a segment shorter than its bends | `mounts`, the segment | `SWEEP_PATH_FAILED`'s kind |
| Failed to build the wire along the highlighted path: `<error>` | error | an operation building it fails | `from`, `to`, the path | `SWEEP_FAILED`'s kind |
| Wire length `<length>`, cut length `<length>`. | info | always | | none |

## How it works

1. **Editing logic** (`robotWireEditLogic`): when From or To changes to a port, sets Wire type to the port's.
2. **Body**:
   1. The cable (`wireSpec`): its type at Gauge, or Custom size's diameter and bend radius (its mass per length
      scaled to the custom diameter). The ends: each pick's possible ends (`endsOf`), then the closest pair of them
      (`closestEnds`). A port's point is its port (`PortEnd`). A device (`wiringDevice`) or a Robot motor's motor
      (`robotMotor`, `motorDevice`) gives its ports of the wire's type (`freePorts`), less those in an earlier wire's
      `WireRecord` (`usedPorts`). Any other mate connector is a plain end. Each end (`wireEndOf`) is its frame's
      origin and z axis, with its port's lead, extra length and device lead, or Lead length and none for a plain end.
   2. Each mount (`mountOf`: a zip tie's mount by its key, or the mount's mate connector), and its waypoint: on the part (half a conductor above its mate connector), beside the wires already
      through it (`nextMountOffset`, along the mount's y), running along its x.
   3. The path (`wirePath`): the ends' leads, then each waypoint's straight run, turned toward the next waypoint and
      lengthened until it holds the bends at its ends; collinear corners dropped (`simplifyPolyline`); then each
      segment checked to hold its bends (`bentPath`), which also measures the length along the bends.
   4. `opPolyline` with every corner bent to the minimum bend radius.
   5. Each conductor swept along it from a circle at the start, its faces colored. A round cable is swept along the
      polyline. A pair's conductors each get their own path (`pairConductorPaths`), 0.9 of a diameter apart so they
      overlap: the centerline sampled every 5 mm and every 10° of a bend (`centerlineSamples`), its side-to-side
      direction carried round each bend without twisting, then twisted evenly between mounts so the pair lies flat
      across each mount (the least twist, either conductor first), and fitted with a spline (`opFitSpline`). At the
      start the pair lies along the From end's x axis, or with its first conductor toward the first terminal. A pair
      whose end has terminals goes on from there, each conductor to its own; the longest leg at each end is added to the
      length. The two are unioned into one part.
   6. Its `WireRecord`: its length (the path plus both ports' extra lengths), cut length (less both device leads),
      mass, and the ports it ends at. The part's name, color, description, mass and `wiringWire` attribute come from it; each mount's
      `wiringMountedWires` gets this wire.
   7. The path and sketches are deleted.

One `try`, around building the path and conductors: a failure shows the path, unbent (`showPath`), and throws "Failed to build the wire along the highlighted path: `<error>`". A path error draws the whole path in blue debug lines, bent as far as fits (`bentPreview`), and highlights only the bad corner or segment. Editing logic reads the port's attribute in a `try silent`, as it mustn't throw while the dialog
is filled in.

## Issues found

- After the last mount a pair keeps its twist to the end port, so it may not line up with the port's connector.
- Face colors set before the union are untried: the part may show one color.
