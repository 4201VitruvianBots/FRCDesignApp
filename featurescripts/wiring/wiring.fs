FeatureScript 2960;
import(path : "onshape/std/common.fs", version : "2960.0");

/**
 * What the wiring features share: wire types and their sizes, the attributes that link devices, mounts and wires,
 * and the routing math, which queries nothing so the evaluator can test it.
 */

export enum WireType
{
    annotation { "Name" : "CAN" }
    CAN,
    annotation { "Name" : "Power" }
    POWER,
    annotation { "Name" : "Battery power" }
    BATTERY,
    annotation { "Name" : "Ethernet" }
    ETHERNET
}

export enum WireGauge
{
    annotation { "Name" : "Wire type's default" }
    DEFAULT,
    annotation { "Name" : "4 AWG" }
    AWG4,
    annotation { "Name" : "6 AWG" }
    AWG6,
    annotation { "Name" : "8 AWG" }
    AWG8,
    annotation { "Name" : "10 AWG" }
    AWG10,
    annotation { "Name" : "12 AWG" }
    AWG12,
    annotation { "Name" : "14 AWG" }
    AWG14,
    annotation { "Name" : "16 AWG" }
    AWG16,
    annotation { "Name" : "18 AWG" }
    AWG18,
    annotation { "Name" : "20 AWG" }
    AWG20,
    annotation { "Name" : "22 AWG" }
    AWG22,
    annotation { "Name" : "24 AWG" }
    AWG24
}

/**
 * Each gauge's AWG number, and its insulated diameter. The diameters are placeholders, typical of silicone-insulated
 * wire, not from a datasheet.
 */
export const GAUGES = {
        WireGauge.AWG4 : { "awg" : 4, "insulatedDiameter" : 8.8 * millimeter },
        WireGauge.AWG6 : { "awg" : 6, "insulatedDiameter" : 7.5 * millimeter },
        WireGauge.AWG8 : { "awg" : 8, "insulatedDiameter" : 5.8 * millimeter },
        WireGauge.AWG10 : { "awg" : 10, "insulatedDiameter" : 4.3 * millimeter },
        WireGauge.AWG12 : { "awg" : 12, "insulatedDiameter" : 3.5 * millimeter },
        WireGauge.AWG14 : { "awg" : 14, "insulatedDiameter" : 3 * millimeter },
        WireGauge.AWG16 : { "awg" : 16, "insulatedDiameter" : 2.4 * millimeter },
        WireGauge.AWG18 : { "awg" : 18, "insulatedDiameter" : 2 * millimeter },
        WireGauge.AWG20 : { "awg" : 20, "insulatedDiameter" : 1.7 * millimeter },
        WireGauge.AWG22 : { "awg" : 22, "insulatedDiameter" : 1.5 * millimeter },
        WireGauge.AWG24 : { "awg" : 24, "insulatedDiameter" : 1.3 * millimeter }
    };

export const COPPER_DENSITY = 8.96 * gram / centimeter ^ 3;
// A placeholder, typical of silicone rubber
export const INSULATION_DENSITY = 1.2 * gram / centimeter ^ 3;

/**
 * A bare conductor's diameter, by the AWG definition: 0.005 in. at 36 AWG, 92 times that at 0000 AWG, geometrically
 * in between.
 */
export function awgDiameter(gaugeNumber is number) returns ValueWithUnits
{
    return 0.005 * inch * 92 ^ ((36 - gaugeNumber) / 39);
}

/**
 * The mass of a length of one insulated conductor: its copper and its insulation.
 */
export function conductorLinearDensity(gaugeNumber is number, insulatedDiameter is ValueWithUnits) returns ValueWithUnits
{
    const copper = PI * (awgDiameter(gaugeNumber) / 2) ^ 2;
    const insulation = PI * (insulatedDiameter / 2) ^ 2 - copper;
    return copper * COPPER_DENSITY + insulation * INSULATION_DENSITY;
}

