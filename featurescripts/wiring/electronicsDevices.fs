FeatureScript 2960;
import(path : "onshape/std/common.fs", version : "2960.0");
export import(path : "wiring/wiring.fs", version : "");
import(path : "core/motorRecord.fs", version : "");
import(path : "core/fit.fs", version : "");
import(path : "electronics/limelightElectronics.fs", version : "");
import(path : "electronics/revElectronics.fs", version : "");
import(path : "electronics/sensorElectronics.fs", version : "");
// Team 4201's device library: each a Part Studio defined with Robot device definition, at a version of its document
PdpDevice::import(path : "7c62ccc72046d34b8c269680/a91fa0d3a625110dbb94a5e8/b3e9a3535c5ca78da1ee55d1", version : "9b7410349b6f2e082c214e8a");

/**
 * The devices Robot electronics places. To add one, add a value to `ElectronicsDevice` and its entry to
 * `ELECTRONICS_DEVICES` (see `robotElectronics.md`, "Adding a device").
 *
 * Coordinates are the device's own: the origin is the center of its mounting face, z points out of the part into the
 * device, and x is the device's right as it's placed.
 *
 * The PDH's, SystemCore's and Pigeon 2's holes and ports are measured from FRCDesign's models of them
 * (`electronics/`), which their models come from too. The Krakens' ports and every other device's numbers are
 * placeholders.
 */
export enum ElectronicsDevice
{
    annotation { "Name" : "Kraken X60" }
    KRAKEN_X60,
    annotation { "Name" : "Kraken X44" }
    KRAKEN_X44,
    annotation { "Name" : "SystemCore" }
    SYSTEMCORE,
    annotation { "Name" : "CANcoder" }
    CANCODER,
    annotation { "Name" : "Pigeon 2" }
    PIGEON_2,
    annotation { "Name" : "PDP 2.0" }
    PDP_2,
    annotation { "Name" : "REV PDH" }
    POWER_DISTRIBUTION_HUB,
    annotation { "Name" : "Limelight 4" }
    LIMELIGHT_4,
    annotation { "Name" : "Bulkhead" }
    BULKHEAD
}

/**
 * A device: where its mounting holes are, and its ports.
 *
 * @param value {{
 *      @field name {string} : What its ports and mate connectors are named with.
 *      @field holes {array} : Each mounting hole's center on the face, a 2D length vector.
 *      @field screw {string} : The holes' screw, as std's hole tables name it (`"#10"`, `"M3"`).
 *      @field pilotDiameter {ValueWithUnits} : @optional A hole at the center, for a pilot or boss.
 *      @field passThroughs {array} : @optional Holes for connectors to pass through the part: `{ "position", "diameter" }`.
 *      @field ports {array} : Its `DevicePort`s.
 * }}
 */
export type DeviceSpec typecheck canBeDeviceSpec;

export predicate canBeDeviceSpec(value)
{
    value is map;
    value.name is string;
    value.holes is array;
    for (var hole in value.holes)
    {
        is2dPoint(hole);
    }
    value.screw is string;
    value.pilotDiameter == undefined || isLength(value.pilotDiameter);
    if (value.passThroughs != undefined)
    {
        value.passThroughs is array;
        for (var passThrough in value.passThroughs)
        {
            is2dPoint(passThrough.position);
            isLength(passThrough.diameter);
        }
    }
    value.ports is array;
    for (var port in value.ports)
    {
        canBeDevicePort(port);
    }
}

/**
 * A device's connector.
 *
 * @param value {{
 *      @field name {string} : Like `"CAN"`, `"Power"`, or `"Channel 1"`.
 *      @field wireType {WireType}
 *      @field position {Vector} : Where the wire leaves the connector, a 3D length vector.
 *      @field direction {Vector} : Which way the wire leaves it, a unit vector.
 *      @field leadLength {ValueWithUnits} : How far the wire runs straight to its first tie-down.
 *      @field extraLength {ValueWithUnits} : Wire to add for the crimp or connector.
 *      @field deviceLead {ValueWithUnits} : How much of the wire is the device's own lead, which isn't cut.
 *      @field terminals {array} : @optional For a pair whose conductors end apart, like a PDP channel's + and -: where
 *          each conductor ends, the first (red, yellow) then the second (black, green), 3D length vectors. The pair
 *          runs together from `position` and splits to them.
 *      @field ties {array} : @optional Tie points built into the device, like a strain relief, that the wire always
 *          passes through, in order out from the port: each a `CoordSystem` at the wire's center, its x axis along the
 *          wire (either way) and its z axis the side a pair lies flat against.
 * }}
 */
