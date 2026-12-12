FeatureScript 2960;
import(path : "onshape/std/common.fs", version : "2960.0");
export import(path : "wiring/wiring.fs", version : "");

/**
 * The devices Robot electronics places. To add one, add a value to `ElectronicsDevice` and its entry to
 * `ELECTRONICS_DEVICES` (see `robotElectronics.md`, "Adding a device").
 *
 * Coordinates are the device's own: the origin is the center of its mounting face, z points out of the part into the
 * device, and x is the device's right as it's placed.
 *
 * Every number but the Krakens' holes is a placeholder, not measured from the device.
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
    annotation { "Name" : "Limelight 4" }
    LIMELIGHT_4
}

/**
 * A device: where its mounting holes are, and its ports.
 *
 * @param value {{
 *      @field name {string} : What its ports and mate connectors are named with.
 *      @field holes {array} : Each mounting hole's center on the face, a 2D length vector.
 *      @field screw {string} : The holes' screw, as std's hole tables name it (`"#10"`, `"M3"`).
 *      @field pilotDiameter {ValueWithUnits} : @optional A hole at the center, for a pilot or boss.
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
}

function port(name is string, wireType is WireType, position is Vector, direction is Vector, leadLength is ValueWithUnits, extraLength is ValueWithUnits) returns map
{
    return { "name" : name, "wireType" : wireType, "position" : position, "direction" : normalize(direction), "leadLength" : leadLength, "extraLength" : extraLength };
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
                "ports" : [
                    port("Power", WireType.POWER, vector(0, -1.2, 2.6) * inch, vector(0, -1, 0), 2 * inch, 1 * inch),
                    port("CAN", WireType.CAN, vector(0.4, -1.2, 2.6) * inch, vector(0, -1, 0), 2 * inch, 1 * inch)
                ]
            },
        ElectronicsDevice.KRAKEN_X44 : {
                "name" : "Kraken X44",
                "holes" : boltCircle(1.375 * inch, KRAKEN_ANGLES),
                "screw" : "#10",
                "pilotDiameter" : 0.75 * inch,
                "ports" : [
                    port("Power", WireType.POWER, vector(0, -1, 2) * inch, vector(0, -1, 0), 2 * inch, 1 * inch),
                    port("CAN", WireType.CAN, vector(0.4, -1, 2) * inch, vector(0, -1, 0), 2 * inch, 1 * inch)
                ]
            },
        ElectronicsDevice.SYSTEMCORE : {
                "name" : "SystemCore",
                "holes" : rectangle(5 * inch, 3 * inch),
                "screw" : "#10",
                "ports" : [
                    port("Power", WireType.POWER, vector(-3, 0.5, 0.5) * inch, vector(-1, 0, 0), 1 * inch, 0.5 * inch),
                    port("CAN 1", WireType.CAN, vector(3, 1, 0.5) * inch, vector(1, 0, 0), 1 * inch, 0.5 * inch),
                    port("CAN 2", WireType.CAN, vector(3, 0.5, 0.5) * inch, vector(1, 0, 0), 1 * inch, 0.5 * inch),
                    port("Ethernet", WireType.ETHERNET, vector(0, 2, 0.5) * inch, vector(0, 1, 0), 1 * inch, 0 * inch)
                ]
            },
        ElectronicsDevice.CANCODER : {
                "name" : "CANcoder",
                "holes" : [vector(-0.5, 0) * inch, vector(0.5, 0) * inch],
                "screw" : "#4",
                "ports" : [
                    port("CAN", WireType.CAN, vector(0, -0.8, 0.3) * inch, vector(0, -1, 0), 1 * inch, 0.5 * inch)
                ]
            },
        ElectronicsDevice.PIGEON_2 : {
                "name" : "Pigeon 2",
                "holes" : rectangle(1.5 * inch, 1 * inch),
                "screw" : "#8",
                "ports" : [
                    port("CAN", WireType.CAN, vector(-1, 0, 0.3) * inch, vector(-1, 0, 0), 1 * inch, 0.5 * inch)
                ]
            },
        ElectronicsDevice.PDP_2 : {
                "name" : "PDP 2.0",
                "holes" : rectangle(8 * inch, 4 * inch),
                "screw" : "#10",
                "ports" : [
                    port("Battery", WireType.BATTERY, vector(-4.5, 0, 0.75) * inch, vector(-1, 0, 0), 2 * inch, 1 * inch),
                    port("CAN", WireType.CAN, vector(4.5, 0, 0.5) * inch, vector(1, 0, 0), 1 * inch, 0.5 * inch),
                    port("Channel 1", WireType.POWER, vector(-3, 2.5, 0.75) * inch, vector(0, 1, 0), 1.5 * inch, 0.5 * inch),
                    port("Channel 2", WireType.POWER, vector(-1, 2.5, 0.75) * inch, vector(0, 1, 0), 1.5 * inch, 0.5 * inch),
                    port("Channel 3", WireType.POWER, vector(1, 2.5, 0.75) * inch, vector(0, 1, 0), 1.5 * inch, 0.5 * inch),
                    port("Channel 4", WireType.POWER, vector(3, 2.5, 0.75) * inch, vector(0, 1, 0), 1.5 * inch, 0.5 * inch)
                ]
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

export function deviceSpec(device is ElectronicsDevice) returns DeviceSpec
{
    return ELECTRONICS_DEVICES[device] as DeviceSpec;
}