/**
 * A wire type's cable, at its gauge.
 *
 * @param value {{
 *      @field name {string} : What wire parts are named with.
 *      @field gauge {string} : @optional Its gauge's name (`"12 AWG"`), for the wire table; none for a cable sold whole.
 *      @field conductorDiameter {ValueWithUnits} : Each conductor's diameter, over its insulation.
 *      @field colors {array} : One `Color` per conductor: one for a round cable, two for a pair.
 *      @field bendRadius {ValueWithUnits} : The minimum bend radius of the cable's centerline.
 *      @field linearDensity {ValueWithUnits} : The whole cable's mass per length.
 * }}
 */
export type WireSpec typecheck canBeWireSpec;

export predicate canBeWireSpec(value)
{
    value is map;
    value.name is string;
    value.gauge == undefined || value.gauge is string;
    isLength(value.conductorDiameter);
    value.colors is array;
    size(value.colors) == 1 || size(value.colors) == 2;
    isLength(value.bendRadius);
    value.linearDensity is ValueWithUnits;
}

export const CAN_YELLOW = color(240 / 255, 200 / 255, 30 / 255);
export const CAN_GREEN = color(40 / 255, 160 / 255, 70 / 255);
export const WIRE_RED = color(200 / 255, 30 / 255, 30 / 255);
export const WIRE_BLACK = color(40 / 255, 40 / 255, 40 / 255);
export const ETHERNET_BLUE = color(40 / 255, 90 / 255, 200 / 255);

/**
 * Each wire type: its conductors' colors, its default gauge (none for Ethernet, a cable sold whole, with its own size
 * and mass), and its minimum bend radius in conductor diameters. Bend ratios and Ethernet's size and mass are
 * placeholders.
 */
export const WIRE_TYPES = {
        WireType.CAN : { "name" : "CAN", "colors" : [CAN_YELLOW, CAN_GREEN], "gauge" : WireGauge.AWG22, "bendRatio" : 5 },
        WireType.POWER : { "name" : "Power", "colors" : [WIRE_RED, WIRE_BLACK], "gauge" : WireGauge.AWG12, "bendRatio" : 5 },
        WireType.BATTERY : { "name" : "Battery power", "colors" : [WIRE_RED, WIRE_BLACK], "gauge" : WireGauge.AWG6, "bendRatio" : 5 },
        WireType.ETHERNET : { "name" : "Ethernet", "colors" : [ETHERNET_BLUE], "conductorDiameter" : 6 * millimeter, "linearDensity" : 40 * gram / meter, "bendRatio" : 4 }
    };

/**
 * Whether a wire type is chosen by gauge: everything but a cable sold whole.
 */
export function hasGauge(wireType is WireType) returns boolean
{
    return WIRE_TYPES[wireType].gauge != undefined;
}

/**
 * A wire type's cable at `gauge` (its own default for `WireGauge.DEFAULT`; ignored for a cable sold whole).
 */
export function wireSpec(wireType is WireType, gauge is WireGauge) returns WireSpec
{
    const wire = WIRE_TYPES[wireType];
    if (wire.gauge == undefined)
    {
        return {
                "name" : wire.name,
                "conductorDiameter" : wire.conductorDiameter,
                "colors" : wire.colors,
                "bendRadius" : wire.conductorDiameter * wire.bendRatio,
                "linearDensity" : wire.linearDensity
            } as WireSpec;
    }
    const chosen = gauge == WireGauge.DEFAULT ? wire.gauge : gauge;
    const gaugeSize = GAUGES[chosen];
    return {
            "name" : wire.name,
            "gauge" : gaugeSize.awg ~ " AWG",
            "conductorDiameter" : gaugeSize.insulatedDiameter,
            "colors" : wire.colors,
            "bendRadius" : gaugeSize.insulatedDiameter * wire.bendRatio,
            "linearDensity" : conductorLinearDensity(gaugeSize.awg, gaugeSize.insulatedDiameter) * size(wire.colors)
        } as WireSpec;
}

export function wireSpec(wireType is WireType) returns WireSpec
{
    return wireSpec(wireType, WireGauge.DEFAULT);
}