export type DevicePort typecheck canBeDevicePort;

export predicate canBeDevicePort(value)
{
    value is map;
    value.name is string;
    value.wireType is WireType;
    is3dLengthVector(value.position);
    is3dDirection(value.direction);
    isLength(value.leadLength);
    isLength(value.extraLength);
    isLength(value.deviceLead);
    value.terminals == undefined || (value.terminals is array && size(value.terminals) == 2 && all(value.terminals, terminal => is3dLengthVector(terminal)));
    value.ties == undefined || (value.ties is array && all(value.ties, tie => tie is CoordSystem));
}

/**
 * `frame` moved by `transform`.
 */
export function transformFrame(transform is Transform, frame is CoordSystem) returns CoordSystem
{
    return coordSystem(transform * frame.origin, transform.linear * frame.xAxis, transform.linear * frame.zAxis);
}

function port(name is string, wireType is WireType, position is Vector, direction is Vector, leadLength is ValueWithUnits, extraLength is ValueWithUnits) returns DevicePort
{
    return port(name, wireType, position, direction, leadLength, extraLength, 0 * meter);
}

/**
 * A port on a device's own lead: `deviceLead` of the wire comes with the device.
 */
function port(name is string, wireType is WireType, position is Vector, direction is Vector, leadLength is ValueWithUnits, extraLength is ValueWithUnits,
    deviceLead is ValueWithUnits) returns DevicePort
{
    return {
            "name" : name,
            "wireType" : wireType,
            "position" : position,
            "direction" : normalize(direction),
            "leadLength" : leadLength,
            "extraLength" : extraLength,
            "deviceLead" : deviceLead
        } as DevicePort;
}

/**
 * A port whose pair splits to two terminals `spacing` apart, side by side across `direction` at `position`; the pair
 * runs together from `split` out along `direction`.
 */
function pairPort(name is string, wireType is WireType, position is Vector, direction is Vector, leadLength is ValueWithUnits,
    extraLength is ValueWithUnits, spacing is ValueWithUnits) returns DevicePort
{
    const split = 0.5 * inch;
    const out = normalize(direction);
    const side = parallelVectors(out, Z_DIRECTION) ? X_DIRECTION : normalize(cross(Z_DIRECTION, out));
    var result = port(name, wireType, position + out * split, out, leadLength, extraLength);
    result.terminals = [position + side * spacing / 2, position - side * spacing / 2];
    return result;
}

/**
 * A port whose pair ends at two terminals, the first (red, yellow) then the second (black, green), and runs together
 * from half an inch out along `direction` from between them.
 */
function terminalPort(name is string, wireType is WireType, terminals is array, direction is Vector, leadLength is ValueWithUnits,
    extraLength is ValueWithUnits) returns DevicePort
{
    const out = normalize(direction);
    var result = port(name, wireType, (terminals[0] + terminals[1]) / 2 + out * 0.5 * inch, out, leadLength, extraLength);
    result.terminals = terminals;
    return result;
}

/**
 * A Kraken X60's or X44's leads: ring terminals on its back (black, yellow, green, red from -x), leaving flat along it
 * past its edge at the bump (-y). Estimated from a photo of the motor.
 */
function krakenPorts() returns array
{
    const back = 78 * millimeter;
    var power = terminalPort("Power", WireType.POWER, [vector(14.8 * millimeter, -7.5 * millimeter, back), vector(-15 * millimeter, -8.5 * millimeter, back)],
        vector(0, -1, 0), 0 * inch, 1 * inch);
    power.deviceLead = 12 * inch;
    var can = terminalPort("CAN", WireType.CAN, [vector(-7.5 * millimeter, -13.6 * millimeter, back), vector(5.5 * millimeter, -13.6 * millimeter, back)],
        vector(0, -1, 0), 0 * inch, 1 * inch);
    can.deviceLead = 12 * inch;
    return [power, can];
}

