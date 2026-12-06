FeatureScript 2960;
import(path : "onshape/std/common.fs", version : "2960.0");

import(path : "core/location.fs", version : "");
export import(path : "core/fit.fs", version : "");
RobotFanGrateIcon::import(path : "fanGrate/robotFanGrateIcon.svg", version : "");

export enum FanGratePattern
{
    annotation { "Name" : "Slots" }
    SLOTS,
    annotation { "Name" : "Rings" }
    RINGS
}

export enum FanSize
{
    annotation { "Name" : "40 mm" }
    _40_MM,
    annotation { "Name" : "60 mm" }
    _60_MM,
    annotation { "Name" : "80 mm" }
    _80_MM,
    annotation { "Name" : "92 mm" }
    _92_MM,
    annotation { "Name" : "120 mm" }
    _120_MM
}

const SLOT_WIDTH_BOUNDS = { (meter) : [1e-5, 0.00635, 0.1], (inch) : 0.25, (millimeter) : 6.5 } as LengthBoundSpec;
const WEB_WIDTH_BOUNDS = { (meter) : [1e-5, 0.003175, 0.1], (inch) : 0.125, (millimeter) : 3 } as LengthBoundSpec;
const SPOKE_BOUNDS = { (unitless) : [2, 4, 12] } as IntegerBoundSpec;

annotation {
        "Feature Type Name" : "Robot fan grate",
        "Feature Type Description" : "Cut slots for a fan to blow through, narrow enough to keep fingers out.",
        "Icon" : RobotFanGrateIcon::BLOB_DATA
    }
export const robotFanGrate = defineFeature(function(context is Context, id is Id, definition is map)
    precondition
    {
        annotation { "Name" : "Pattern", "UIHint" : ["HORIZONTAL_ENUM", "REMEMBER_PREVIOUS_VALUE"] }
        definition.pattern is FanGratePattern;

        locationPredicate(definition, "fan grate");

        annotation { "Name" : "Face to cut", "Filter" : EntityType.FACE && ModifiableEntityOnly.YES && GeometryType.PLANE, "MaxNumberOfPicks" : 1 }
        definition.face is Query;

        annotation { "Name" : "Fan size", "Default" : FanSize._80_MM, "UIHint" : ["REMEMBER_PREVIOUS_VALUE"] }
        definition.fanSize is FanSize;

        annotation { "Name" : "Slot width", "UIHint" : ["REMEMBER_PREVIOUS_VALUE"] }
        isLength(definition.slotWidth, SLOT_WIDTH_BOUNDS);

        annotation { "Name" : "Web width", "UIHint" : ["REMEMBER_PREVIOUS_VALUE"] }
        isLength(definition.webWidth, WEB_WIDTH_BOUNDS);

        if (definition.pattern == FanGratePattern.RINGS)
        {
            annotation { "Name" : "Spokes", "UIHint" : ["REMEMBER_PREVIOUS_VALUE"] }
            isInteger(definition.spokes, SPOKE_BOUNDS);
        }

        annotation { "Name" : "Angle", "UIHint" : ["REMEMBER_PREVIOUS_VALUE"] }
        isAngle(definition.angle, ANGLE_360_ZERO_DEFAULT_BOUNDS);

        annotation { "Name" : "Mounting holes", "Default" : true, "UIHint" : ["REMEMBER_PREVIOUS_VALUE"] }
        definition.mountingHoles is boolean;

        if (definition.mountingHoles)
        {
            fitPredicate(definition);
        }
    }
    {
        const location = verifyNonemptyLocation(context, definition);
        const face = verifyNonemptyQuery(context, definition, "face", "Select a face to cut.")[0];
        const part = qOwnerBody(face);

        const facePlane = evPlane(context, { "face" : face });
        const locationPlane = selectionPlane(context, location);
        if (locationPlane == undefined)
        {
            throw regenError("Select a sketch point, circle, or mate connector to use.", ["location"], location);
        }

        // The fan's sides run along the location's x axis, laid flat on the face
        var x = locationPlane.x - facePlane.normal * dot(locationPlane.x, facePlane.normal);
        if (tolerantEqualsZero(norm(x)))
        {
            x = perpendicularVector(facePlane.normal);
        }
        const center = project(facePlane, locationPlane.origin);
        const sketchPlane = plane(center, facePlane.normal, normalize(x));

        const grate = fanGrateLayout(definition);
        if (grate.slots == [] && grate.arcs == [])
        {
            throw regenError("No slots fit in the fan's opening, decrease slot width or web width.", ["slotWidth", "webWidth"], location);
        }

        const sketchId = id + "sketch";
        sketchFanGrate(context, sketchId, sketchPlane, definition, grate);

        const depth = evBox3d(context, { "topology" : part, "tight" : false })->box3dDiagonalLength();
        opExtrude(context, id + "tool", {
                    "entities" : qSketchRegion(sketchId),
                    "direction" : -facePlane.normal,
                    "endBound" : BoundingType.BLIND,
                    "endDepth" : depth
                });
        const tools = qCreatedBy(id + "tool", EntityType.BODY);

        try
        {
            opBoolean(context, id + "cut", {
                        "tools" : tools,
                        "targets" : part,
                        "operationType" : BooleanOperationType.SUBTRACTION
                    });
        }
        catch
        {
            // A failed boolean changes nothing, so the tools are still there to show
            setErrorEntities(context, id, { "entities" : tools });
            throw regenError("Failed to cut fan grate.", ["face"], qCreatedBy(sketchId, EntityType.EDGE));
        }
        opDeleteBodies(context, id + "deleteSketch", { "entities" : qCreatedBy(sketchId, EntityType.BODY) });
    });

