FeatureScript 2960;
import(path : "onshape/std/common.fs", version : "2960.0");

import(path : "core/coreUtils.fs", version : "");
import(path : "core/stdHole.fs", version : "");
import(path : "core/location.fs", version : "");
import(path : "core/robotFeature.fs", version : "");
// Exports MateConnectorAxisType, a parameter type
export import(path : "core/mounting.fs", version : "");
// Exports Fit, a parameter type
export import(path : "core/fit.fs", version : "");
// Exports ElectronicsDevice, a parameter type
export import(path : "wiring/electronicsDevices.fs", version : "");

const CONNECTOR_SPACING_BOUNDS = { (meter) : [1e-5, 0.0254, 500], (inch) : 1, (millimeter) : 25 } as LengthBoundSpec;
const PASS_THROUGH_BOUNDS = { (meter) : [1e-5, 0.01905, 500], (inch) : 0.75, (millimeter) : 20 } as LengthBoundSpec;
const LEAD_LENGTH_BOUNDS = { (meter) : [0, 0.0254, 500], (inch) : 1, (millimeter) : 25 } as LengthBoundSpec;
const EXTRA_LENGTH_BOUNDS = { (meter) : [0, 0.0127, 500], (inch) : 0.5, (millimeter) : 12 } as LengthBoundSpec;

export enum DeviceSource
{
    annotation { "Name" : "List" }
    LIST,
    annotation { "Name" : "Part Studio" }
    PART_STUDIO
}

predicate isFromPartStudio(definition is map)
{
    definition.deviceSource == DeviceSource.PART_STUDIO;
}

predicate isBulkhead(definition is map)
{
    definition.deviceSource == DeviceSource.LIST;
    definition.device == ElectronicsDevice.BULKHEAD;
}

/**
 * Places an electronics device at a sketch point: cuts its mounting holes into the part, and adds a mate connector for
 * the device and one for each of its ports, which Robot wire routes between.
 */
annotation { "Feature Type Name" : "Robot electronics",
        "Feature Type Description" : "Cut an electronics device's mounting holes, and add mate connectors for it and its ports." ~ CREDIT,
        "Editing Logic Function" : "robotElectronicsEditLogic",
        "Manipulator Change Function" : "angleOffsetManipulatorChange",
        "Icon" : RobotIcon::BLOB_DATA
    }