/**
 * The PDH's channels, from its model (`buildPowerDistributionHub`): each a pair of lever terminals, + above -, its wire
 * leaving sideways. Seen from above with the battery terminals nearest: 0 to 9 run up the
 * right (+x) from the battery end, 10 to 19 back down the left, and the small 20 to 23 run down toward the CAN.
 */
function pdhChannels() returns array
{
    var channels = [];
    // Each side's levers: two blocks of ten, 7.5 mm apart, from REV's STEP file
    for (var side in [{ "x" : 45.1, "out" : 1, "offset" : 0, "first" : 0, "step" : 1 }, { "x" : -45.1, "out" : -1, "offset" : 0.7, "first" : 19, "step" : -1 }])
    {
        var channel = side.first;
        for (var blockStart in [-54.21, 23.79])
        {
            for (var pair = 0; pair < 5; pair += 1)
            {
                const negative = blockStart + side.offset + 3.55 + 15 * pair;
                const terminals = [vector(side.x, negative + 7.5, 22) * millimeter, vector(side.x, negative, 22) * millimeter];
                channels = append(channels, terminalPort("Channel " ~ channel, WireType.POWER, terminals, vector(side.out, 0, 0), 0.5 * inch, 0.5 * inch));
                channel += side.step;
            }
        }
    }
    for (var pair = 0; pair < 4; pair += 1)
    {
        const negative = -86.4 + 1.45 + 7 * pair;
        const terminals = [vector(-49.5, negative + 3.5, 18) * millimeter, vector(-49.5, negative, 18) * millimeter];
        channels = append(channels, terminalPort("Channel " ~ (23 - pair), WireType.POWER, terminals, vector(-1, 0, 0), 0.5 * inch, 0.5 * inch));
    }
    return channels;
}

/**
 * A device's model, built by FRCDesign's builder for it with its mounting holes through, as a Part Studio Robot
 * electronics can bring in.
 */
export function modelOf(device is ElectronicsDevice) returns function
{
    return function(configuration is map) returns Context
        {
            var context = newContextWithDefaults();
            const id = makeId("model");
            DEVICE_MODELS[device](context, id + "device");
            const spec = deviceSpec(device);
            const radius = fastenerHoleDiameter({ "fit" : Fit.FREE }, spec.screw) / 2;
            const bodies = qCreatedBy(id + "device", EntityType.BODY)->qBodyType(BodyType.SOLID);
            const bounds = evBox3d(context, { "topology" : bodies });
            for (var i, hole in spec.holes)
            {
                fCylinder(context, id + "hole" + unstableIdComponent(i), {
                            "topCenter" : vector(hole[0], hole[1], bounds.maxCorner[2] + 1 * millimeter),
                            "bottomCenter" : vector(hole[0], hole[1], -1 * millimeter),
                            "radius" : radius
                        });
            }
            opBoolean(context, id + "holes", {
                        "tools" : qCreatedBy(id + "hole", EntityType.BODY),
                        "targets" : bodies,
                        "operationType" : BooleanOperationType.SUBTRACTION
                    });
            return context;
        };
}

/**
 * Holes on a bolt circle, at angles counterclockwise from x.
 */
function boltCircle(diameter is ValueWithUnits, angles is array) returns array
{
    return mapArray(angles, angle => vector(cos(angle * degree), sin(angle * degree)) * diameter / 2);
}

/**
 * Four holes on the corners of a rectangle centered on the face.
 */
function rectangle(width is ValueWithUnits, height is ValueWithUnits) returns array
{
    return [vector(-width, -height) / 2, vector(width, -height) / 2, vector(width, height) / 2, vector(-width, height) / 2];
}

// Every 30°, but for the bump at 270° (Robot motor's KRAKEN_ANGLES, from WCP's drawing)
const KRAKEN_ANGLES = [0, 30, 60, 90, 120, 150, 180, 210, 240, 300, 330];

