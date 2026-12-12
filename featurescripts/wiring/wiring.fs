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

/**
 * A wire type's cable.
 *
 * @param value {{
 *      @field name {string} : What wire parts are named with.
 *      @field conductorDiameter {ValueWithUnits} : Each conductor's diameter, over its insulation.
 *      @field colors {array} : One `Color` per conductor: one for a round cable, two for a pair.
 *      @field bendRadius {ValueWithUnits} : The minimum bend radius of the cable's centerline.
 * }}
 */
export type WireSpec typecheck canBeWireSpec;

export predicate canBeWireSpec(value)
{
    value is map;
    value.name is string;
    isLength(value.conductorDiameter);
    value.colors is array;
    size(value.colors) == 1 || size(value.colors) == 2;
    isLength(value.bendRadius);
}

export const CAN_YELLOW = color(240 / 255, 200 / 255, 30 / 255);
export const CAN_GREEN = color(40 / 255, 160 / 255, 70 / 255);
export const WIRE_RED = color(200 / 255, 30 / 255, 30 / 255);
export const WIRE_BLACK = color(40 / 255, 40 / 255, 40 / 255);
export const ETHERNET_BLUE = color(40 / 255, 90 / 255, 200 / 255);

// Placeholders, not measured: typical silicone-insulated wire, with bend radii of about 5 diameters (4 for Ethernet)
export const WIRE_SPECS = {
        WireType.CAN : { "name" : "CAN", "conductorDiameter" : 1.6 * millimeter, "colors" : [CAN_YELLOW, CAN_GREEN], "bendRadius" : 8 * millimeter },
        WireType.POWER : { "name" : "Power", "conductorDiameter" : 3.5 * millimeter, "colors" : [WIRE_RED, WIRE_BLACK], "bendRadius" : 18 * millimeter },
        WireType.BATTERY : { "name" : "Battery power", "conductorDiameter" : 7.5 * millimeter, "colors" : [WIRE_RED, WIRE_BLACK], "bendRadius" : 38 * millimeter },
        WireType.ETHERNET : { "name" : "Ethernet", "conductorDiameter" : 6 * millimeter, "colors" : [ETHERNET_BLUE], "bendRadius" : 24 * millimeter }
    };

/**
 * How far apart a pair's conductors are, center to center: a little less than a diameter, so the two overlap and
 * sweep into one part.
 */
export const PAIR_SPACING_RATIO = 0.9;

export function wireSpec(wireType is WireType) returns WireSpec
{
    return WIRE_SPECS[wireType] as WireSpec;
}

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

/** On a device's port mate connector: a `WiringPort`. */
export const PORT_ATTRIBUTE = "wiringPort";
/** On a wire mount's mate connector: a `WiringMount`. */
export const MOUNT_ATTRIBUTE = "wiringMount";
/** On a wire mount's mate connector: an array of `MountedWire`s, one per wire through it, added to by each wire. */
export const MOUNTED_WIRES_ATTRIBUTE = "wiringMountedWires";
/** On the part a wire mount is on: `true`, so the mount holes feature can find it by history. */
export const MOUNT_PART_ATTRIBUTE = "wiringMountPart";
/** On a wire's part: a map of its type and length. */
export const WIRE_ATTRIBUTE = "wiringWire";

/**
 * A device's connector, as Robot electronics records it on the port's mate connector.
 *
 * @param value {{
 *      @field device {string} : The device's name, with the feature's label if it has one.
 *      @field port {string} : The port's name, like `"CAN"` or `"Power"`.
 *      @field wireType {WireType} : The wire that plugs into it.
 *      @field leadLength {ValueWithUnits} : How far the wire runs straight out of the connector to its first tie-down.
 *      @field extraLength {ValueWithUnits} : Wire to add to the routed length for the crimp or connector.
 * }}
 */
export type WiringPort typecheck canBeWiringPort;

export predicate canBeWiringPort(value)
{
    value is map;
    value.device is string;
    value.port is string;
    value.wireType is WireType;
    isLength(value.leadLength);
    isLength(value.extraLength);
}

/**
 * A wire mount, as Robot wire mount records it on its mate connector, whose z axis points out of the part and whose
 * x axis runs along the wire.
 *
 * @param value {{
 *      @field kind {string} : `"zipTie"`, the only kind so far.
 * }}
 */
export type WiringMount typecheck canBeWiringMount;

export predicate canBeWiringMount(value)
{
    value is map;
    value.kind is string;
}

/**
 * A wire through a mount: where it lies across the mount (along the mount's y axis), and how wide it is.
 */
export type MountedWire typecheck canBeMountedWire;

export predicate canBeMountedWire(value)
{
    value is map;
    value.wire is string;
    isLength(value.offset);
    isLength(value.width);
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
    var points = [start.position, start.position + start.direction * start.leadLength];
    const endLead = end.position + end.direction * end.leadLength;
    for (var i, waypoint in waypoints)
    {
        const next = i + 1 < size(waypoints) ? waypoints[i + 1].position : endLead;
        const previous = points[size(points) - 1];
        const run = dot(waypoint.run, next - previous) < 0 * meter ? -waypoint.run : waypoint.run;
        points = append(points, waypoint.position - run * straight[i]);
        points = append(points, waypoint.position + run * straight[i]);
    }
    return concatenateArrays([points, [endLead, end.position]]);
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
