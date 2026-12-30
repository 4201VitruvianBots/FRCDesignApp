# Wiring

Four features that place electronics, mark where wires are tied down, route wires between devices, and cut the zip
tie holes. Use them in this order in a Part Studio:

0. **Robot device definition**, once per kind of device, in the device's own Part Studio: marks its mounting
   face, holes and ports on its model (see "Defining a device").
1. **Robot electronics**, once per device: cuts its mounting holes and adds a mate connector for the device and a
   point at each of its ports. A Kraken placed with Robot motor is a device too.
2. **Robot wire mount**: marks sketch points on a part as zip tie mounts, each a mate connector and a zip tie to
   pick it by.
3. **Robot wire**, once per cable: routes between two devices through mounts, and builds the cable as one part. Pick
   a device, its model or a motor, and it takes the closest free port of the wire's type; pick a port's point to
   choose the port. A pair whose port has two terminals, like a PDP channel's + and -, splits to them.
4. **Robot wire mount holes**, once, after the last wire: cuts each mount's two zip tie holes, spaced for the wires
   through it, and draws its zip tie again around them.

The **Robot wires** table lists every wire with its gauge, ends, length, cut length and mass: the cut list.

| File | What it is |
| --- | --- |
| `wiring.fs` | Wire types and their sizes, the attributes linking the features, and the routing math |
| `electronicsDevices.fs` | The built-in devices' holes and ports, and how a defined device's are read |
| `robotDeviceDefinition.fs` | Robot device definition, which defines a device on its model |
| `robotElectronics.fs`, `robotWireMount.fs`, `robotWire.fs`, `robotWireMountHoles.fs` | The features |
| `robotWireTable.fs` | The Robot wires table |

## How the features find each other

Everything goes through attributes, mostly on mate connectors, which later features read:

| Attribute | On | Set by | Holds |
| --- | --- | --- | --- |
| `wiringDeviceDefinition` (`DEVICE_DEFINITION_ATTRIBUTE`) | a device definition's mate connector, in the device's Part Studio | Robot device definition | a `DeviceDefinition`: its `DeviceSpec` and its frame |
| `wiringDevice` (`DEVICE_ATTRIBUTE`) | a device's mate connector, and its model's parts | Robot electronics | a `WiringDevice`: its key, name, `DeviceSpec` and frame |
| `robotMotor` (`MOTOR_ATTRIBUTE`, `core/motorRecord.fs`) | a Robot motor's motor | Robot motor | a `MotorRecord`: its key, motor name and face's frame |
| `wiringPort` (`PORT_ATTRIBUTE`) | a port's point | Robot electronics | a `PortEnd`: its frame, its `WiringPort` (device key and name, port, wire type, lead and extra length), and its terminals |
| `wiringMount` (`MOUNT_ATTRIBUTE`) | a mount's mate connector | Robot wire mount | a `WiringMount`: its kind and key |
| `wiringZipTie` (`ZIP_TIE_ATTRIBUTE`) | a mount's zip tie | Robot wire mount, Robot wire mount holes | a `ZipTie`: its mount's key |
| `wiringMountPart` (`MOUNT_PART_ATTRIBUTE`) | the part mounts are on | Robot wire mount | `true` |
| `wiringMountedWires` (`MOUNTED_WIRES_ATTRIBUTE`) | a mount's mate connector | Robot wire, added to by each | `MountedWire`s: where each wire lies across the mount, and its width |
| `wiringWire` (`WIRE_ATTRIBUTE`) | a wire's part | Robot wire | a `WireRecord`: name, type, gauge, ends, length, cut length, mass, and the ports it ends at; the Robot wires table reads it |

A zip tie's width depends on how many wires go through it, which isn't known until the wires after the mount exist.
So mounts cut nothing. Each wire records itself on the mounts it passes through, beside the wires already there, and
Robot wire mount holes, last in the feature list, reads them all and cuts the holes either side of them.

## Defining a device

Define each device once, on its vendor's model, in a Part Studio of its own. Every robot then places it with Robot
electronics, from that Part Studio. No code changes.