export const ELECTRONICS_DEVICES = {
        ElectronicsDevice.KRAKEN_X60 : {
                "name" : "Kraken X60",
                "holes" : boltCircle(2 * inch, KRAKEN_ANGLES),
                "screw" : "#10",
                "pilotDiameter" : 0.75 * inch,
                "ports" : krakenPorts()
            },
        ElectronicsDevice.KRAKEN_X44 : {
                "name" : "Kraken X44",
                "holes" : boltCircle(1.375 * inch, KRAKEN_ANGLES),
                "screw" : "#10",
                "pilotDiameter" : 0.75 * inch,
                "ports" : krakenPorts()
            },
        // From `buildSystemCore`: its connectors face up. It takes power on its 2x2 PWR/BRIDGE connector
        ElectronicsDevice.SYSTEMCORE : {
                "name" : "SystemCore",
                "holes" : rectangle(128 * millimeter, 64 * millimeter),
                "screw" : "#10",
                "ports" : concatenateArrays([
                        [port("Power", WireType.POWER, vector(-38.2, 26, 24) * millimeter, vector(0, 0, 1), 0.5 * inch, 0.5 * inch)],
                        mapArray(range(0, 4), i => port("CAN " ~ i, WireType.CAN, vector(-4.9 + 13.69 * i, 28.5, 24) * millimeter, vector(0, 0, 1), 0.5 * inch, 0.5 * inch)),
                        [port("Ethernet", WireType.ETHERNET, vector(58.7, 6.3, 28.6) * millimeter, vector(0, 0, 1), 0.5 * inch, 0 * inch)]
                    ])
            },
        ElectronicsDevice.CANCODER : {
                "name" : "CANcoder",
                "holes" : [vector(-0.5, 0) * inch, vector(0.5, 0) * inch],
                "screw" : "#4",
                "ports" : [
                    port("CAN", WireType.CAN, vector(0, -0.8, 0.3) * inch, vector(0, -1, 0), 1 * inch, 0.5 * inch)
                ]
            },
        // From `buildPigeon` and FRCDesign's table: its wires leave toward +y
        ElectronicsDevice.PIGEON_2 : {
                "name" : "Pigeon 2",
                "holes" : [vector(-14.478, 14.478) * millimeter, vector(14.478, -14.478) * millimeter],
                "screw" : "#4",
                "ports" : [
                    port("CAN", WireType.CAN, vector(0, 24.6, 4.5) * millimeter, vector(0, 1, 0), 0.5 * inch, 0.5 * inch)
                ]
            },
        ElectronicsDevice.PDP_2 : {
                "name" : "PDP 2.0",
                "holes" : rectangle(8 * inch, 4 * inch),
                "screw" : "#10",
                "ports" : [
                    pairPort("Battery", WireType.BATTERY, vector(-4.5, 0, 0.75) * inch, vector(-1, 0, 0), 2 * inch, 1 * inch, 1 * inch),
                    pairPort("CAN", WireType.CAN, vector(4.5, 0, 0.5) * inch, vector(1, 0, 0), 1 * inch, 0.5 * inch, 0.2 * inch),
                    pairPort("Channel 1", WireType.POWER, vector(-3, 2.5, 0.75) * inch, vector(0, 1, 0), 1.5 * inch, 0.5 * inch, 0.3 * inch),
                    pairPort("Channel 2", WireType.POWER, vector(-1, 2.5, 0.75) * inch, vector(0, 1, 0), 1.5 * inch, 0.5 * inch, 0.3 * inch),
                    pairPort("Channel 3", WireType.POWER, vector(1, 2.5, 0.75) * inch, vector(0, 1, 0), 1.5 * inch, 0.5 * inch, 0.3 * inch),
                    pairPort("Channel 4", WireType.POWER, vector(3, 2.5, 0.75) * inch, vector(0, 1, 0), 1.5 * inch, 0.5 * inch, 0.3 * inch)
                ]
            },
        // From `buildPowerDistributionHub` and FRCDesign's table
        ElectronicsDevice.POWER_DISTRIBUTION_HUB : {
                "name" : "REV PDH",
                "holes" : [vector(-50.8, -107.95) * millimeter, vector(50.8, -107.95) * millimeter, vector(50.8, 107.95) * millimeter, vector(-50.8, 107.95) * millimeter],
                "screw" : "#10",
                "ports" : concatenateArrays([
                        [
                            terminalPort("Battery", WireType.BATTERY, [vector(20, -112, 20) * millimeter, vector(33, -112, 20) * millimeter], vector(0, -1, 0), 1 * inch, 1 * inch),
                            terminalPort("CAN", WireType.CAN, [vector(-23.9, -108, 20) * millimeter, vector(-16.9, -108, 20) * millimeter], vector(0, -1, 0), 0.5 * inch, 0.5 * inch)
                        ],
                        pdhChannels()
                    ])
            },
        ElectronicsDevice.LIMELIGHT_4 : {
                "name" : "Limelight 4",
                "holes" : rectangle(2.5 * inch, 1.5 * inch),
                "screw" : "#10",
                "ports" : [
                    port("Power", WireType.POWER, vector(-0.5, -1.2, 0.5) * inch, vector(0, -1, 0), 1 * inch, 0.5 * inch),
                    port("Ethernet", WireType.ETHERNET, vector(0.5, -1.2, 0.5) * inch, vector(0, -1, 0), 1 * inch, 0 * inch)
                ]
            }
    };

