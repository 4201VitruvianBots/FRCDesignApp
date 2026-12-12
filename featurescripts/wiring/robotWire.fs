FeatureScript 2960;
import(path : "onshape/std/common.fs", version : "2960.0");

import(path : "core/coreUtils.fs", version : "");
import(path : "core/robotFeature.fs", version : "");
// Exports WireType, a parameter type
export import(path : "wiring/wiring.fs", version : "");

const LEAD_LENGTH_BOUNDS = { (meter) : [0, 0.0254, 500], (inch) : 1, (millimeter) : 25 } as LengthBoundSpec;
const DIAMETER_BOUNDS = { (meter) : [1e-5, 0.002, 500], (inch) : 0.0625, (millimeter) : 2 } as LengthBoundSpec;
const BEND_RADIUS_BOUNDS = { (meter) : [1e-5, 0.01, 500], (inch) : 0.375, (millimeter) : 10 } as LengthBoundSpec;

// Fine enough that the fitted splines follow the bends and twist closely
const CONDUCTOR_PATH_STEP = 5 * millimeter;

// Every wire type but a cable sold whole (`hasGauge`)
predicate hasGaugeChoice(definition is map)
{
    definition.wireType != WireType.ETHERNET;
}

predicate isCustomSize(definition is map)
{
    definition.customSize;
}

/**
 * Routes a wire between two ports (or any mate connectors), through wire mounts, bent no tighter than its minimum
 * bend radius, as one part.
 */
annotation { "Feature Type Name" : "Robot wire",
        "Feature Type Description" : "Route a wire between two devices' ports, through wire mounts." ~ CREDIT,
        "Editing Logic Function" : "robotWireEditLogic",
        "Icon" : RobotIcon::BLOB_DATA
    }
