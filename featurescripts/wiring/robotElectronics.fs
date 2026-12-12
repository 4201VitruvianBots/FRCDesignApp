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
        annotation { "Name" : "Device", "UIHint" : ["REMEMBER_PREVIOUS_VALUE"] }
        definition.device is ElectronicsDevice;

        annotation { "Name" : "Label" }
        definition.label is string;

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
        const device = deviceSpec(definition.device);

        var plane = getLocationPlane(context, definition);
        plane = applyAngleReference(context, definition, plane);
        plane = applyAxisOrientation(definition, plane);
        addAngleOffsetManipulator(context, id, definition, plane, 1.5 * deviceReach(device));
        plane = applyAngleOffset(definition, plane);
        const frame = coordSystem(plane);

        var owner;
        if (!isQueryEmpty(context, definition.scope))
        {
            cutDeviceHoles(context, id + "cut", definition, device, plane);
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
                                "extraLength" : devicePort.extraLength
                            } as WiringPort
                    });
        }

        cleanup(context, id + "delete", qCreatedBy(id, EntityType.BODY)->qSketchFilter(SketchObject.YES));
    });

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
 * Cuts the device's holes through the merge scope's parts behind `plane`.
 */
function cutDeviceHoles(context is Context, id is Id, definition is map, device is DeviceSpec, plane is Plane)
{
    const bounds = evBox3d(context, { "topology" : definition.scope, "cSys" : coordSystem(plane), "tight" : false });
    const depth = -bounds.minCorner[2];
    if (!tolerantGreaterThan(depth, 0 * meter))
    {
        throw regenError("The parts to cut aren't behind the sketch point. Flip the primary axis.", ["oppositeDirection", "scope"], definition.scope);
    }

    const sketch = newSketchOnPlane(context, id + "sketch", { "sketchPlane" : plane });
    if (device.pilotDiameter != undefined)
    {
        skCircle(sketch, "pilot", { "center" : vector(0, 0) * meter, "radius" : device.pilotDiameter / 2 });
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