/**
 * The list's devices defined in Team 4201's device library, by their Part Studios. These place from their definition,
 * with their model; the rest use `ELECTRONICS_DEVICES`' placeholders and have no model.
 */
export const DEVICE_LIBRARY = {
        ElectronicsDevice.PDP_2 : PdpDevice::build
    };

/**
 * The list's devices FRCDesign models (`electronics/`), by the function that builds each. These place with that
 * model, and their holes and ports are measured from it.
 */
export const DEVICE_MODELS = {
        ElectronicsDevice.POWER_DISTRIBUTION_HUB : buildPowerDistributionHub,
        ElectronicsDevice.SYSTEMCORE : buildSystemCore,
        ElectronicsDevice.PIGEON_2 : buildPigeon
    };

/**
 * A list device's Part Studio in the device library, or `undefined` for one not defined there yet.
 */
export function libraryPartStudio(device is ElectronicsDevice)
{
    const build = DEVICE_MODELS[device] == undefined ? DEVICE_LIBRARY[device] : modelOf(device);
    return build == undefined ? undefined : { "buildFunction" : build, "configuration" : {}, "partQuery" : qEverything(EntityType.BODY) } as PartStudioData;
}

/**
 * A device's spec read back from an attribute, its ports tagged again.
 */
export function asDeviceSpec(value is map) returns DeviceSpec
{
    var spec = value;
    spec.ports = mapArray(value.ports, function(devicePort)
        {
            var retagged = devicePort;
            retagged.wireType = asWireType(devicePort.wireType);
            return retagged as DevicePort;
        });
    return spec as DeviceSpec;
}

/**
 * This module's wire type of the same name: a library Part Studio, built at a version, tags its wire types with that
 * version's own enum.
 */
export function asWireType(value) returns WireType
{
    for (var wireType, _ in WIRE_TYPES)
    {
        if (toString(wireType) == toString(value))
        {
            return wireType;
        }
    }
    throw regenError("Unknown wire type " ~ toString(value));
}

/**
 * A placed device read back from an attribute, tagged again.
 */
export function asWiringDevice(value is map) returns WiringDevice
{
    var device = value;
    device.spec = asDeviceSpec(value.spec);
    return device as WiringDevice;
}

/**
 * A port's end read back from an attribute, tagged again.
 */
export function asPortEnd(value is map) returns PortEnd
{
    var end = value;
    end.port = value.port as WiringPort;
    return end as PortEnd;
}

export function deviceSpec(device is ElectronicsDevice) returns DeviceSpec
{
    return ELECTRONICS_DEVICES[device] as DeviceSpec;
}