/**
 * How far apart a pair's conductors are, center to center: a little less than a diameter, so the two overlap and
 * sweep into one part.
 */
export const PAIR_SPACING_RATIO = 0.9;

/**
 * How far apart a cable's conductors are, center to center: 0 for a round cable.
 */
export function conductorSpacing(spec is WireSpec) returns ValueWithUnits
{
    return size(spec.colors) == 2 ? spec.conductorDiameter * PAIR_SPACING_RATIO : 0 * meter;
}

/**
 * How wide a cable is, lying flat.
 */
export function cableWidth(spec is WireSpec) returns ValueWithUnits
{
    return spec.conductorDiameter + conductorSpacing(spec);
}

/**
 * A mate connector's definition, owned by `owner` when there's a part to own it.
 */
export function connectorDefinition(frame is CoordSystem, owner) returns map
{
    return owner == undefined ? { "coordSystem" : frame } : { "coordSystem" : frame, "owner" : owner };
}

/** On a device's port point: a `PortEnd` (`electronicsDevices.fs`). */
export const PORT_ATTRIBUTE = "wiringPort";
/** On a wire mount's mate connector: a `WiringMount`. */
export const MOUNT_ATTRIBUTE = "wiringMount";
/** On a wire mount's mate connector: an array of `MountedWire`s, one per wire through it, added to by each wire. */
export const MOUNTED_WIRES_ATTRIBUTE = "wiringMountedWires";
/** On the part a wire mount is on: `true`, so the mount holes feature can find it by history. */
export const MOUNT_PART_ATTRIBUTE = "wiringMountPart";
/** On a wire's part: a `WireRecord`. */
export const WIRE_ATTRIBUTE = "wiringWire";

/**
 * A device's connector, as Robot electronics records it on the port's mate connector.
 *
 * @param value {{
 *      @field deviceKey {string} : Which feature placed the device, unique in the Part Studio.
 *      @field device {string} : The device's name, with the feature's label if it has one.
 *      @field port {string} : The port's name, like `"CAN"` or `"Power"`.
 *      @field wireType {WireType} : The wire that plugs into it.
 *      @field leadLength {ValueWithUnits} : How far the wire runs straight out of the connector to its first tie-down.
 *      @field extraLength {ValueWithUnits} : Wire to add to the routed length for the crimp or connector.
 *      @field deviceLead {ValueWithUnits} : How much of the wire is the device's own lead, which isn't cut.
 * }}
 */
export type WiringPort typecheck canBeWiringPort;

export predicate canBeWiringPort(value)
{
    value is map;
    value.deviceKey is string;
    value.device is string;
    value.port is string;
    value.wireType is WireType;
    isLength(value.leadLength);
    isLength(value.extraLength);
    isLength(value.deviceLead);
}

/**
 * A port's key among every port in the Part Studio.
 */
export function portKey(port is WiringPort) returns string
{
    return port.deviceKey ~ "/" ~ port.port;
}

/**
 * A wire's length to cut: its whole length less the devices' own leads at each end, or 0 where the leads reach.
 */
export function cutLength(length is ValueWithUnits, fromLead is ValueWithUnits, toLead is ValueWithUnits) returns ValueWithUnits
{
    return max(0 * meter, length - fromLead - toLead);
}

/**
 * A wire, as Robot wire records it on its part, for the wire table.
 *
 * @param value {{
 *      @field name {string} : The part's name.
 *      @field wireType {WireType}
 *      @field gauge {string} : Its gauge's name, or `""` for a cable sold whole.
 *      @field from {string} : Its start's device and port.
 *      @field to {string} : Its end's.
 *      @field length {ValueWithUnits} : Along its path, plus both ports' extra lengths.
 *      @field cutLength {ValueWithUnits} : What's cut: its length less the devices' own leads.
 *      @field mass {ValueWithUnits}
 *      @field ports {array} : The `portKey` of each device port it ends at, so later wires leave them for others.
 * }}
 */
export type WireRecord typecheck canBeWireRecord;