export const robotWire = defineFeature(function(context is Context, id is Id, definition is map)
    precondition
    {
        annotation { "Name" : "From", "Filter" : BodyType.MATE_CONNECTOR, "MaxNumberOfPicks" : 1, "UIHint" : UIHint.INITIAL_FOCUS }
        definition.from is Query;

        annotation { "Name" : "To", "Filter" : BodyType.MATE_CONNECTOR, "MaxNumberOfPicks" : 1 }
        definition.to is Query;

        annotation { "Name" : "Wire type", "UIHint" : ["REMEMBER_PREVIOUS_VALUE"] }
        definition.wireType is WireType;

        if (hasGaugeChoice(definition))
        {
            annotation { "Name" : "Gauge", "UIHint" : ["REMEMBER_PREVIOUS_VALUE"] }
            definition.gauge is WireGauge;
        }

        annotation { "Name" : "Mounts", "Item name" : "mount", "Item label template" : "#mount" }
        definition.mounts is array;
        for (var mount in definition.mounts)
        {
            annotation { "Name" : "Mount", "Filter" : BodyType.MATE_CONNECTOR, "MaxNumberOfPicks" : 1 }
            mount.mount is Query;
        }

        annotation { "Group Name" : "Other options", "Collapsed By Default" : true }
        {
            annotation { "Name" : "Lead length", "UIHint" : ["REMEMBER_PREVIOUS_VALUE"],
                        "Description" : "How far the wire runs straight out of a mate connector that isn't a device's port." }
            isLength(definition.leadLength, LEAD_LENGTH_BOUNDS);

            annotation { "Name" : "Custom size" }
            definition.customSize is boolean;

            if (isCustomSize(definition))
            {
                annotation { "Name" : "Conductor diameter", "UIHint" : ["REMEMBER_PREVIOUS_VALUE"] }
                isLength(definition.conductorDiameter, DIAMETER_BOUNDS);

                annotation { "Name" : "Minimum bend radius", "UIHint" : ["REMEMBER_PREVIOUS_VALUE"] }
                isLength(definition.bendRadius, BEND_RADIUS_BOUNDS);
            }
        }
    }
    {
        var spec = wireSpec(definition.wireType, definition.gauge);
        if (isCustomSize(definition))
        {
            // The same materials, at the custom size
            spec.linearDensity *= (definition.conductorDiameter / spec.conductorDiameter) ^ 2;
            spec.conductorDiameter = definition.conductorDiameter;
            spec.bendRadius = definition.bendRadius;
        }
        const width = cableWidth(spec);

        const from = wireEndOf(context, definition, "from");
        const to = wireEndOf(context, definition, "to");

        // 1. Where the wire lies at each mount: on the part, beside the wires already through it
        var waypoints = [];
        var mountedWires = [];
        var flatKeys = [];
        for (var i, item in definition.mounts)
        {
            if (isQueryEmpty(context, item.mount))
            {
                throw regenError("Select a mount.", ["mounts[" ~ i ~ "].mount"]);
            }
            if (isQueryEmpty(context, item.mount->qHasAttribute(MOUNT_ATTRIBUTE)))
            {
                throw regenError("Selected mate connector is not a wire mount.", ["mounts[" ~ i ~ "].mount"], item.mount);
            }
            const frame = evMateConnector(context, { "mateConnector" : item.mount });
            const mounted = getAttribute(context, { "entity" : item.mount, "name" : MOUNTED_WIRES_ATTRIBUTE }) ?? [];
            const offset = nextMountOffset(mounted, width);
            const across = cross(frame.zAxis, frame.xAxis);
            const position = frame.origin + frame.zAxis * spec.conductorDiameter / 2 + across * offset;
            waypoints = append(waypoints, { "position" : position, "run" : frame.xAxis } as WireWaypoint);
            flatKeys = append(flatKeys, { "position" : position, "across" : across } as FlatKey);
            mountedWires = append(mountedWires, append(mounted, { "wire" : toString(id), "offset" : offset, "width" : width } as MountedWire));
        }

        // 2. The path
        const path = wirePath(from.end, waypoints, to.end, spec.bendRadius);
        if (path.error != undefined)
        {
            const points = path.error.point != undefined ? [path.points[path.error.point]] :
                [path.points[path.error.segment], path.points[path.error.segment + 1]];
            for (var i, point in points)
            {
                opPoint(context, id + ("errorPoint" ~ i), { "point" : point });
            }
            setErrorEntities(context, id, { "entities" : qCreatedBy(id, EntityType.VERTEX) });
            throw regenError(path.error.point != undefined ?
                    "Wire turns back on itself at the highlighted point. Select mounts in order." :
                    "Minimum bend radius doesn't fit between the highlighted points. Move the mounts apart.",
                ["mounts"]);
        }
        opPolyline(context, id + "path", { "points" : path.points, "bendRadii" : makeArray(size(path.points) - 2, spec.bendRadius) });

        // 3. The conductors, swept along it, as one part: a pair's each along its own path, lying flat at every mount
        const startDirection = normalize(path.points[1] - path.points[0]);
        const startFrame = evMateConnector(context, { "mateConnector" : definition.from });
        const startAcross = normalize(startFrame.xAxis - startDirection * dot(startFrame.xAxis, startDirection));
        const conductorPaths = size(spec.colors) == 1 ? [path.points] :
            pairConductorPaths(path, startAcross, flatKeys, conductorSpacing(spec), CONDUCTOR_PATH_STEP);
        for (var i, conductorColor in spec.colors)
        {
            const conductorId = id + ("conductor" ~ i);
            var pathEdges = qCreatedBy(id + "path", EntityType.EDGE);
            var startTangent = startDirection;
            if (size(spec.colors) == 2)
            {
                opFitSpline(context, conductorId + "spline", { "points" : conductorPaths[i] });
                pathEdges = qCreatedBy(conductorId + "spline", EntityType.EDGE);
                startTangent = normalize(conductorPaths[i][1] - conductorPaths[i][0]);
            }
            const sketch = newSketchOnPlane(context, conductorId + "sketch", { "sketchPlane" : plane(conductorPaths[i][0], startTangent) });
            skCircle(sketch, "conductor", { "center" : vector(0, 0) * meter, "radius" : spec.conductorDiameter / 2 });
            skSolve(sketch);
            opSweep(context, conductorId + "sweep", { "profiles" : qSketchRegion(conductorId + "sketch"), "path" : pathEdges });
            setProperty(context, {
                        "entities" : qCreatedBy(conductorId + "sweep", EntityType.FACE),
                        "propertyType" : PropertyType.APPEARANCE,
                        "value" : conductorColor
                    });
        }
        const conductors = qCreatedBy(id + "conductor0", EntityType.BODY)->qBodyType(BodyType.SOLID);
        if (size(spec.colors) == 2)
        {
            opBoolean(context, id + "union", {
                        "tools" : qUnion([conductors, qCreatedBy(id + "conductor1", EntityType.BODY)->qBodyType(BodyType.SOLID)]),
                        "operationType" : BooleanOperationType.UNION
                    });
        }

        // 4. Its name, lengths, mass, and the mounts it's through
        const length = path.length + from.extraLength + to.extraLength;
        const record = {
                "name" : spec.name ~ ": " ~ from.name ~ " to " ~ to.name,
                "wireType" : definition.wireType,
                "gauge" : spec.gauge ?? "",
                "from" : from.name,
                "to" : to.name,
                "length" : length,
                "cutLength" : cutLength(length, from.deviceLead, to.deviceLead),
                "mass" : spec.linearDensity * length
            } as WireRecord;
        setProperty(context, { "entities" : conductors, "propertyType" : PropertyType.NAME, "value" : record.name });
        setProperty(context, { "entities" : conductors, "propertyType" : PropertyType.APPEARANCE, "value" : spec.colors[0] });
        setProperty(context, {
                    "entities" : conductors,
                    "propertyType" : PropertyType.DESCRIPTION,
                    "value" : "Length " ~ lengthText(record.length) ~ ", cut " ~ lengthText(record.cutLength)
                });
        setProperty(context, { "entities" : conductors, "propertyType" : PropertyType.MASS_OVERRIDE, "value" : record.mass });
        setAttribute(context, { "entities" : conductors, "name" : WIRE_ATTRIBUTE, "attribute" : record });
        for (var i, item in definition.mounts)
        {
            setAttribute(context, { "entities" : item.mount, "name" : MOUNTED_WIRES_ATTRIBUTE, "attribute" : mountedWires[i] });
        }
        reportFeatureInfo(context, id, "Wire length " ~ lengthText(record.length) ~ ", cut length " ~ lengthText(record.cutLength) ~ ".");

        cleanup(context, id + "delete", qUnion([
                        qCreatedBy(id + "path", EntityType.BODY),
                        qCreatedBy(id + "conductor0" + "spline", EntityType.BODY),
                        qCreatedBy(id + "conductor1" + "spline", EntityType.BODY),
                        qCreatedBy(id, EntityType.BODY)->qSketchFilter(SketchObject.YES)
                    ]));
    });