/**
 * A bulkhead: connectors in a row along x, `spacing` apart, each through a hole in the part. Each connector has a
 * front port, where its wire leaves along z, and a back port, `thickness` behind it on the part's far side, where its
 * wire leaves against z. A bulkhead with the same connectors in another document joins its wires to these.
 *
 * @param connectors {array} : Each connector's `{ "name", "wireType" }`.
 */
export function bulkheadSpec(connectors is array, spacing is ValueWithUnits, holeDiameter is ValueWithUnits, leadLength is ValueWithUnits,
    extraLength is ValueWithUnits, thickness is ValueWithUnits) returns DeviceSpec
{
    var passThroughs = [];
    var ports = [];
    for (var i, connector in connectors)
    {
        const x = (i - (size(connectors) - 1) / 2) * spacing;
        passThroughs = append(passThroughs, { "position" : vector(x, 0 * meter), "diameter" : holeDiameter });
        ports = append(ports, port(connector.name ~ " front", connector.wireType, vector(x, 0 * meter, 0 * meter), vector(0, 0, 1), leadLength, extraLength));
        ports = append(ports, port(connector.name ~ " back", connector.wireType, vector(x, 0 * meter, -thickness), vector(0, 0, -1), leadLength, extraLength));
    }
    return { "name" : "Bulkhead", "holes" : [], "screw" : "#10", "passThroughs" : passThroughs, "ports" : ports } as DeviceSpec;
}

/** On the mate connector Robot device definition makes: a `DeviceDefinition`. */
export const DEVICE_DEFINITION_ATTRIBUTE = "wiringDeviceDefinition";

/**
 * A device defined on its own model by Robot device definition, read back by Robot electronics.
 *
 * @param value {{
 *      @field spec {DeviceSpec} : The device, in its own frame.
 *      @field frame {CoordSystem} : Its frame in its Part Studio, to place its model by.
 * }}
 */
export type DeviceDefinition typecheck canBeDeviceDefinition;

export predicate canBeDeviceDefinition(value)
{
    value is map;
    canBeDeviceSpec(value.spec);
    value.frame is CoordSystem;
}

/**
 * A device's frame, from the mate connector on its mounting face: the same origin and x, its z flipped to point into
 * the device, as `ELECTRONICS_DEVICES`' positions are.
 */
export function deviceFrame(mountingFace is CoordSystem) returns CoordSystem
{
    return coordSystem(mountingFace.origin, mountingFace.xAxis, -mountingFace.zAxis);
}

/**
 * A device's spec from what's picked on its model, all in world coordinates: the mounting face's mate connector, the
 * holes' centers, an optional center hole's diameter, and each port's mate connector (its z axis the way the wire
 * leaves) with its name, wire type, lengths, and optional `terminals` (world points) and `ties` (world frames).
 */
export function definedDeviceSpec(name is string, screw is string, mountingFace is CoordSystem, holeCenters is array, pilotDiameter,
    ports is array) returns DeviceSpec
{
    const frame = deviceFrame(mountingFace);
    var spec = {
        "name" : name,
        "screw" : screw,
        "holes" : mapArray(holeCenters, function(center is Vector) returns Vector
            {
                const local = fromWorld(frame, center);
                return vector(local[0], local[1]);
            }),
        "ports" : mapArray(ports, function(item is map) returns DevicePort
            {
                var result = port(item.name, item.wireType, fromWorld(frame, item.frame.origin), fromWorld(frame).linear * item.frame.zAxis,
                    item.leadLength, item.extraLength, item.deviceLead);
                if (item.terminals != undefined)
                {
                    result.terminals = mapArray(item.terminals, terminal => fromWorld(frame, terminal));
                }
                if (item.ties != undefined && item.ties != [])
                {
                    result.ties = mapArray(item.ties, tie => transformFrame(fromWorld(frame), tie));
                }
                return result;
            })
    };
    if (pilotDiameter != undefined)
    {
        spec.pilotDiameter = pilotDiameter;
    }
    return spec as DeviceSpec;
}

/**
 * Of the holes' centers, in world coordinates, the ones off the mounting face's plane.
 */