1. **Make the device's Part Studio.** Create a Part Studio for the device, such as "Kraken X60", and import or derive
   the vendor's model into it. One device per Part Studio.
2. **Add a mate connector on the mounting face.** Put it at the center of the face that sits against the plate, with
   its z axis pointing out of the device toward the plate. Its x axis becomes the device's x when it's placed, so
   point it somewhere easy to reason about, such as toward the connectors.
3. **Add a mate connector at each port.** Put it where the wire leaves the connector, or where a lead leaves the
   device, with its z axis the way the wire goes.
4. **Add Robot device definition** and fill it in:
   - **Name**: what wires and mate connectors are named with, such as "Kraken X60".
   - **Mounting face**: the mate connector from step 2.
   - **Holes**: the mounting holes' circular edges on the model, or sketch points at their centers. They must lie
     on the mounting face. Pick the **Screw** they take.
   - **Center hole**: optional, a circle for a pilot or boss that needs a hole through the plate.
   - **Ports**: one per connector. Give it a name ("CAN", "Power", "Channel 1"), its mate connector from step 3, its
     wire type, and three lengths:
     - **Tie-down distance**: how far the wire runs straight out before its first zip tie. While the feature is
       open, a cyan line shows each port's run and a point shows its tie-down.
     - **Extra length**: wire to add for the crimp or connector.
     - **Device lead**: how much of the wire comes with the device, such as a Kraken's own leads, which isn't cut.
     - **Red or yellow end** and **Black or green end**: for a pair whose conductors end apart, like a PDP
       channel's + and - or CAN's two terminals, a sketch point or mate connector where each ends. The pair runs
       together from the port's mate connector and splits to them. Leave both empty for a plug.
     - **Built-in ties**: mate connectors where the device itself holds the wire, like a Kraken's strain relief, at
       the wire's center with x along the wire and z the side a pair lies flat on. Every wire from the port runs
       straight through each, nearest the port first, before the mounts picked in Robot wire. They cut no holes.
5. **Place it.** In a robot's Part Studio, add Robot electronics, set **Device from** to Part Studio, and pick the
   device's Part Studio. **Include device model** brings its parts in too, to check the fit.

A device's Part Studio can be in another document: Robot electronics picks it like any Part Studio reference, and a
new version of that document updates every robot that uses it.

### Team device library

Team 4201's document holds one Part Studio per device, each defined on the vendor's simplified model, for Robot
electronics' list to place with its model. To add one:

1. In Team 4201's document, add a Part Studio named for the device, in the `Devices` folder.
2. Derive the device's simplified part into it (Insert > Derived) from its vendor's document, such as the
   electronics models document. Use the simplified configuration where there is one.
3. Define it as in "Defining a device", clicking its real holes and connectors.
4. Tell Claude, which versions the document and adds the Part Studio to `DEVICE_LIBRARY` in `electronicsDevices.fs`,
   imported at that version. The list's device then places from it, with its model.

### Built-in devices

The devices in Robot electronics' list are entries in `ELECTRONICS_DEVICES`, in `electronicsDevices.fs`. The REV
PDH's, SystemCore's and Pigeon 2's holes and ports are measured from FRCDesign's models of them (`electronics/`), listed
in `DEVICE_MODELS`, which also give their models. The Krakens' holes are Robot motor's, and their leads are estimated
from a photo. The rest are placeholders. Prefer defining
a device in a Part Studio. To add one to the list
instead, add a value to `ElectronicsDevice` and its entry:

- `holes`: each mounting hole's center on the mounting face (`boltCircle` and `rectangle` build the usual patterns),
  and `screw`, their size as std's hole tables name it (`"#10"`, `"M3"`). `pilotDiameter` adds a hole at the center.
- `ports`: one `port(...)` per connector: its name, `WireType`, position, the direction its wire leaves in, how far
  the wire runs straight to its first tie-down (lead length), and the extra wire for its crimp or connector. A port
  on the device's own lead takes a seventh argument, the lead's length.