export predicate canBeWireRecord(value)
{
    value is map;
    value.name is string;
    value.wireType is WireType;
    value.gauge is string;
    value.from is string;
    value.to is string;
    isLength(value.length);
    isLength(value.cutLength);
    value.mass is ValueWithUnits;
    value.ports is array;
}

/**
 * A wire mount, as Robot wire mount records it on its mate connector, whose z axis points out of the part and whose
 * x axis runs along the wire.
 *
 * @param value {{
 *      @field kind {string} : `"zipTie"`, the only kind so far.
 *      @field key {string} : Which mount it is, unique in the Part Studio; its zip tie's `ZipTie` has the same.
 * }}
 */
export type WiringMount typecheck canBeWiringMount;

export predicate canBeWiringMount(value)
{
    value is map;
    value.kind is string;
    value.key is string;
}

/**
 * A wire through a mount: where it lies across the mount (along the mount's y axis), and how wide and high it is.
 */
export type MountedWire typecheck canBeMountedWire;

export predicate canBeMountedWire(value)
{
    value is map;
    value.wire is string;
    isLength(value.offset);
    isLength(value.width);
    isLength(value.height);
}

/**
 * Where the next wire through a mount goes: beside the ones already there, along the mount's y axis.
 */
export function nextMountOffset(mounted is array, width is ValueWithUnits) returns ValueWithUnits
{
    if (mounted == [])
    {
        return 0 * meter;
    }
    var far = -inf * meter;
    for (var wire in mounted)
    {
        far = max(far, wire.offset + wire.width / 2);
    }
    return far + width / 2;
}

/**
 * The span the wires through a mount cover across it, along its y axis: `{ "low", "high" }`, or `undefined` for none.
 */
export function mountedSpan(mounted is array)
{
    if (mounted == [])
    {
        return undefined;
    }
    var low = inf * meter;
    var high = -inf * meter;
    for (var wire in mounted)
    {
        low = min(low, wire.offset - wire.width / 2);
        high = max(high, wire.offset + wire.width / 2);
    }
    return { "low" : low, "high" : high };
}

/**
 * Where a zip tie's two holes go across a mount, along its y axis: either side of the span the wires cover, each
 * hole's edge at the span's edge. A mount with no wires is spanned as if it held `emptyWidth`, centered.
 */
export function zipTieHoleOffsets(mounted is array, holeDiameter is ValueWithUnits, emptyWidth is ValueWithUnits) returns array
{
    const span = mountedSpan(mounted) ?? { "low" : -emptyWidth / 2, "high" : emptyWidth / 2 };
    return [span.low - holeDiameter / 2, span.high + holeDiameter / 2];
}

/** On a zip tie: a `ZipTie`. */
export const ZIP_TIE_ATTRIBUTE = "wiringZipTie";

/**
 * A zip tie, drawn at a mount, which picks the mount in Robot wire.
 *
 * @param value {{
 *      @field mount {string} : Its mount's `WiringMount` key.
 * }}
 */
export type ZipTie typecheck canBeZipTie;

export predicate canBeZipTie(value)
{
    value is map;
    value.mount is string;
}

/** A small zip tie's band: 2.5 mm wide (along the wire) and 1 mm thick. */
export const ZIP_TIE_WIDTH = 2.5 * millimeter;
export const ZIP_TIE_THICKNESS = 1 * millimeter;

/**
 * Where a zip tie's band runs, at its center, in the mount's y-z plane: through each hole (`zipTieHoleOffsets`), over
 * the highest wire, and under the wall, `depth` below the mount.
 */
export function zipTieLoop(mounted is array, holeDiameter is ValueWithUnits, emptyWidth is ValueWithUnits, depth is ValueWithUnits) returns map
{
    const holes = zipTieHoleOffsets(mounted, holeDiameter, emptyWidth);
    var top = 0 * meter;
    for (var wire in mounted)
    {
        top = max(top, wire.height);
    }
    return { "low" : holes[0], "high" : holes[1], "top" : top + ZIP_TIE_THICKNESS / 2, "bottom" : -depth - ZIP_TIE_THICKNESS / 2 };
}

