# Robot wire mount holes

Cuts a zip tie's two holes at every wire mount in the Part Studio, either side of the wires routed through it. It goes
after the last Robot wire, which is how it knows each mount's wires (see `wiring.md`).

## Changelog

Unreleased.

## Strings

| String | Where |
| --- | --- |
| Robot wire mount holes | feature name |
| Cut zip tie holes at every wire mount, sized for the wires through it. Add it after the last wire. `<CREDIT>` | feature description |
| How far apart the holes are, edge to edge, at a mount no wire goes through. | Width without wires's description |

### Errors, warnings, and info

| Message | Kind | When | Highlights | Closest std error |
| --- | --- | --- | --- | --- |
| No wire mounts to cut holes for. | info | no mounts in the Part Studio | | none |
| Failed to cut the zip tie holes. | error | a boolean fails | the holes | `HOLE_CUT_FAIL` |

## How it works

1. **Body**: every part tagged `wiringMountPart`, and every mount's mate connector. For each part, its mounts
   (`qMateConnectorsOfParts`); for each, the span its wires cover across it (`zipTieHoleOffsets`), and a hole each
   side, its edge at the span's edge, extruded through the wall under the mount (`wallDepth`: where a ray down from the
   mount leaves the part), so a tube's far wall stays whole. One subtraction per part. A mount with nothing of its part
   under it is skipped. Then each mount's zip tie is deleted and drawn again (`zipTieLoop`, `buildZipTie`) through its
   holes, over its highest wire.

One `try`, around each part's boolean, which throws "Failed to cut the zip tie holes." showing the holes.

## Issues found

- Hole diameter defaults to 1/4 in., the size NI's roboRIO manual gives for tie-down holes.
