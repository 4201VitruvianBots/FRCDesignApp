# Robot device definition

Defines an electronics device on its own model, in the device's Part Studio: its mounting face, mounting holes, an
optional center hole, and its ports, each with a wire type, tie-down distance, extra length and device lead. Robot
electronics places it from that Part Studio. `wiring.md`, "Defining a device", is the step-by-step guide.

| File | What it is |
| --- | --- |
| `robotDeviceDefinition.fs` | The feature |
| `electronicsDevices.fs` | `definedDeviceSpec`, `deviceFrame` and `holesOffFace`, which turn the picks into a `DeviceSpec` |

## Changelog

Unreleased.

## Strings

| String | Where |
| --- | --- |
| Robot device definition | feature name |
| Define an electronics device on its model: its mounting holes and ports, for Robot electronics to place. `<CREDIT>` | feature description |
| Mate connector at the center of the face against the part, its z axis out of the device. | Mounting face's description |
| At the connector, its z axis the way the wire leaves. | a port's Mate connector's description |
| How far the wire runs straight out of the connector to its first tie-down. | Tie-down distance's description |
| Wire to add for the crimp or connector. | Extra length's description |
| How much of the wire comes with the device, which isn't cut. | Device lead's description |
| Where the device holds the wire, like a strain relief: x along the wire, z the side it lies flat on. | a port's Built-in ties' description |
| `<name> definition` | the definition's mate connector's name |

### Errors, warnings, and info

| Message | Kind | When | Highlights | Closest std error |
| --- | --- | --- | --- | --- |
| Enter a name for the device. | error | Name empty | `deviceName` | none |
| Select a mate connector on the mounting face. | error | Mounting face empty | `mountingFace` | none |
| Highlighted holes aren't on the mounting face. | error | a hole's center is off the mounting face's plane | `holes`, those holes | none |
| Enter a name for each port. | error | a port without a name | its name | none |
| Select a mate connector for each port. | error | a port without a mate connector | its mate connector | none |

## How it works

1. **Body**:
   1. The mounting face's mate connector. The device's frame (`deviceFrame`) has its origin and x, and its z flipped
      to point into the device.
   2. The holes' centers (a circle's center, or a sketch point), checked to lie on the face (`holesOffFace`). The
      center hole's diameter, if one is picked.
   3. Each port's mate connector, and a cyan debug line from it to its tie-down point. With both conductor ends
      picked (`pointOf`), its `terminals`, each with a cyan line to the port; one without the other is an error. Its
      built-in ties' frames (`ties`), ordered by distance from the port, each with a short cyan line along its x.
   4. The spec (`definedDeviceSpec`): holes and ports in the device's frame, the screw's name (`DEVICE_SCREWS`).
   5. A mate connector on the mounting face, named `<name> definition`, carrying a `DeviceDefinition`: the spec and
      the device's frame.

No `try`s.

## Issues found

- Reading the definition in another Part Studio relies on attributes surviving instantiation, as std's Formed
  feature's form attributes do; untried here.