/**
 * Builds a zip tie at a mount, around `loop` (`zipTieLoop`), named and tagged with its mount's key.
 */
export function buildZipTie(context is Context, id is Id, mount is CoordSystem, loop is map, key is string)
{
    const yAxis = cross(mount.zAxis, mount.xAxis);
    const sketch = newSketchOnPlane(context, id + "sketch", { "sketchPlane" : plane(mount.origin, mount.xAxis, yAxis) });
    const half = ZIP_TIE_THICKNESS / 2;
    skRectangle(sketch, "outer", { "firstCorner" : vector(loop.low - half, loop.bottom - half), "secondCorner" : vector(loop.high + half, loop.top + half) });
    skRectangle(sketch, "inner", { "firstCorner" : vector(loop.low + half, loop.bottom + half), "secondCorner" : vector(loop.high - half, loop.top - half) });
    skSolve(sketch);
    opExtrude(context, id + "band", {
                "entities" : qSketchRegion(id + "sketch", true),
                "direction" : mount.xAxis,
                "endBound" : BoundingType.BLIND,
                "endDepth" : ZIP_TIE_WIDTH / 2,
                "startBound" : BoundingType.BLIND,
                "startDepth" : ZIP_TIE_WIDTH / 2
            });
    const band = qCreatedBy(id + "band", EntityType.BODY);
    setProperty(context, { "entities" : band, "propertyType" : PropertyType.NAME, "value" : "Zip tie" });
    setProperty(context, { "entities" : band, "propertyType" : PropertyType.APPEARANCE, "value" : WIRE_BLACK });
    setAttribute(context, { "entities" : band, "name" : ZIP_TIE_ATTRIBUTE, "attribute" : { "mount" : key } as ZipTie });
    opDeleteBodies(context, id + "deleteSketch", { "entities" : qCreatedBy(id + "sketch", EntityType.BODY) });
}

/**
 * How deep the wall under a mount is: to where a ray down from it leaves the part, so a tube's far wall isn't cut;
 * `undefined` with nothing under it.
 */
export function wallDepth(context is Context, part is Query, frame is CoordSystem)
{
    const start = 1 * millimeter;
    const hits = filter(evRaycast(context, {
                        "entities" : part,
                        "ray" : line(frame.origin + frame.zAxis * start, -frame.zAxis),
                        "closest" : false
                    }), hit => hit.entityType == EntityType.FACE);
    if (size(hits) < 2)
    {
        return undefined;
    }
    return hits[1].distance - start;
}

/**
 * One end of a wire: a port's position and the direction its wire leaves in, and how far the wire runs straight
 * before it may bend.
 */
export type WireEnd typecheck canBeWireEnd;

export predicate canBeWireEnd(value)
{
    value is map;
    is3dLengthVector(value.position);
    is3dDirection(value.direction);
    isLength(value.leadLength);
}

/**
 * A point a wire passes through, running along `run` (either way) for `straight` either side of it.
 */
export type WireWaypoint typecheck canBeWireWaypoint;

export predicate canBeWireWaypoint(value)
{
    value is map;
    is3dLengthVector(value.position);
    is3dDirection(value.run);
}

/**
 * A wire's path: the corners of a polyline whose interior corners are each bent to `bendRadius`.
 *
 * @param value {{
 *      @field points {array} : The polyline's corners, from the start's port to the end's.
 *      @field bendRadius {ValueWithUnits}
 *      @field length {ValueWithUnits} : The path's length, along its bends.
 *      @field error {map} : @optional Where it doesn't fit: `{ "point" }`, the index of the corner which can't bend
 *              (it turns back on itself), or `{ "segment" }`, the index of the segment too short for its bends.
 * }}
 */
export type WirePath typecheck canBeWirePath;

export predicate canBeWirePath(value)
{
    value is map;
    value.points is array;
    isLength(value.bendRadius);
    isLength(value.length);
}

/**
 * The angle a polyline turns through at `points[i]`, an interior corner.
 */
export function turnAngle(points is array, i is number) returns ValueWithUnits
{
    return angleBetween(points[i] - points[i - 1], points[i + 1] - points[i]);
}