export const robotElectronics = defineFeature(function(context is Context, id is Id, definition is map)
    precondition
    {
        annotation { "Name" : "Device from", "UIHint" : ["HORIZONTAL_ENUM", "REMEMBER_PREVIOUS_VALUE"] }
        definition.deviceSource is DeviceSource;

        if (isFromPartStudio(definition))
        {
            annotation { "Name" : "Device Part Studio", "Filter" : PartStudioItemType.ENTIRE_PART_STUDIO, "MaxNumberOfPicks" : 1,
                        "UIHint" : ["REMEMBER_PREVIOUS_VALUE"] }
            definition.devicePartStudio is PartStudioData;

            annotation { "Name" : "Include device model" }
            definition.includeModel is boolean;
        }
        else
        {
            annotation { "Name" : "Device", "UIHint" : ["REMEMBER_PREVIOUS_VALUE"] }
            definition.device is ElectronicsDevice;
        }

        annotation { "Name" : "Label" }
        definition.label is string;

        if (isBulkhead(definition))
        {
            annotation { "Group Name" : "Bulkhead", "Collapsed By Default" : false }
            {
                annotation { "Name" : "Connectors", "Item name" : "connector", "Item label template" : "#name" }
                definition.connectors is array;
                for (var connector in definition.connectors)
                {
                    annotation { "Name" : "Name" }
                    connector.name is string;

                    annotation { "Name" : "Wire type" }
                    connector.wireType is WireType;
                }

                annotation { "Name" : "Spacing", "UIHint" : ["REMEMBER_PREVIOUS_VALUE"] }
                isLength(definition.connectorSpacing, CONNECTOR_SPACING_BOUNDS);

                annotation { "Name" : "Hole diameter", "UIHint" : ["REMEMBER_PREVIOUS_VALUE"] }
                isLength(definition.passThroughDiameter, PASS_THROUGH_BOUNDS);

                annotation { "Name" : "Lead length", "UIHint" : ["REMEMBER_PREVIOUS_VALUE"] }
                isLength(definition.bulkheadLeadLength, LEAD_LENGTH_BOUNDS);

                annotation { "Name" : "Extra length", "UIHint" : ["REMEMBER_PREVIOUS_VALUE"] }
                isLength(definition.bulkheadExtraLength, EXTRA_LENGTH_BOUNDS);
            }
        }

        annotation { "Group Name" : "Position", "Collapsed By Default" : false }
        {
            locationPredicate(definition, "device");

            axisOrientationPredicate(definition);

            angleReferencePredicate(definition);

            angleOffsetPredicate(definition);
        }

        annotation { "Group Name" : "Holes", "Collapsed By Default" : false }
        {
            fitPredicate(definition);

            holeMergeScopePredicate(definition);
        }
    }
    {
        if (isBulkhead(definition) && definition.connectors == [])
        {
            throw regenError("Add connectors to the bulkhead.", ["connectors"]);
        }
        const defined = isFromPartStudio(definition) ? readDeviceDefinition(context, id + "definition", definition.devicePartStudio) : undefined;

        var plane = getLocationPlane(context, definition);
        plane = applyAngleReference(context, definition, plane);
        plane = applyAxisOrientation(definition, plane);
        const hasScope = !isQueryEmpty(context, definition.scope);
        const depth = hasScope ? scopeDepth(context, definition, plane) : 0 * meter;
        const device = defined != undefined ? defined.spec :
            isBulkhead(definition) ? bulkheadSpec(definition.connectors, definition.connectorSpacing, definition.passThroughDiameter,
                    definition.bulkheadLeadLength, definition.bulkheadExtraLength, depth) : deviceSpec(definition.device);
        addAngleOffsetManipulator(context, id, definition, plane, 1.5 * deviceReach(device));
        plane = applyAngleOffset(definition, plane);
        const frame = coordSystem(plane);

        var owner;
        if (hasScope)
        {
            cutDeviceHoles(context, id + "cut", definition, device, plane, depth);
            owner = nearestPartBehind(context, definition.scope, plane);
        }

        const deviceName = definition.label == "" ? device.name : device.name ~ " (" ~ definition.label ~ ")";
        opMateConnector(context, id + "device", connectorDefinition(frame, owner));
        setProperty(context, { "entities" : qCreatedBy(id + "device", EntityType.BODY), "propertyType" : PropertyType.NAME, "value" : deviceName });

        for (var i, devicePort in device.ports)
        {
            const portId = id + ("port" ~ i);
            opMateConnector(context, portId, connectorDefinition(portFrame(frame, devicePort), owner));
            const connector = qCreatedBy(portId, EntityType.BODY);
            setProperty(context, { "entities" : connector, "propertyType" : PropertyType.NAME, "value" : deviceName ~ " " ~ devicePort.name });
            setAttribute(context, {
                        "entities" : connector,
                        "name" : PORT_ATTRIBUTE,
                        "attribute" : {
                                "device" : deviceName,
                                "port" : devicePort.name,
                                "wireType" : devicePort.wireType,
                                "leadLength" : devicePort.leadLength,
                                "extraLength" : devicePort.extraLength,
                                "deviceLead" : devicePort.deviceLead
                            } as WiringPort
                    });
        }

        if (defined != undefined && definition.includeModel)
        {
            placeDeviceModel(context, id + "model", definition.devicePartStudio, toWorld(frame) * fromWorld(defined.frame));
        }

        cleanup(context, id + "delete", qCreatedBy(id, EntityType.BODY)->qSketchFilter(SketchObject.YES));
    });

/**
 * The device a Part Studio defines with Robot device definition: its definition's mate connector, brought in to read,
 * then deleted.
 */
function readDeviceDefinition(context is Context, id is Id, partStudio is PartStudioData) returns DeviceDefinition
{
    if (partStudio.buildFunction == undefined)
    {
        throw regenError("Select a device Part Studio.", ["devicePartStudio"]);
    }
    var marker = partStudio;
    marker.partQuery = qHasAttribute(DEVICE_DEFINITION_ATTRIBUTE)->qBodyType(BodyType.MATE_CONNECTOR);
    const instantiator = newInstantiator(id);
    addInstance(instantiator, marker);
    instantiate(context, instantiator);
    const markers = qCreatedBy(id, EntityType.BODY)->qHasAttribute(DEVICE_DEFINITION_ATTRIBUTE);
    const found = evaluateQuery(context, markers);
    if (size(found) != 1)
    {
        cleanup(context, id + "delete", qCreatedBy(id, EntityType.BODY));
        throw regenError(found == [] ? "Device Part Studio has no Robot device definition." :
                "Device Part Studio has more than one Robot device definition.", ["devicePartStudio"]);
    }
    const defined = getAttribute(context, { "entity" : found[0], "name" : DEVICE_DEFINITION_ATTRIBUTE }) as DeviceDefinition;
    opDeleteBodies(context, id + "delete", { "entities" : qCreatedBy(id, EntityType.BODY) });
    return defined;
}

/**
 * The device's solid parts, from its Part Studio, moved by `transform` from where they're defined to where it's placed.
 */