/**
 * A fan's dimensions: its `opening`, the diameter its blades sweep, its mounting holes' `holeSpacing` (center to center,
 * along a side) and the `screw` they take, as std's hole tables name it.
 */
export function fanSpec(fanSize is FanSize) returns map
{
    const size = switch (fanSize) {
                FanSize._40_MM : 40,
                FanSize._60_MM : 60,
                FanSize._80_MM : 80,
                FanSize._92_MM : 92,
                FanSize._120_MM : 120
            } * millimeter;
    const holeSpacing = switch (fanSize) {
                FanSize._40_MM : 32,
                FanSize._60_MM : 50,
                FanSize._80_MM : 71.5,
                FanSize._92_MM : 82.5,
                FanSize._120_MM : 105
            } * millimeter;
    return {
            "opening" : size - 4 * millimeter,
            "holeSpacing" : holeSpacing,
            "screw" : fanSize == FanSize._40_MM ? "M3" : "M4"
        };
}

/**
 * The grate's slots, in the fan's plane, centered on it, before turning by `definition.angle`: `slots`, straight ones,
 * as the `start` and `end` of each one's center line (the same point for a round hole), and `arcs`, ring ones, as each
 * one's center line's `radius` and `startAngle` and `endAngle`. Every slot is `slotWidth` wide with round ends, lies
 * inside the fan's opening, and is at least `webWidth` from the next.
 */
export function fanGrateLayout(definition is map) returns map
{
    const radius = fanSpec(definition.fanSize).opening / 2;
    const halfWidth = definition.slotWidth / 2;
    const pitch = definition.slotWidth + definition.webWidth;
    // Slots' center lines stay this far inside the opening
    const inner = radius - halfWidth;
    var result = { "slots" : [], "arcs" : [] };
    if (inner < 0 * meter)
    {
        return result;
    }

    if (definition.pattern == FanGratePattern.SLOTS)
    {
        const count = floor(2 * inner / pitch + TOLERANCE.zeroLength) + 1;
        for (var i = 0; i < count; i += 1)
        {
            const y = (i - (count - 1) / 2) * pitch;
            const halfLength = sqrt(max(inner ^ 2 - y ^ 2, 0 * meter ^ 2));
            result.slots = append(result.slots, { "start" : vector(-halfLength, y), "end" : vector(halfLength, y) });
        }
        return result;
    }

    // Each ring is cut by spokes, where its slots' round ends are a web apart
    const spokeAngle = 360 * degree / definition.spokes;
    for (var ringRadius = inner; ringRadius > halfWidth; ringRadius -= pitch)
    {
        const chord = pitch / (2 * ringRadius);
        if (chord >= 1)
        {
            break;
        }
        const gap = 2 * asin(chord);
        if (!tolerantGreaterThan(spokeAngle, gap))
        {
            break;
        }
        for (var i = 0; i < definition.spokes; i += 1)
        {
            const startAngle = i * spokeAngle + gap / 2;
            result.arcs = append(result.arcs, { "radius" : ringRadius, "startAngle" : startAngle, "endAngle" : startAngle + spokeAngle - gap });
        }
    }
    return result;
}

