FeatureScript 2960;
import(path : "onshape/std/common.fs", version : "2960.0");

import(path : "core/coreUtils.fs", version : "");
import(path : "core/robotFeature.fs", version : "");
import(path : "core/motorRecord.fs", version : "");
// Exports WireType, a parameter type
export import(path : "wiring/electronicsDevices.fs", version : "");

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
 * Routes a wire between two devices' ports (or any mate connectors), through wire mounts, bent no tighter than its
 * minimum bend radius, as one part. A device picked whole gives its closest free port of the wire's type.
 */
annotation { "Feature Type Name" : "Robot wire",
        "Feature Type Description" : "Route a wire between two devices' ports, through wire mounts." ~ CREDIT,
        "Editing Logic Function" : "robotWireEditLogic",
        "Icon" : RobotIcon::BLOB_DATA
    }
export const robotWire = defineFeature(function(context is Context, id is Id, definition is map)
    precondition
    {
        annotation { "Name" : "From", "Filter" : (EntityType.BODY && (BodyType.SOLID || BodyType.POINT)) || BodyType.MATE_CONNECTOR, "MaxNumberOfPicks" : 1, "UIHint" : UIHint.INITIAL_FOCUS,
                    "Description" : "A device, a motor, a port's point, or a mate connector." }
        definition.from is Query;

        annotation { "Name" : "To", "Filter" : (EntityType.BODY && (BodyType.SOLID || BodyType.POINT)) || BodyType.MATE_CONNECTOR, "MaxNumberOfPicks" : 1,
                    "Description" : "A device, a motor, a port's point, or a mate connector." }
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
            annotation { "Name" : "Mount", "Filter" : (EntityType.BODY && BodyType.SOLID) || BodyType.MATE_CONNECTOR, "MaxNumberOfPicks" : 1,
                        "Description" : "A zip tie, or its mount's mate connector." }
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

        const ends = closestEnds(endsOf(context, definition, "from"), endsOf(context, definition, "to"));
        if (ends == undefined)
        {
            throw regenError("From and To are the same port.", ["from", "to"]);
        }
        const from = wireEndOf(definition, ends.from);
        const to = wireEndOf(definition, ends.to);

        // 1. Where the wire lies at each mount: on the part, beside the wires already through it
        var waypoints = [];
        var mountedWires = [];
        var flatKeys = [];
        var mounts = [];
        for (var i, item in definition.mounts)
        {
            const mount = mountOf(context, item.mount, "mounts[" ~ i ~ "].mount");
            mounts = append(mounts, mount);
            const frame = evMateConnector(context, { "mateConnector" : mount });
            const mounted = getAttribute(context, { "entity" : mount, "name" : MOUNTED_WIRES_ATTRIBUTE }) ?? [];
            const offset = nextMountOffset(mounted, width);
            const across = cross(frame.zAxis, frame.xAxis);
            const position = frame.origin + frame.zAxis * spec.conductorDiameter / 2 + across * offset;
            waypoints = append(waypoints, { "position" : position, "run" : frame.xAxis } as WireWaypoint);
            flatKeys = append(flatKeys, { "position" : position, "across" : across } as FlatKey);
            mountedWires = append(mountedWires, append(mounted, { "wire" : toString(id), "offset" : offset, "width" : width, "height" : spec.conductorDiameter } as MountedWire));
        }

        // 2. The path
        const path = wirePath(from.end, waypoints, to.end, spec.bendRadius);
        if (path.error != undefined)
        {
            // The whole wire, bent where it fits, and only the bad corner or segment highlighted
            const bad = path.error.point != undefined ?
                [path.points[path.error.point - 1], path.points[path.error.point], path.points[path.error.point + 1]] :
                [path.points[path.error.segment], path.points[path.error.segment + 1]];
            const preview = bentPreview(path.points, spec.bendRadius);
            for (var i = 1; i < size(preview); i += 1)
            {
                if (!tolerantEquals(preview[i - 1], preview[i]))
                {
                    addDebugLine(context, preview[i - 1], preview[i], DebugColor.BLUE);
                }
            }
            opPolyline(context, id + "errorPath", { "points" : bad });
            setErrorEntities(context, id, { "entities" : qCreatedBy(id + "errorPath", EntityType.EDGE) });
            throw regenError(path.error.point != undefined ?
                    "Wire turns back on itself at the highlighted corner. Select mounts in order." :
                    "Minimum bend radius doesn't fit along the highlighted segment. Move its mounts apart.",
                ["mounts"]);
        }
        // 3. The conductors along it; a failure shows the path it was building on
        var splitLength = 0 * meter;
        const conductors = qCreatedBy(id, EntityType.BODY)->qBodyType(BodyType.SOLID);
        try
        {
            opPolyline(context, id + "path", { "points" : path.points, "bendRadii" : makeArray(size(path.points) - 2, spec.bendRadius) });

            // A pair's conductors each along its own path, lying flat at every mount
            const startDirection = normalize(path.points[1] - path.points[0]);
            // At the start the pair lies with its first conductor toward its terminal, if apart
            const startSide = ends.from.terminals == undefined ? ends.from.frame.xAxis : ends.from.terminals[0] - ends.from.terminals[1];
            const startAcross = normalize(startSide - startDirection * dot(startSide, startDirection));
            var conductorPaths = size(spec.colors) == 1 ? [path.points] :
                pairConductorPaths(path, startAcross, flatKeys, conductorSpacing(spec), CONDUCTOR_PATH_STEP);
            // Each conductor on to its own terminal
            if (size(spec.colors) == 2)
            {
                for (var end in [ends.from, ends.to])
                {
                    if (end.terminals == undefined)
                    {
                        continue;
                    }
                    const atStart = end == ends.from;
                    var longest = 0 * meter;
                    for (var i in [0, 1])
                    {
                        const points = conductorPaths[i];
                        longest = max(longest, norm(end.terminals[i] - (atStart ? points[0] : points[size(points) - 1])));
                        conductorPaths[i] = atStart ? concatenateArrays([[end.terminals[i]], points]) : append(points, end.terminals[i]);
                    }
                    splitLength += longest;
                }
            }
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
            // The wire's only solid: a pair's union may keep either conductor's identity
            if (size(spec.colors) == 2)
            {
                opBoolean(context, id + "union", { "tools" : conductors, "operationType" : BooleanOperationType.UNION });
            }
        }
        catch (error)
        {
            showPath(context, id, path.points);
            throw regenError("Failed to build the wire along the highlighted path: " ~ toString(error), ["from", "to"]);
        }

        // 4. Its name, lengths, mass, and the mounts it's through
        const length = path.length + splitLength + from.extraLength + to.extraLength;
        const record = {
                "name" : spec.name ~ ": " ~ from.name ~ " to " ~ to.name,
                "wireType" : definition.wireType,
                "gauge" : spec.gauge ?? "",
                "from" : from.name,
                "to" : to.name,
                "length" : length,
                "cutLength" : cutLength(length, from.deviceLead, to.deviceLead),
                "mass" : spec.linearDensity * length,
                "ports" : mapArray(filter([ends.from.port, ends.to.port], port => port != undefined), port => portKey(port))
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
        for (var i, mount in mounts)
        {
            setAttribute(context, { "entities" : mount, "name" : MOUNTED_WIRES_ATTRIBUTE, "attribute" : mountedWires[i] });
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
 * Where the wire can end at `parameter`'s pick: the port of a port's mate connector, a device's or motor's free ports
 * of the wire's type, or any other mate connector.
 */
function endsOf(context is Context, definition is map, parameter is string) returns array
{
    const selection = definition[parameter];
    if (isQueryEmpty(context, selection))
    {
        throw regenError("Select a device or port to route from and to.", [parameter]);
    }
    const port = getAttribute(context, { "entity" : selection, "name" : PORT_ATTRIBUTE });
    if (port != undefined)
    {
        if (port.port.wireType != definition.wireType)
        {
            throw regenError("Wire type doesn't match the highlighted port.", [parameter, "wireType"], selection);
        }
        return [asPortEnd(port)];
    }

    const deviceAttribute = getAttribute(context, { "entity" : selection, "name" : DEVICE_ATTRIBUTE });
    var device = deviceAttribute == undefined ? undefined : asWiringDevice(deviceAttribute);
    const motorAttribute = getAttribute(context, { "entity" : selection, "name" : MOTOR_ATTRIBUTE });
    const motor = motorAttribute == undefined ? undefined : motorAttribute as MotorRecord;
    if (device == undefined && motor != undefined)
    {
        device = motorDevice(motor);
        if (device == undefined)
        {
            throw regenError("The highlighted " ~ motor.motor ~ " has no wiring ports.", [parameter], selection);
        }
    }
    if (device != undefined)
    {
        const ends = freePorts(device, definition.wireType, usedPorts(context));
        if (ends == [])
        {
            throw regenError("The highlighted " ~ device.name ~ " has no free port for this wire type.", [parameter, "wireType"], selection);
        }
        return ends;
    }

    if (isQueryEmpty(context, selection->qBodyType(BodyType.MATE_CONNECTOR)))
    {
        throw regenError("The highlighted part or point isn't a device, motor or port.", [parameter], selection);
    }
    return [{ "frame" : evMateConnector(context, { "mateConnector" : selection }) } as PortEnd];
}

/**
 * Shows the wire's path, unbent, and any error points, highlighted as the feature's error.
 */
function showPath(context is Context, id is Id, points is array)
{
    var distinct = [points[0]];
    for (var point in points)
    {
        if (!tolerantEquals(point, distinct[size(distinct) - 1]))
        {
            distinct = append(distinct, point);
        }
    }
    if (size(distinct) > 1)
    {
        opPolyline(context, id + "errorPath", { "points" : distinct });
    }
    setErrorEntities(context, id, { "entities" : qUnion([qCreatedBy(id + "errorPath", EntityType.EDGE), qCreatedBy(id, EntityType.VERTEX)]) });
}

/**
 * A mount's mate connector, from it or its zip tie.
 */
function mountOf(context is Context, selection is Query, parameter is string) returns Query
{
    if (isQueryEmpty(context, selection))
    {
        throw regenError("Select a mount.", [parameter]);
    }
    const zipTie = getAttribute(context, { "entity" : selection, "name" : ZIP_TIE_ATTRIBUTE });
    if (zipTie != undefined)
    {
        for (var mount in evaluateQuery(context, qHasAttribute(MOUNT_ATTRIBUTE)->qBodyType(BodyType.MATE_CONNECTOR)))
        {
            if (getAttribute(context, { "entity" : mount, "name" : MOUNT_ATTRIBUTE }).key == zipTie.mount)
            {
                return mount;
            }
        }
    }
    if (isQueryEmpty(context, selection->qHasAttribute(MOUNT_ATTRIBUTE)))
    {
        throw regenError("Selected part is not a zip tie or wire mount.", [parameter], selection);
    }
    return selection;
}

/**
 * Every device port an earlier wire ends at, by `portKey`.
 */
function usedPorts(context is Context) returns array
{
    var used = [];
    for (var wire in evaluateQuery(context, qHasAttribute(WIRE_ATTRIBUTE)))
    {
        used = concatenateArrays([used, getAttribute(context, { "entity" : wire, "name" : WIRE_ATTRIBUTE }).ports]);
    }
    return used;
}

/**
 * One end of the wire, with its port's lead, extra length and device lead if it's a device's port.
 */
function wireEndOf(definition is map, end is PortEnd) returns map
{
    const port = end.port;
    return {
            "end" : { "position" : end.frame.origin, "direction" : end.frame.zAxis, "leadLength" : port == undefined ? definition.leadLength : port.leadLength } as WireEnd,
            "extraLength" : port == undefined ? 0 * meter : port.extraLength,
            "deviceLead" : port == undefined ? 0 * meter : port.deviceLead,
            "name" : port == undefined ? "mate connector" : port.device ~ " " ~ port.port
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
            const port = try silent(getAttribute(context, { "entity" : definition[parameter], "name" : PORT_ATTRIBUTE }));
            if (port != undefined)
            {
                definition.wireType = port.port.wireType;
            }
        }
    }
    return definition;
}