/**
 * Points along `points` with each corner bent, as near `radius` as fits between its neighbors: a preview of a path
 * whose bends don't all fit.
 */
export function bentPreview(points is array, radius is ValueWithUnits) returns array
{
    var preview = [points[0]];
    for (var i = 1; i < size(points) - 1; i += 1)
    {
        const turn = turnAngle(points, i);
        const incoming = normalize(points[i] - points[i - 1]);
        const outgoing = normalize(points[i + 1] - points[i]);
        if (tolerantEqualsZero(turn) || parallelVectors(incoming, outgoing))
        {
            preview = append(preview, points[i]);
            continue;
        }
        const room = min(norm(points[i] - points[i - 1]), norm(points[i + 1] - points[i])) / 2;
        const reach = min(radius * tan(turn / 2), room);
        const bent = reach / tan(turn / 2);
        const center = points[i] + normalize(outgoing - incoming) * bent / cos(turn / 2);
        const start = points[i] - incoming * reach;
        const axis = normalize(cross(incoming, outgoing));
        const count = max(1, ceil(turn / (10 * degree)));
        for (var k = 0; k <= count; k += 1)
        {
            preview = append(preview, center + rotationMatrix3d(axis, turn * k / count) * (start - center));
        }
    }
    return append(preview, points[size(points) - 1]);
}

/**
 * How far a bend of `radius` at an interior corner reaches along each of its segments.
 */
export function bendReach(points is array, i is number, radius is ValueWithUnits) returns ValueWithUnits
{
    const turn = turnAngle(points, i);
    return radius * tan(turn / 2);
}

/**
 * Leaves out corners which are the same as the one before them, and interior corners which don't turn.
 */
export function simplifyPolyline(points is array) returns array
{
    var distinct = [];
    for (var point in points)
    {
        if (distinct == [] || !tolerantEquals(point, distinct[size(distinct) - 1]))
        {
            distinct = append(distinct, point);
        }
    }
    var result = [distinct[0]];
    for (var i = 1; i < size(distinct) - 1; i += 1)
    {
        if (!parallelVectors(distinct[i] - result[size(result) - 1], distinct[i + 1] - distinct[i]) ||
            dot(distinct[i] - result[size(result) - 1], distinct[i + 1] - distinct[i]) < 0 * meter ^ 2)
        {
            result = append(result, distinct[i]);
        }
    }
    return size(distinct) > 1 ? append(result, distinct[size(distinct) - 1]) : result;
}

/**
 * The polyline through a wire's waypoints: out of the start's port along its direction for its lead, straight
 * through each waypoint along its run (`straight[i]` either side), and into the end's port along its lead.
 * Each waypoint's run is turned to point from the corner before it toward the next waypoint.
 */
function waypointPolyline(start is WireEnd, waypoints is array, end is WireEnd, straight is array) returns array
{
    // A lead of 0 adds no point, which would repeat the end's
    var points = tolerantEqualsZero(start.leadLength) ? [start.position] : [start.position, start.position + start.direction * start.leadLength];
    const endLead = end.position + end.direction * end.leadLength;
    for (var i, waypoint in waypoints)
    {
        const next = i + 1 < size(waypoints) ? waypoints[i + 1].position : endLead;
        const previous = points[size(points) - 1];
        const run = dot(waypoint.run, next - previous) < 0 * meter ? -waypoint.run : waypoint.run;
        points = append(points, waypoint.position - run * straight[i]);
        points = append(points, waypoint.position + run * straight[i]);
    }
    return concatenateArrays([points, tolerantEqualsZero(end.leadLength) ? [end.position] : [endLead, end.position]]);
}

/**
 * A wire's path from `start` to `end` through `waypoints`, with every corner bent to `bendRadius`. A waypoint's
 * straight run is long enough for the bends at each of its ends.
 */