export function holesOffFace(mountingFace is CoordSystem, holeCenters is array) returns array
{
    var off = [];
    for (var i, center in holeCenters)
    {
        if (!tolerantEqualsZero(fromWorld(mountingFace, center)[2]))
        {
            off = append(off, i);
        }
    }
    return off;
}

/** On a placed device's mate connector and its model's parts: a `WiringDevice`. */
export const DEVICE_ATTRIBUTE = "wiringDevice";

/**
 * A device as placed, for Robot wire to pick its ports from.
 *
 * @param value {{
 *      @field key {string} : Which feature placed it, unique in the Part Studio.
 *      @field name {string} : Its name, with the feature's label if it has one.
 *      @field spec {DeviceSpec}
 *      @field frame {CoordSystem} : Where it's placed.
 * }}
 */
export type WiringDevice typecheck canBeWiringDevice;

export predicate canBeWiringDevice(value)
{
    value is map;
    value.key is string;
    value.name is string;
    canBeDeviceSpec(value.spec);
    value.frame is CoordSystem;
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
 * What a port's mate connector records of it.
 */
export function wiringPort(device is WiringDevice, devicePort is DevicePort) returns WiringPort
{
    return {
            "deviceKey" : device.key,
            "device" : device.name,
            "port" : devicePort.name,
            "wireType" : devicePort.wireType,
            "leadLength" : devicePort.leadLength,
            "extraLength" : devicePort.extraLength,
            "deviceLead" : devicePort.deviceLead
        } as WiringPort;
}

/**
 * Where a wire can end: a frame, its z axis the way the wire leaves, and the port there, if it's a device's, with
 * where each of a pair's conductors ends, if apart, and the device's own ties (`DevicePort`'s `terminals` and `ties`, in
 * world coordinates).
 */
export type PortEnd typecheck canBePortEnd;

export predicate canBePortEnd(value)
{
    value is map;
    value.frame is CoordSystem;
    value.port == undefined || value.port is WiringPort;
    value.terminals == undefined || value.terminals is array;
    value.ties == undefined || value.ties is array;
}

/**
 * A device's port, placed: where its wire can end.
 */
export function portEnd(device is WiringDevice, devicePort is DevicePort) returns PortEnd
{
    var end = { "frame" : portFrame(device.frame, devicePort), "port" : wiringPort(device, devicePort) };
    if (devicePort.terminals != undefined)
    {
        end.terminals = mapArray(devicePort.terminals, terminal => toWorld(device.frame, terminal));
    }
    if (devicePort.ties != undefined)
    {
        end.ties = mapArray(devicePort.ties, tie => transformFrame(toWorld(device.frame), tie));
    }
    return end as PortEnd;
}

/**
 * A device's ports for `wireType`, but those in `used` (by `portKey`).
 */
export function freePorts(device is WiringDevice, wireType is WireType, used is array) returns array
{
    var ends = [];
    for (var devicePort in device.spec.ports)
    {
        const end = portEnd(device, devicePort as DevicePort);
        if (end.port.wireType == wireType && !isIn(portKey(end.port), used))
        {
            ends = append(ends, end);
        }
    }
    return ends;
}

/**
 * The device Robot motor placed, or `undefined` for a motor with no device here.
 */
export function motorDevice(record is MotorRecord)
{
    for (var entry in ELECTRONICS_DEVICES)
    {
        if (entry.value.name == record.motor)
        {
            return { "key" : record.key, "name" : record.motor, "spec" : entry.value, "frame" : record.frame } as WiringDevice;
        }
    }
    return undefined;
}

/**
 * The closest pair of ends, one from each array, never the same port twice.
 */
export function closestEnds(fromEnds is array, toEnds is array)
{
    var best;
    for (var from in fromEnds)
    {
        for (var to in toEnds)
        {
            if (from.port != undefined && to.port != undefined && portKey(from.port) == portKey(to.port))
            {
                continue;
            }
            const distance = norm(to.frame.origin - from.frame.origin);
            if (best == undefined || distance < best.distance)
            {
                best = { "from" : from, "to" : to, "distance" : distance };
            }
        }
    }
    return best;
}