/**
 * A length in inches and millimeters, as parts and info show it.
 */
export function lengthText(length is ValueWithUnits) returns string
{
    return toString(roundToPrecision(length / inch, 2)) ~ " in. (" ~ toString(round(length / millimeter)) ~ " mm)";
}

/**
 * One end of the wire: the selected mate connector, with its port's lead, extra length and device lead if it's a
 * device's port.
 */
function wireEndOf(context is Context, definition is map, parameter is string) returns map
{
    const selection = definition[parameter];
    if (isQueryEmpty(context, selection))
    {
        throw regenError("Select a port to route from and to.", [parameter]);
    }
    const frame = evMateConnector(context, { "mateConnector" : selection });
    const wiringPort = getAttribute(context, { "entity" : selection, "name" : PORT_ATTRIBUTE });
    if (wiringPort != undefined && wiringPort.wireType != definition.wireType)
    {
        throw regenError("Wire type doesn't match the highlighted port.", [parameter, "wireType"], selection);
    }
    return {
            "end" : { "position" : frame.origin, "direction" : frame.zAxis, "leadLength" : wiringPort == undefined ? definition.leadLength : wiringPort.leadLength } as WireEnd,
            "extraLength" : wiringPort == undefined ? 0 * meter : wiringPort.extraLength,
            "deviceLead" : wiringPort == undefined ? 0 * meter : wiringPort.deviceLead,
            "name" : wiringPort == undefined ? "mate connector" : wiringPort.device ~ " " ~ wiringPort.port
        };
}

/**
 * Sets Wire type from the port picked as From or To.
 */
export function robotWireEditLogic(context is Context, id is Id, oldDefinition is map, definition is map, isCreating is boolean) returns map
{
    for (var parameter in ["from", "to"])
    {
        if (oldDefinition == {} || oldDefinition[parameter] != definition[parameter])
        {
            // Editing logic mustn't throw while the dialog is filled in
            const wiringPort = try silent(getAttribute(context, { "entity" : definition[parameter], "name" : PORT_ATTRIBUTE }));
            if (wiringPort != undefined)
            {
                definition.wireType = wiringPort.wireType;
            }
        }
    }
    return definition;
}
