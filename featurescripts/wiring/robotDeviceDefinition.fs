FeatureScript 2960;
import(path : "onshape/std/common.fs", version : "2960.0");

import(path : "core/robotFeature.fs", version : "");
// Exports WireType, a parameter type
export import(path : "wiring/electronicsDevices.fs", version : "");

export enum DeviceScrew
{
    annotation { "Name" : "#4" }
    NO_4,
    annotation { "Name" : "#6" }
    NO_6,
    annotation { "Name" : "#8" }
    NO_8,
    annotation { "Name" : "#10" }
    NO_10,
    annotation { "Name" : "1/4" }
    QUARTER,
    annotation { "Name" : "M3" }
    M3,
    annotation { "Name" : "M4" }
    M4,
    annotation { "Name" : "M5" }
    M5
}

/**
 * Each screw as std's hole tables name it.
 */
export const DEVICE_SCREWS = {
        DeviceScrew.NO_4 : "#4",
        DeviceScrew.NO_6 : "#6",
        DeviceScrew.NO_8 : "#8",
        DeviceScrew.NO_10 : "#10",
        DeviceScrew.QUARTER : "1/4",
        DeviceScrew.M3 : "M3",
        DeviceScrew.M4 : "M4",
        DeviceScrew.M5 : "M5"
    };

const TIE_DOWN_BOUNDS = { (meter) : [0, 0.0254, 500], (inch) : 1, (millimeter) : 25 } as LengthBoundSpec;
const EXTRA_LENGTH_BOUNDS = { (meter) : [0, 0.0127, 500], (inch) : 0.5, (millimeter) : 12 } as LengthBoundSpec;
const DEVICE_LEAD_BOUNDS = { (meter) : [0, 0, 500], (inch) : 0, (millimeter) : 0 } as LengthBoundSpec;

/**
 * Defines an electronics device on its own model, for Robot electronics to place: its mounting face, mounting holes,
 * and ports, each with its wire type, tie-down distance, extra length and lead.
 */
annotation { "Feature Type Name" : "Robot device definition",
        "Feature Type Description" : "Define an electronics device on its model: its mounting holes and ports, for Robot electronics to place." ~ CREDIT,
        "Icon" : RobotIcon::BLOB_DATA
    }
