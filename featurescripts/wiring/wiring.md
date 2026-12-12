# Wiring

Four features that place electronics, mark where wires are tied down, route wires between devices, and cut the zip
tie holes. Use them in this order in a Part Studio:

1. **Robot electronics**, once per device: cuts its mounting holes and adds a mate connector for the device and one
   for each of its ports.
2. **Robot wire mount**: marks sketch points on a part as zip tie mounts, each a mate connector.
3. **Robot wire**, once per cable: routes from one port to another through mounts, and builds the cable as one part.
4. **Robot wire mount holes**, once, after the last wire: cuts each mount's two zip tie holes, spaced for the wires
   through it.

| File | What it is |
| --- | --- |
| `wiring.fs` | Wire types and their sizes, the attributes linking the features, and the routing math |
| `electronicsDevices.fs` | The devices: their holes and ports |
| `robotElectronics.fs`, `robotWireMount.fs`, `robotWire.fs`, `robotWireMountHoles.fs` | The features |

## How the features find each other

Everything goes through attributes on mate connectors, which later features read:

| Attribute | On | Set by | Holds |
| --- | --- | --- | --- |
| `wiringPort` (`PORT_ATTRIBUTE`) | a port's mate connector | Robot electronics | a `WiringPort`: device, port, wire type, lead and extra length |
| `wiringMount` (`MOUNT_ATTRIBUTE`) | a mount's mate connector | Robot wire mount | a `WiringMount`: its kind |
| `wiringMountPart` (`MOUNT_PART_ATTRIBUTE`) | the part mounts are on | Robot wire mount | `true` |
| `wiringMountedWires` (`MOUNTED_WIRES_ATTRIBUTE`) | a mount's mate connector | Robot wire, added to by each | `MountedWire`s: where each wire lies across the mount, and its width |
| `wiringWire` (`WIRE_ATTRIBUTE`) | a wire's part | Robot wire | its type and length |

A zip tie's width depends on how many wires go through it, which isn't known until the wires after the mount exist.
So mounts cut nothing. Each wire records itself on the mounts it passes through, beside the wires already there, and
Robot wire mount holes, last in the feature list, reads them all and cuts the holes either side of them.

## Adding a device

Add a value to `ElectronicsDevice` in `electronicsDevices.fs`, then its entry to `ELECTRONICS_DEVICES`:

- `holes`: each mounting hole's center on the mounting face (`boltCircle` and `rectangle` build the usual patterns),
  and `screw`, their size as std's hole tables name it (`"#10"`, `"M3"`). `pilotDiameter` adds a hole at the center.
- `ports`: one `port(...)` per connector: its name, `WireType`, position, the direction its wire leaves in, how far
  the wire runs straight to its first tie-down (lead length), and the extra wire for its crimp or connector.

Positions are in the device's own frame: the origin is the center of its mounting face, z points out of the part into
the device, and x is the device's right as placed. The test `testEveryDeviceIsDefined` checks every entry.

## Bulkheads between documents

A wire that leaves one mechanism's document for another's ends at a bulkhead: Robot electronics with Device set to
Bulkhead, its connectors listed in the dialog. Each connector gets a hole through the part, a front port (its wire
leaving away from the part) and a back port (on the part's far side, its wire leaving the other way). In each
document, place a bulkhead with the same label and connectors where it sits in the robot, and route each document's
wires to its side.

## Adding a wire type

Add a value to `WireType` in `wiring.fs` and its `WIRE_SPECS` entry: name, conductor diameter, one color for a round
cable or two for a pair, and minimum bend radius.

## Issues found

- Every device's numbers but the Krakens' holes (Robot motor's, from WCP) are placeholders, not measured.
- Wire diameters and bend radii are typical values (about 5 diameters, 4 for Ethernet), not from a datasheet.
- None of it has run in Onshape: `opPolyline`, `opSweep` and face appearances are untried offline, as the evaluator
  doesn't model them.