function placeDeviceModel(context is Context, id is Id, partStudio is PartStudioData, transform is Transform)
{
    var model = partStudio;
    model.partQuery = partStudio.partQuery->qBodyType(BodyType.SOLID);
    const instantiator = newInstantiator(id);
    addInstance(instantiator, model, { "transform" : transform });
    instantiate(context, instantiator);
}

/**
 * Of the merge scope's parts, the one reaching nearest the plane from behind: the part the device sits on.
 */
function nearestPartBehind(context is Context, scope is Query, plane is Plane) returns Query
{
    var nearest;
    var reach;
    for (var part in evaluateQuery(context, scope))
    {
        const top = evBox3d(context, { "topology" : part, "cSys" : coordSystem(plane), "tight" : true }).maxCorner[2];
        if (reach == undefined || top > reach)
        {
            nearest = part;
            reach = top;
        }
    }
    return nearest;
}

/**
 * How far the device's holes and ports reach from its center, across its face.
 */
export function deviceReach(device is DeviceSpec) returns ValueWithUnits
{
    var reach = (device.pilotDiameter ?? 0 * meter) / 2;
    for (var hole in device.holes)
    {
        reach = max(reach, norm(hole));
    }
    for (var passThrough in device.passThroughs ?? [])
    {
        reach = max(reach, norm(passThrough.position) + passThrough.diameter / 2);
    }
    for (var devicePort in device.ports)
    {
        reach = max(reach, norm(vector(devicePort.position[0], devicePort.position[1])));
    }
    return reach;
}

/**
 * A port's mate connector, in the world: at the port, its z axis the way the wire leaves.
 */
export function portFrame(deviceFrame is CoordSystem, devicePort is DevicePort) returns CoordSystem
{
    const origin = toWorld(deviceFrame, devicePort.position);
    const zAxis = toWorld(deviceFrame).linear * devicePort.direction;
    // Any x perpendicular to the wire: the device's z, unless the wire leaves along it
    const reference = parallelVectors(zAxis, deviceFrame.zAxis) ? deviceFrame.xAxis : deviceFrame.zAxis;
    return coordSystem(origin, normalize(reference - zAxis * dot(reference, zAxis)), zAxis);
}

/**
 * How far the merge scope goes behind the plane: the depth to cut, and a bulkhead's thickness.
 */
function scopeDepth(context is Context, definition is map, plane is Plane) returns ValueWithUnits
{
    const depth = -evBox3d(context, { "topology" : definition.scope, "cSys" : coordSystem(plane), "tight" : false }).minCorner[2];
    if (!tolerantGreaterThan(depth, 0 * meter))
    {
        throw regenError("The parts to cut aren't behind the sketch point. Flip the primary axis.", ["oppositeDirection", "scope"], definition.scope);
    }
    return depth;
}

/**
 * Cuts the device's holes through the merge scope's parts behind `plane`.
 */
function cutDeviceHoles(context is Context, id is Id, definition is map, device is DeviceSpec, plane is Plane, depth is ValueWithUnits)
{
    const sketch = newSketchOnPlane(context, id + "sketch", { "sketchPlane" : plane });
    if (device.pilotDiameter != undefined)
    {
        skCircle(sketch, "pilot", { "center" : vector(0, 0) * meter, "radius" : device.pilotDiameter / 2 });
    }
    for (var i, passThrough in device.passThroughs ?? [])
    {
        skCircle(sketch, "passThrough" ~ i, { "center" : passThrough.position, "radius" : passThrough.diameter / 2 });
    }
    const screwDiameter = fastenerHoleDiameter(definition, device.screw);
    for (var i, hole in device.holes)
    {
        skCircle(sketch, "hole" ~ i, { "center" : hole, "radius" : screwDiameter / 2 });
    }
    skSolve(sketch);

    opExtrude(context, id + "extrude", {
                "entities" : qSketchRegion(id + "sketch"),
                "direction" : -plane.normal,
                "endBound" : BoundingType.BLIND,
                "endDepth" : depth
            });
    try
    {
        opBoolean(context, id + "boolean", {
                    "tools" : qCreatedBy(id + "extrude", EntityType.BODY),
                    "targets" : definition.scope,
                    "operationType" : BooleanOperationType.SUBTRACTION
                });
    }
    catch
    {
        // A failed boolean changes nothing, so the holes are still there to show
        throw regenError("Failed to cut the mounting holes.", ["scope"], qCreatedBy(id + "extrude", EntityType.BODY));
    }
}

export function robotElectronicsEditLogic(context is Context, id is Id, oldDefinition is map, definition is map,
    specifiedParameters is map, hiddenBodies is Query) returns map
{
    return mountingEditLogic(context, id, oldDefinition, definition, specifiedParameters, hiddenBodies);
}