export const robotDeviceDefinition = defineFeature(function(context is Context, id is Id, definition is map)
    precondition
    {
        annotation { "Name" : "Name" }
        definition.deviceName is string;

        annotation { "Name" : "Mounting face", "Filter" : BodyType.MATE_CONNECTOR, "MaxNumberOfPicks" : 1,
                    "Description" : "Mate connector at the center of the face against the part, its z axis out of the device." }
        definition.mountingFace is Query;

        annotation { "Group Name" : "Mounting holes", "Collapsed By Default" : false }
        {
            annotation { "Name" : "Holes", "Filter" : GeometryType.CIRCLE || (EntityType.VERTEX && SketchObject.YES) }
            definition.holes is Query;

            annotation { "Name" : "Screw", "UIHint" : ["REMEMBER_PREVIOUS_VALUE", "SHOW_LABEL"] }
            definition.screw is DeviceScrew;

            annotation { "Name" : "Center hole", "Filter" : GeometryType.CIRCLE, "MaxNumberOfPicks" : 1 }
            definition.centerHole is Query;
        }

        annotation { "Name" : "Ports", "Item name" : "port", "Item label template" : "#name" }
        definition.ports is array;
        for (var item in definition.ports)
        {
            annotation { "Name" : "Name" }
            item.name is string;

            annotation { "Name" : "Mate connector", "Filter" : BodyType.MATE_CONNECTOR, "MaxNumberOfPicks" : 1,
                        "Description" : "At the connector, its z axis the way the wire leaves." }
            item.connector is Query;

            annotation { "Name" : "Wire type" }
            item.wireType is WireType;

            annotation { "Name" : "Tie-down distance", "Description" : "How far the wire runs straight out of the connector to its first tie-down." }
            isLength(item.leadLength, TIE_DOWN_BOUNDS);

            annotation { "Name" : "Extra length", "Description" : "Wire to add for the crimp or connector." }
            isLength(item.extraLength, EXTRA_LENGTH_BOUNDS);

            annotation { "Name" : "Device lead", "Description" : "How much of the wire comes with the device, which isn't cut." }
            isLength(item.deviceLead, DEVICE_LEAD_BOUNDS);

            annotation { "Name" : "Red or yellow end", "Filter" : (EntityType.VERTEX && SketchObject.YES) || BodyType.MATE_CONNECTOR, "MaxNumberOfPicks" : 1,
                        "Description" : "Where a pair's first conductor ends, if apart from the second." }
            item.firstEnd is Query;

            annotation { "Name" : "Black or green end", "Filter" : (EntityType.VERTEX && SketchObject.YES) || BodyType.MATE_CONNECTOR, "MaxNumberOfPicks" : 1,
                        "Description" : "Where the second conductor ends." }
            item.secondEnd is Query;

            annotation { "Name" : "Built-in ties", "Filter" : BodyType.MATE_CONNECTOR,
                        "Description" : "Where the device holds the wire, like a strain relief: x along the wire, z the side it lies flat on." }
            item.ties is Query;
        }
    }
    {
        if (definition.deviceName == "")
        {
            throw regenError("Enter a name for the device.", ["deviceName"]);
        }
        if (isQueryEmpty(context, definition.mountingFace))
        {
            throw regenError("Select a mate connector on the mounting face.", ["mountingFace"]);
        }
        const mountingFace = evMateConnector(context, { "mateConnector" : definition.mountingFace });

        const holes = evaluateQuery(context, definition.holes);
        const holeCenters = mapArray(holes, hole => holeCenter(context, hole));
        const off = holesOffFace(mountingFace, holeCenters);
        if (off != [])
        {
            throw regenError("Highlighted holes aren't on the mounting face.", ["holes"], qUnion(mapArray(off, i => holes[i])));
        }
        const pilotDiameter = isQueryEmpty(context, definition.centerHole) ? undefined :
            2 * evCurveDefinition(context, { "edge" : definition.centerHole }).radius;

        var ports = [];
        for (var i, item in definition.ports)
        {
            if (item.name == "")
            {
                throw regenError("Enter a name for each port.", ["ports[" ~ i ~ "].name"]);
            }
            if (isQueryEmpty(context, item.connector))
            {
                throw regenError("Select a mate connector for each port.", ["ports[" ~ i ~ "].connector"]);
            }
            const frame = evMateConnector(context, { "mateConnector" : item.connector });
            var port = mergeMaps(item, { "frame" : frame });
            const hasFirst = !isQueryEmpty(context, item.firstEnd);
            if (hasFirst != !isQueryEmpty(context, item.secondEnd))
            {
                throw regenError("Select both conductors' ends, or neither.", [hasFirst ? "ports[" ~ i ~ "].secondEnd" : "ports[" ~ i ~ "].firstEnd"]);
            }
            if (hasFirst)
            {
                port.terminals = [pointOf(context, item.firstEnd), pointOf(context, item.secondEnd)];
                for (var terminal in port.terminals)
                {
                    if (!tolerantEquals(terminal, frame.origin))
                    {
                        addDebugLine(context, terminal, frame.origin, DebugColor.CYAN);
                    }
                }
            }
            // In order out from the port
            port.ties = sort(mapArray(evaluateQuery(context, item.ties), tie => evMateConnector(context, { "mateConnector" : tie })),
                function(a, b)
                {
                    return norm(a.origin - frame.origin) - norm(b.origin - frame.origin);
                });
            for (var tie in port.ties)
            {
                addDebugLine(context, tie.origin - tie.xAxis * 0.25 * inch, tie.origin + tie.xAxis * 0.25 * inch, DebugColor.CYAN);
            }
            ports = append(ports, port);
            // Where the wire is first tied down
            if (tolerantGreaterThan(item.leadLength, 0 * meter))
            {
                addDebugLine(context, frame.origin, frame.origin + frame.zAxis * item.leadLength, DebugColor.CYAN);
            }
            addDebugPoint(context, frame.origin + frame.zAxis * item.leadLength, DebugColor.CYAN);
        }

        const spec = definedDeviceSpec(definition.deviceName, DEVICE_SCREWS[definition.screw], mountingFace, holeCenters, pilotDiameter, ports);
        opMateConnector(context, id + "definition", { "coordSystem" : mountingFace });
        const marker = qCreatedBy(id + "definition", EntityType.BODY);
        setProperty(context, { "entities" : marker, "propertyType" : PropertyType.NAME, "value" : definition.deviceName ~ " definition" });
        setAttribute(context, {
                    "entities" : marker,
                    "name" : DEVICE_DEFINITION_ATTRIBUTE,
                    "attribute" : { "spec" : spec, "frame" : deviceFrame(mountingFace) } as DeviceDefinition
                });
    });

/**
 * A sketch point's or mate connector's position.
 */
function pointOf(context is Context, selection is Query) returns Vector
{
    if (!isQueryEmpty(context, selection->qBodyType(BodyType.MATE_CONNECTOR)))
    {
        return evMateConnector(context, { "mateConnector" : selection }).origin;
    }
    return evVertexPoint(context, { "vertex" : selection });
}

/**
 * A hole's center: a circle's, or a sketch point.
 */
function holeCenter(context is Context, hole is Query) returns Vector
{
    if (!isQueryEmpty(context, hole->qEntityFilter(EntityType.VERTEX)))
    {
        return evVertexPoint(context, { "vertex" : hole });
    }
    return evCurveDefinition(context, { "edge" : hole }).coordSystem.origin;
}