export function wirePath(start is WireEnd, waypoints is array, end is WireEnd, bendRadius is ValueWithUnits) returns WirePath
{
    var straight = makeArray(size(waypoints), bendRadius);
    var points;
    // A waypoint's bends depend on how long its run is, so lengthen the runs until they hold their bends
    for (var pass = 0; pass < 4; pass += 1)
    {
        points = waypointPolyline(start, waypoints, end, straight);
        var grew = false;
        for (var i = 0; i < size(waypoints); i += 1)
        {
            // Its run's corners are points 2 + 2i and 3 + 2i
            var needed = 0 * meter;
            for (var corner in [2 + 2 * i, 3 + 2 * i])
            {
                if (tolerantEqualsZero(norm(points[corner] - points[corner - 1])) || tolerantEqualsZero(norm(points[corner + 1] - points[corner])))
                {
                    continue;
                }
                const turn = turnAngle(points, corner);
                if (tolerantLessThan(turn, PI * radian))
                {
                    needed = max(needed, bendRadius * tan(turn / 2));
                }
            }
            if (tolerantGreaterThan(needed, straight[i]))
            {
                straight[i] = needed;
                grew = true;
            }
        }
        if (!grew)
        {
            break;
        }
    }
    return bentPath(simplifyPolyline(points), bendRadius);
}

/**
 * A polyline's length with every interior corner bent to `radius`, or where the bends don't fit.
 */
export function bentPath(points is array, radius is ValueWithUnits) returns WirePath
{
    var reaches = makeArray(size(points), 0 * meter);
    var length = 0 * meter;
    for (var i = 1; i < size(points) - 1; i += 1)
    {
        const turn = turnAngle(points, i);
        if (tolerantEquals(turn, PI * radian))
        {
            return { "points" : points, "bendRadius" : radius, "length" : 0 * meter, "error" : { "point" : i } } as WirePath;
        }
        reaches[i] = radius * tan(turn / 2);
        length += radius * turn / radian - 2 * reaches[i];
    }
    for (var i = 0; i < size(points) - 1; i += 1)
    {
        const segment = norm(points[i + 1] - points[i]);
        if (tolerantLessThan(segment, reaches[i] + reaches[i + 1]))
        {
            return { "points" : points, "bendRadius" : radius, "length" : 0 * meter, "error" : { "segment" : i } } as WirePath;
        }
        length += segment;
    }
    return { "points" : points, "bendRadius" : radius, "length" : length } as WirePath;
}

/**
 * Where a pair's conductors must lie flat: at `position` on the wire's centerline, side by side along `across`.
 */
export type FlatKey typecheck canBeFlatKey;

export predicate canBeFlatKey(value)
{
    value is map;
    is3dLengthVector(value.position);
    is3dDirection(value.across);
}

/**
 * Points along a bent path's centerline, at most `step` apart (and every 10° around a bend), each with its tangent,
 * its distance along the path, and `lateral` carried along without twisting (rotated with each bend). Each key's
 * position on a straight segment is a point of its own: `keyIndices` holds each key's point, in order.
 */
