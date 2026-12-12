# Robot electronics

Places an electronics device at a sketch point: cuts its mounting holes into the part, and adds a mate connector for
the device and one for each of its ports, which Robot wire routes between. The devices are in
`electronicsDevices.fs`; see `wiring.md` for how to add one.

| File | What it is |
| --- | --- |
| `robotElectronics.fs` | The feature |
| `electronicsDevices.fs` | The devices' holes and ports |
| `../core/location.fs`, `../core/mounting.fs` | The sketch point, and its orientation |
| `../core/fit.fs` | Fit (the screws' holes) |

## Changelog

Unreleased.

## Strings

| String | Where |
| --- | --- |
| Robot electronics | feature name |
| Cut an electronics device's mounting holes, and add mate connectors for it and its ports. `<CREDIT>` | feature description |
| `<device>` or `<device> (<label>)` | the device's mate connector's name |
| `<device name> <port>` | each port's mate connector's name |

### Errors, warnings, and info

| Message | Kind | When | Highlights | Closest std error |
| --- | --- | --- | --- | --- |
| Select a sketch point, circle, or mate connector to use. | error | no location | `location` | none |
| `core/mounting.fs`'s angle reference errors | error | a bad angle reference | `location`, `angleReference` | none |
| The parts to cut aren't behind the sketch point. Flip the primary axis. | error | no part of the merge scope behind the point | `oppositeDirection`, `scope` | none |
| Failed to cut the mounting holes. | error | the boolean fails | `scope`, the holes | `HOLE_CUT_FAIL` |

## How it works

1. **Editing logic** (`robotElectronicsEditLogic`): `mountingEditLogic`, which sets the merge scope to the parts at the
   point and flips the axis into them, as Robot motor does.
2. **Body**:
   1. The plane: the sketch point's, turned by Angle reference, Flip primary axis, Reorient secondary axis, then
      Angle (with its manipulator). Its normal points out of the part into the device.
   2. With a merge scope, the holes (`cutDeviceHoles`): the pilot and screw holes sketched on the plane, extruded
      behind it as deep as the merge scope goes, and subtracted. The part reaching nearest the plane from behind
      (`nearestPartBehind`) owns the mate connectors.
   3. The device's mate connector, on the plane, named for the device.
   4. A mate connector per port (`portFrame`): at the port, its z axis the way the wire leaves, carrying a
      `WiringPort` attribute.
   5. Sketches are deleted.
3. **Manipulator change function**: `angleOffsetManipulatorChange`.

One `try`, around the boolean, which throws "Failed to cut the mounting holes." showing the holes.

## Issues found

- The device's own model isn't built: insert it in the assembly, on the device's mate connector.