Positions are in the device's own frame: the origin is the center of its mounting face, z points out of the part into
the device, and x is the device's right as placed. The test `testEveryDeviceIsDefined` checks every entry.

## Bulkheads between documents

A wire that leaves one mechanism's document for another's ends at a bulkhead: Robot electronics with Device set to
Bulkhead, its connectors listed in the dialog. Each connector gets a hole through the part, a front port (its wire
leaving away from the part) and a back port (on the part's far side, its wire leaving the other way). In each
document, place a bulkhead with the same label and connectors where it sits in the robot, and route each document's
wires to its side.

## Gauges, lengths and mass

A wire's gauge is a choice in Robot wire, defaulting to its type's (`WIRE_TYPES`: CAN 22 AWG, power 12 AWG, battery
6 AWG). Ethernet has no gauge: it's a cable sold whole, with its own size and mass. `GAUGES` holds each gauge's
insulated diameter. The bend radius is that diameter times the type's bend ratio.

- **Length**: along the path, plus both ports' extra lengths.
- **Cut length** (`cutLength`): the length less both devices' own leads, or 0 where the leads reach.
- **Mass**: the length times the cable's mass per length (`conductorLinearDensity`): each conductor's copper, by the
  AWG formula (`awgDiameter`), and its insulation. Robot wire sets it as the part's mass.

## Adding a wire type

Add a value to `WireType` in `wiring.fs` and its `WIRE_TYPES` entry: name, one color for a round cable or two for a
pair, its default gauge (or, for a cable sold whole, its diameter and mass per length), and its bend ratio.

## Trying it in Onshape

`npm run fs -- push featurescripts/wiring --to team` pushes the features, with what they import, to Team 4201's
document. Then, in one Part Studio there:

1. **Define a device.** In a Part Studio with a device model, add Robot device definition: a mounting face, two holes,
   and a CAN and a power port. Its tie-down points show in cyan.
2. **Place it.** In a robot Part Studio with a plate and a 2x1 tube, add Robot electronics from that Part Studio, with
   Include device model, on a sketch point on the plate. Its holes cut the plate and its model sits on them. Add a
   CTRE PDP 2.0 from the list, and a Bulkhead with two connectors.
3. **Mount.** Add Robot wire mount on the tube: two zip tie points.
4. **Route.** Add a CAN and a power Robot wire from the device to the PDP, picking each device's model or mate
   connector rather than a port, both through the two mounts, and an Ethernet wire with no mounts. Add a second
   power wire to the PDP: it takes the next closest channel. Add a Kraken X60 with Robot motor and route a CAN wire
   to its motor. Check that each pair lies flat through the mounts and twists between them, and that
   its colors show.
5. **Holes.** Add Robot wire mount holes last. Each mount gets two holes, through the tube's top wall only, either
   side of both wires.
6. **Table.** Open the Robot wires table: three rows, by type, with cut lengths and masses.
7. **Break it.** Move a mount so the bend can't fit, and select mounts out of order: the wire is still built, with a
   warning naming the stretch and the bad stretches highlighted.

## Issues found

- The CANcoder's, PDP 2.0's and Limelight 4's ports are placeholders: FRCDesign has no model of where their wires
  leave. The Krakens' are estimated from a photo of the ring terminals on a motor's back, the same on the X60 and X44.
- The SystemCore's 2x2 power connector also carries a CAN pair, which Robot electronics doesn't offer.
- Insulated diameters, insulation density, bend ratios (5 diameters, 4 for Ethernet), and Ethernet's size and mass
  are typical values, not from a datasheet. The AWG copper diameters and copper's density are exact.
- Connectors add no mass.
- At a To end with terminals, the pair may arrive crossed: only the From end sets which side each conductor is on.
- A zip tie overlaps the wires through it until Robot wire mount holes draws it again.
- It compiles in Team 4201's document, but no feature has run there yet. The evaluator doesn't model `opPolyline`, `opFitSpline`, `opSweep`, instantiating a
  Part Studio, face appearances or raycasts, so [Trying it in Onshape](#trying-it-in-onshape) is their first test.