export function centerlineSamples(path is WirePath, lateral is Vector, keys is array, step is ValueWithUnits) returns map
{
    const points = path.points;
    var samples = [];
    var keyIndices = [];
    var current = points[0];
    var along = 0 * meter;
    for (var i = 1; i < size(points); i += 1)
    {
        const isLast = i == size(points) - 1;
        const incoming = normalize(points[i] - points[i - 1]);
        var lineEnd = points[i];
        var outgoing;
        var turn = 0 * radian;
        if (!isLast)
        {
            outgoing = normalize(points[i + 1] - points[i]);
            turn = turnAngle(points, i);
            lineEnd = points[i] - incoming * path.bendRadius * tan(turn / 2);
        }

        // The straight segment, with any key on it
        const lineLength = norm(lineEnd - current);
        const count = max(1, ceil(lineLength / step));
        var parameters = mapArray(range(0, count - 1), k => k / count);
        while (size(keyIndices) < size(keys))
        {
            const key = keys[size(keyIndices)];
            const t = tolerantEqualsZero(lineLength) ? 0 : dot(key.position - current, incoming) / lineLength;
            if (t < 0 || t > 1 || !tolerantEquals(current + incoming * lineLength * t, key.position))
            {
                break;
            }
            parameters = append(filter(parameters, p => !tolerantEquals(p * lineLength, t * lineLength)), t);
            parameters = sort(parameters, function(a, b)
                {
                    return a - b;
                });
            keyIndices = append(keyIndices, size(samples) + indexOf(parameters, t));
        }
        for (var t in parameters)
        {
            samples = append(samples, { "position" : current + incoming * lineLength * t, "tangent" : incoming, "lateral" : lateral, "along" : along + lineLength * t });
        }
        along += lineLength;
        current = lineEnd;
        if (isLast)
        {
            samples = append(samples, { "position" : current, "tangent" : incoming, "lateral" : lateral, "along" : along });
            break;
        }

        // The bend, around its center
        if (tolerantEqualsZero(turn))
        {
            continue;
        }
        const axis = normalize(cross(incoming, outgoing));
        const center = points[i] + normalize(outgoing - incoming) * path.bendRadius / cos(turn / 2);
        const arcCount = max(1, ceil(turn / (10 * degree)));
        for (var k = 0; k < arcCount; k += 1)
        {
            const rotation = rotationMatrix3d(axis, turn * k / arcCount);
            samples = append(samples, {
                        "position" : center + rotation * (current - center),
                        "tangent" : rotation * incoming,
                        "lateral" : rotation * lateral,
                        "along" : along + path.bendRadius * turn * k / arcCount / radian
                    });
        }
        const rotation = rotationMatrix3d(axis, turn);
        current = center + rotation * (current - center);
        lateral = rotation * lateral;
        along += path.bendRadius * turn / radian;
    }
    return { "samples" : samples, "keyIndices" : keyIndices };
}

/**
 * The angle from `from` to `to` about `axis`, counterclockwise looking against it.
 */
export function signedAngle(from is Vector, to is Vector, axis is Vector) returns ValueWithUnits
{
    return atan2(dot(cross(from, to), axis), dot(from, to));
}

/**
 * The paths of a pair's two conductors, `spacing` apart either side of the centerline: side by side along `lateral`
 * at the start, and along each key's `across` at its key, twisting evenly in between, the least way round (either
 * side may come first). After the last key, they keep its twist.
 *
 * @returns {array} : Two arrays of points, the first conductor's on the side `lateral` points to.
 */
export function pairConductorPaths(path is WirePath, lateral is Vector, keys is array, spacing is ValueWithUnits, step is ValueWithUnits) returns array
{
    const centerline = centerlineSamples(path, lateral, keys, step);
    const samples = centerline.samples;
    if (size(centerline.keyIndices) != size(keys))
    {
        throw regenError("A mount isn't on the wire's path.");
    }

    // The twist at each key: none at the start, then the least from the twist before it
    var twistIndices = [0];
    var twists = [0 * radian];
    for (var k, key in keys)
    {
        const sample = samples[centerline.keyIndices[k]];
        const previous = twists[size(twists) - 1];
        var twist = signedAngle(sample.lateral, key.across, sample.tangent);
        // Either side first is flat, so any half turn
        twist += round((previous - twist) / (PI * radian)) * PI * radian;
        twistIndices = append(twistIndices, centerline.keyIndices[k]);
        twists = append(twists, twist);
    }

    var first = [];
    var second = [];
    var segment = 0;
    for (var i, sample in samples)
    {
        while (segment < size(twistIndices) - 1 && i > twistIndices[segment + 1])
        {
            segment += 1;
        }
        var twist = twists[segment];
        if (segment < size(twistIndices) - 1)
        {
            const start = samples[twistIndices[segment]].along;
            const span = samples[twistIndices[segment + 1]].along - start;
            const fraction = tolerantEqualsZero(span) ? 1 : (sample.along - start) / span;
            twist = twists[segment] + (twists[segment + 1] - twists[segment]) * fraction;
        }
        const side = rotationMatrix3d(sample.tangent, twist) * sample.lateral * spacing / 2;
        first = append(first, sample.position + side);
        second = append(second, sample.position - side);
    }
    return [first, second];
}
