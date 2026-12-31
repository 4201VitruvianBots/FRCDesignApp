# Robot electronics

Places an electronics device at a sketch point: cuts its mounting holes into the part, and adds a mate connector for
the device and a point at each of its ports, which Robot wire routes between. The devices are in
`electronicsDevices.fs`; see `wiring.md` for how to add one. With Device from set to Part
Studio, the device comes from a Part Studio defined with Robot device definition, and Include device model brings
its parts in. A Bulkhead's connectors are listed in the dialog instead:
each gets a hole through the part and a port on each side, so wires in two documents can meet at it.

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
| Cut an electronics device's mounting holes, and mark its ports for wiring. `<CREDIT>` | feature description |
| `<device>` or `<device> (<label>)` | the device's mate connector's name |
| `<device name> <port>` | each port's point's name; a bulkhead's ports are `<connector> front` and `<connector> back` |

### Errors, warnings, and info

| Message | Kind | When | Highlights | Closest std error |
| --- | --- | --- | --- | --- |
| Add connectors to the bulkhead. | error | a Bulkhead with no connectors | `connectors` | none |
| Select a device Part Studio. | error | Device from is Part Studio, and none is picked | `devicePartStudio` | none |
| Device Part Studio has no Robot device definition. | error | the Part Studio has none | `devicePartStudio` | none |
| Device Part Studio has more than one Robot device definition. | error | it has several | `devicePartStudio` | none |
| Select a sketch point, circle, or mate connector to use. | error | no location | `location` | none |
| Failed to read the device's definition: `<error>` | error | reading the definition fails | `devicePartStudio` or `device` | none |
| Failed to bring in the device's model: `<error>` | error | instantiating the model fails | `includeModel` | none |
| The `<device>` isn't in the device library yet, so it has no model and its holes and ports are placeholders. | info | a list device in neither `DEVICE_MODELS` nor `DEVICE_LIBRARY` | | none |
| `core/mounting.fs`'s angle reference errors | error | a bad angle reference | `location`, `angleReference` | none |
| The parts to cut aren't behind the sketch point. Flip the primary axis. | error | no part of the merge scope behind the point | `oppositeDirection`, `scope` | none |
| Failed to cut the mounting holes. | error | the boolean fails | `scope`, the holes | `HOLE_CUT_FAIL` |

## How it works

1. **Editing logic** (`robotElectronicsEditLogic`): `mountingEditLogic`, which sets the merge scope to the parts at the
   point and flips the axis into them, as Robot motor does.
2. **Body**:
   0. From a Part Studio, or a list device in the device library (`libraryPartStudio`), its definition
      (`readDeviceDefinition`): the Part Studio's mate connector carrying
      `wiringDeviceDefinition`, instantiated, read, and deleted.
   1. The plane: the sketch point's, turned by Angle reference, Flip primary axis, Reorient secondary axis, then
      Angle (with its manipulator). Its normal points out of the part into the device.
   2. How deep the merge scope goes behind the plane (`scopeDepth`), or 0 without one. The device: its table entry, or
      for a Bulkhead, `bulkheadSpec` from the dialog's connectors, with its back ports that deep.
   3. With a merge scope, the holes (`cutDeviceHoles`): the pilot, pass-through and screw holes sketched on the plane,
      extruded behind it that deep, and subtracted. The part reaching nearest the plane from behind
      (`nearestPartBehind`) owns the mate connectors.
   4. The device's mate connector, on the plane, named for the device, carrying a `WiringDevice` attribute.
   5. A point per port, carrying its `PortEnd` (`portEnd`): its frame (`portFrame`: at the port, z the way the wire
      leaves), its `WiringPort`, and where a pair's conductors end, if apart.
   6. With Include device model, the device Part Studio's solid parts instantiated, moved from its frame there to the
      placement (`placeDeviceModel`), each carrying the `WiringDevice`.
   7. Sketches are deleted.
3. **Manipulator change function**: `angleOffsetManipulatorChange`.

The body runs in a `try` that passes on its own errors and turns any other into "Failed `<step>`: `<error>`", naming the step it was on. Inside it, three more `try`s: around the boolean, which throws "Failed to cut the mounting holes." showing the holes; around reading the definition, which throws its own error or "Failed to read the device's definition: `<error>`"; and around bringing in the model, which throws "Failed to bring in the device's model: `<error>`".

## Issues found

- A list device in neither `DEVICE_MODELS` nor the device library (`DEVICE_LIBRARY`) has no model, and placeholder
  holes and ports. One in `DEVICE_MODELS` is built by FRCDesign's builder for it, with its mounting holes cut through.