/**
 * Sketches the grate on `plane`, centered on its origin with the fan's sides along its x axis: `grate`'s slots
 * (`fanGrateLayout`), turned by `definition.angle`, and the fan's mounting holes if `definition.mountingHoles`.
 */
export function sketchFanGrate(context is Context, id is Id, plane is Plane, definition is map, grate is map)
{
    const sketch = newSketchOnPlane(context, id, { "sketchPlane" : plane });
    const halfWidth = definition.slotWidth / 2;
    const turn = rotationMatrix3d(vector(0, 0, 1), definition.angle);
    const turned = function(point is Vector) returns Vector
        {
            const result = turn * vector(point[0], point[1], 0 * meter);
            return vector(result[0], result[1]);
        };
    const polar = function(radius is ValueWithUnits, angle is ValueWithUnits) returns Vector
        {
            return turned(vector(radius * cos(angle), radius * sin(angle)));
        };

    for (var i, slot in grate.slots)
    {
        const name = "slot" ~ i;
        if (tolerantEquals(slot.start, slot.end))
        {
            skCircle(sketch, name, { "center" : turned(slot.start), "radius" : halfWidth });
            continue;
        }
        const along = normalize(slot.end - slot.start);
        const side = vector(-along[1], along[0]) * halfWidth;
        const out = along * halfWidth;
        skLineSegment(sketch, name ~ ".left", { "start" : turned(slot.start + side), "end" : turned(slot.end + side) });
        skArc(sketch, name ~ ".endArc", { "start" : turned(slot.end + side), "mid" : turned(slot.end + out), "end" : turned(slot.end - side) });
        skLineSegment(sketch, name ~ ".right", { "start" : turned(slot.end - side), "end" : turned(slot.start - side) });
        skArc(sketch, name ~ ".startArc", { "start" : turned(slot.start - side), "mid" : turned(slot.start - out), "end" : turned(slot.start + side) });
    }

    for (var i, arc in grate.arcs)
    {
        const name = "arc" ~ i;
        const mid = (arc.startAngle + arc.endAngle) / 2;
        const outer = arc.radius + halfWidth;
        const inner = arc.radius - halfWidth;
        skArc(sketch, name ~ ".outer", { "start" : polar(outer, arc.startAngle), "mid" : polar(outer, mid), "end" : polar(outer, arc.endAngle) });
        skArc(sketch, name ~ ".endArc", {
                    "start" : polar(outer, arc.endAngle),
                    "mid" : polar(arc.radius, arc.endAngle) + polar(halfWidth, arc.endAngle + 90 * degree),
                    "end" : polar(inner, arc.endAngle)
                });
        skArc(sketch, name ~ ".inner", { "start" : polar(inner, arc.endAngle), "mid" : polar(inner, mid), "end" : polar(inner, arc.startAngle) });
        skArc(sketch, name ~ ".startArc", {
                    "start" : polar(inner, arc.startAngle),
                    "mid" : polar(arc.radius, arc.startAngle) + polar(halfWidth, arc.startAngle - 90 * degree),
                    "end" : polar(outer, arc.startAngle)
                });
    }

    if (definition.mountingHoles)
    {
        const fan = fanSpec(definition.fanSize);
        const holeRadius = fastenerHoleDiameter(definition, fan.screw) / 2;
        const offset = fan.holeSpacing / 2;
        for (var i, corner in [vector(1, 1), vector(-1, 1), vector(-1, -1), vector(1, -1)])
        {
            skCircle(sketch, "hole" ~ i, { "center" : corner * offset, "radius" : holeRadius });
        }
    }
    skSolve(sketch);
}
