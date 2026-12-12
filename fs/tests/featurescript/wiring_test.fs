FeatureScript 2960;
import(path : "onshape/std/common.fs", version : "2960.0");
import(path : "wiring/robotElectronics.fs", version : "");
import(path : "wiring/robotWire.fs", version : "");
import(path : "wiring/robotWireTable.fs", version : "");
import(path : "wiring/robotDeviceDefinition.fs", version : "");
import(path : "core/motorRecord.fs", version : "");
import(path : "testing.fs", version : "");

function wireEnd(position is Vector, direction is Vector, lead is number) returns WireEnd
{
    return { "position" : position * inch, "direction" : direction, "leadLength" : lead * inch } as WireEnd;
}

export function testStraightPathLength()
{
    const path = bentPath([vector(0, 0, 0) * inch, vector(3, 4, 0) * inch], 1 * inch);
    expectEqual(path.error, undefined);
    expectTolerantEquals(path.length, 5 * inch);
}

export function testRightAngleBendLength()
{
    const radius = 0.25 * inch;
    const path = bentPath([vector(0, 0, 0) * inch, vector(1, 0, 0) * inch, vector(1, 1, 0) * inch], radius);
    expectTolerantEquals(path.length, 2 * inch - 2 * radius + radius * PI / 2);
}

export function testFacingPortsRouteStraight()
{
    const path = wirePath(wireEnd(vector(0, 0, 0), vector(1, 0, 0), 1), [], wireEnd(vector(10, 0, 0), vector(-1, 0, 0), 1), 0.5 * inch);
    expectEqual(path.error, undefined);
    expectEqual(size(path.points), 2);
    expectTolerantEquals(path.length, 10 * inch);
}

export function testWaypointRunTurnsTowardTheNextPoint()
{
    // Its run points back toward the start, so it's turned around, and the wire stays straight
    const waypoint = { "position" : vector(5, 0, 0) * inch, "run" : vector(-1, 0, 0) } as WireWaypoint;
    const path = wirePath(wireEnd(vector(0, 0, 0), vector(1, 0, 0), 1), [waypoint], wireEnd(vector(10, 0, 0), vector(-1, 0, 0), 1), 0.5 * inch);
    expectEqual(path.error, undefined);
    expectEqual(size(path.points), 2);
    expectTolerantEquals(path.length, 10 * inch);
}

export function testWaypointRunHoldsItsBends()
{
    // Ports straight up from y = 0, the mount 5 in. along x at y = 4, running along x
    const radius = 1 * inch;
    const waypoint = { "position" : vector(5, 4, 0) * inch, "run" : vector(1, 0, 0) } as WireWaypoint;
    const path = wirePath(wireEnd(vector(0, 0, 0), vector(0, 1, 0), 1), [waypoint], wireEnd(vector(10, 0, 0), vector(0, 1, 0), 1), radius);
    expectEqual(path.error, undefined);
    for (var i = 0; i < size(path.points) - 1; i += 1)
    {
        const reachBefore = i == 0 ? 0 * meter : bendReach(path.points, i, radius);
        const reachAfter = i + 1 == size(path.points) - 1 ? 0 * meter : bendReach(path.points, i + 1, radius);
        expectTrue(tolerantGreaterThanOrEqual(norm(path.points[i + 1] - path.points[i]), reachBefore + reachAfter), "segment " ~ i ~ " holds its bends");
    }
}

export function testBendTooBigToFit()
{
    const path = bentPath([vector(0, 0, 0) * inch, vector(1, 0, 0) * inch, vector(1, 0.5, 0) * inch, vector(2, 0.5, 0) * inch], 1 * inch);
    expectEqual(path.error, { "segment" : 1 });
}

export function testWireTurningBack()
{
    // The end's lead runs back past the start's
    const path = wirePath(wireEnd(vector(0, 0, 0), vector(1, 0, 0), 1), [], wireEnd(vector(2, 0, 0), vector(1, 0, 0), 1), 0.5 * inch);
    expectTolerantEquals(path.points[path.error.point], vector(3, 0, 0) * inch);
}

export function testSimplifyKeepsTheEnds()
{
    const points = simplifyPolyline([vector(0, 0, 0) * inch, vector(0, 0, 0) * inch, vector(1, 0, 0) * inch, vector(2, 0, 0) * inch]);
    expectEqual(size(points), 2);
    expectTolerantEquals(points[1], vector(2, 0, 0) * inch);
}

export function testWiresLieSideBySideAtAMount()
{
    const can = cableWidth(wireSpec(WireType.CAN));
    const power = cableWidth(wireSpec(WireType.POWER));
    expectTolerantEquals(nextMountOffset([], can), 0 * meter);
    const first = { "wire" : "a", "offset" : 0 * meter, "width" : can, "height" : can / 2 } as MountedWire;
    const offset = nextMountOffset([first], power);
    expectTolerantEquals(offset, can / 2 + power / 2);
    const second = { "wire" : "b", "offset" : offset, "width" : power, "height" : power / 2 } as MountedWire;
    const hole = 0.25 * inch;
    const holes = zipTieHoleOffsets([first, second], hole, 0.25 * inch);
    expectTolerantEquals(holes[0], -can / 2 - hole / 2);
    expectTolerantEquals(holes[1], can / 2 + power + hole / 2);
}

export function testEmptyMountHoles()
{
    const holes = zipTieHoleOffsets([], 0.25 * inch, 0.25 * inch);
    expectTolerantEquals(holes[0], -0.25 * inch);
    expectTolerantEquals(holes[1], 0.25 * inch);
}

export function testPairIsWiderThanOneConductor()
{
    const spec = wireSpec(WireType.CAN);
    expectTolerantEquals(cableWidth(spec), spec.conductorDiameter * (1 + PAIR_SPACING_RATIO));
    expectTolerantEquals(cableWidth(wireSpec(WireType.ETHERNET)), wireSpec(WireType.ETHERNET).conductorDiameter);
}

export function testEveryDeviceIsDefined()
{
    for (var device in values(ElectronicsDevice))
    {
        if (device == ElectronicsDevice.BULKHEAD)
        {
            // Its connectors are the dialog's
            continue;
        }
        const spec = deviceSpec(device);
        expectTrue(spec is DeviceSpec, toString(device));
        expectTrue(size(spec.ports) > 0, toString(device) ~ " has ports");
        // Its screw has a clearance hole in std's tables
        fastenerHoleDiameter({ "fit" : Fit.FREE }, spec.screw);
    }
}

export function testPortFrameFollowsTheDevice()
{
    // A device turned so its x is world y, and its port leaving along its x
    const deviceFrame = coordSystem(vector(1, 2, 3) * inch, vector(0, 1, 0), vector(0, 0, 1));
    const devicePort = {
            "name" : "CAN",
            "wireType" : WireType.CAN,
            "position" : vector(1, 0, 0) * inch,
            "direction" : vector(1, 0, 0),
            "leadLength" : 1 * inch,
            "extraLength" : 0 * inch,
            "deviceLead" : 0 * inch
        } as DevicePort;
    const frame = portFrame(deviceFrame, devicePort);
    expectTolerantEquals(frame.origin, vector(1, 3, 3) * inch);
    expectTolerantEquals(frame.zAxis, vector(0, 1, 0));
    expectTrue(perpendicularVectors(frame.xAxis, frame.zAxis), "x is perpendicular to the wire");
}

export function testBulkheadPortsOnBothSides()
{
    const connectors = [{ "name" : "CAN", "wireType" : WireType.CAN }, { "name" : "Power", "wireType" : WireType.POWER }];
    const spec = bulkheadSpec(connectors, 1 * inch, 0.75 * inch, 1 * inch, 0.5 * inch, 0.25 * inch);
    expectTrue(spec is DeviceSpec, "a bulkhead is a device");
    expectEqual(size(spec.passThroughs), 2);
    expectTolerantEquals(spec.passThroughs[0].position, vector(-0.5, 0) * inch);
    expectEqual(mapArray(spec.ports, devicePort => devicePort.name), ["CAN front", "CAN back", "Power front", "Power back"]);
    expectTolerantEquals(spec.ports[1].position, vector(-0.5, 0, -0.25) * inch);
    expectTolerantEquals(spec.ports[1].direction, vector(0, 0, -1));
    expectEqual(spec.ports[3].wireType, WireType.POWER);
    expectTolerantEquals(deviceReach(spec), 0.875 * inch);
}

function expectPairAt(paths is array, index is number, across is Vector, spacing is ValueWithUnits)
{
    const between = paths[0][index] - paths[1][index];
    expectTolerantEquals(norm(between), spacing);
    expectTrue(parallelVectors(between, across), "the pair lies along " ~ toString(across) ~ " at point " ~ index);
}

export function testPairLiesFlatAtAMount()
{
    const path = bentPath([vector(0, 0, 0) * inch, vector(10, 0, 0) * inch], 1 * inch);
    const key = { "position" : vector(5, 0, 0) * inch, "across" : vector(0, 0, 1) } as FlatKey;
    const spacing = 2 * millimeter;
    const paths = pairConductorPaths(path, vector(0, 1, 0), [key], spacing, 0.5 * inch);
    expectPairAt(paths, 0, vector(0, 1, 0), spacing);
    const keyIndex = centerlineSamples(path, vector(0, 1, 0), [key], 0.5 * inch).keyIndices[0];
    expectEqual(keyIndex, 10);
    expectTolerantEquals((paths[0][keyIndex] + paths[1][keyIndex]) / 2, key.position);
    expectPairAt(paths, keyIndex, vector(0, 0, 1), spacing);
    // Halfway to the mount, it has turned halfway
    const half = keyIndex / 2;
    expectTolerantEquals(abs(dot(normalize(paths[0][half] - paths[1][half]), vector(0, 1, 0))), cos(45 * degree));
}

export function testPairKeepsItsSpacingRoundABend()
{
    const path = bentPath([vector(0, 0, 0) * inch, vector(5, 0, 0) * inch, vector(5, 5, 3) * inch], 1 * inch);
    const spacing = 2 * millimeter;
    const paths = pairConductorPaths(path, vector(0, 0, 1), [], spacing, 0.25 * inch);
    for (var i = 0; i < size(paths[0]); i += 1)
    {
        expectTolerantEquals(norm(paths[0][i] - paths[1][i]), spacing);
        if (i > 0)
        {
            expectTrue(!tolerantEquals(paths[0][i], paths[0][i - 1]), "points " ~ (i - 1) ~ " and " ~ i ~ " differ");
        }
    }
    const last = size(paths[0]) - 1;
    expectTolerantEquals((paths[0][last] + paths[1][last]) / 2, vector(5, 5, 3) * inch);
}

export function testPairFlatAfterABend()
{
    // Out along x, bent up to run along y, through a mount there whose across is z
    const points = [vector(0, 0, 0) * inch, vector(5, 0, 0) * inch, vector(5, 10, 0) * inch];
    const path = bentPath(points, 1 * inch);
    const key = { "position" : vector(5, 6, 0) * inch, "across" : vector(0, 0, 1) } as FlatKey;
    const paths = pairConductorPaths(path, vector(0, 1, 0), [key], 2 * millimeter, 0.25 * inch);
    const keyIndex = centerlineSamples(path, vector(0, 1, 0), [key], 0.25 * inch).keyIndices[0];
    expectPairAt(paths, keyIndex, vector(0, 0, 1), 2 * millimeter);
}

export function testSignedAngle()
{
    expectTolerantEquals(signedAngle(vector(1, 0, 0), vector(0, 1, 0), vector(0, 0, 1)), 90 * degree);
    expectTolerantEquals(signedAngle(vector(1, 0, 0), vector(0, -1, 0), vector(0, 0, 1)), -90 * degree);
}

export function testAwgDiameters()
{
    // Published to 4 places (ASTM B258)
    expectTolerantEquals(roundToPrecision(awgDiameter(10) / inch, 4), 0.1019);
    expectTolerantEquals(roundToPrecision(awgDiameter(22) / inch, 4), 0.0253);
}

export function testGaugeDefaultsAndChoices()
{
    expectEqual(wireSpec(WireType.CAN).gauge, "22 AWG");
    expectEqual(wireSpec(WireType.POWER, WireGauge.AWG10).gauge, "10 AWG");
    expectEqual(wireSpec(WireType.ETHERNET, WireGauge.AWG10).gauge, undefined);
    expectTrue(!hasGauge(WireType.ETHERNET), "Ethernet is sold whole");
    // A pair weighs twice one conductor
    const power = wireSpec(WireType.POWER, WireGauge.AWG12);
    expectTolerantEquals(power.linearDensity, 2 * conductorLinearDensity(12, power.conductorDiameter));
    expectTrue(wireSpec(WireType.POWER, WireGauge.AWG10).linearDensity > power.linearDensity, "thicker wire is heavier");
    for (var gauge in keys(GAUGES))
    {
        expectTrue(GAUGES[gauge].insulatedDiameter > awgDiameter(GAUGES[gauge].awg), toString(gauge) ~ "'s insulation is outside its copper");
    }
}

export function testCutLength()
{
    expectTolerantEquals(cutLength(30 * inch, 12 * inch, 0 * inch), 18 * inch);
    expectTolerantEquals(cutLength(20 * inch, 12 * inch, 12 * inch), 0 * inch);
}

export function testWireTableOrder()
{
    const record = { "name" : "b", "wireType" : WireType.CAN, "gauge" : "22 AWG", "from" : "x", "to" : "y", "length" : 1 * inch, "cutLength" : 1 * inch, "mass" : 1 * gram, "ports" : [] } as WireRecord;
    var power = record;
    power.wireType = WireType.POWER;
    power.name = "a";
    var earlier = record;
    earlier.name = "a";
    expectTrue(wireOrder(record, power) < 0, "CAN before power");
    expectTrue(wireOrder(earlier, record) < 0, "by name within a type");
    expectEqual(wireRowCells(record).gauge, "22 AWG");
}

export function testDeviceDefinedOnItsModel()
{
    // The mounting face's mate connector at (1, 2, 3) in., its z axis out of the device along world -z
    const mountingFace = coordSystem(vector(1, 2, 3) * inch, vector(1, 0, 0), vector(0, 0, -1));
    const holes = [vector(2, 2, 3) * inch, vector(1, 3, 3) * inch];
    // A CAN port 0.5 in. up into the device, its wire leaving along world +y
    const ports = [{
                "name" : "CAN",
                "wireType" : WireType.CAN,
                "frame" : coordSystem(vector(1, 2, 3.5) * inch, vector(1, 0, 0), vector(0, 1, 0)),
                "leadLength" : 1 * inch,
                "extraLength" : 0.5 * inch,
                "deviceLead" : 6 * inch
            }];
    const spec = definedDeviceSpec("Test device", DEVICE_SCREWS[DeviceScrew.NO_10], mountingFace, holes, 0.75 * inch, ports);
    expectTrue(spec is DeviceSpec, "it's a device");
    expectEqual(spec.screw, "#10");
    expectTolerantEquals(spec.pilotDiameter, 0.75 * inch);
    // The device's frame has z into the device (world +z) and x along world x, so y along world y
    expectTolerantEquals(spec.holes[0], vector(1, 0) * inch);
    expectTolerantEquals(spec.holes[1], vector(0, 1) * inch);
    expectTolerantEquals(spec.ports[0].position, vector(0, 0, 0.5) * inch);
    expectTolerantEquals(spec.ports[0].direction, vector(0, 1, 0));
    expectTolerantEquals(spec.ports[0].deviceLead, 6 * inch);
    expectEqual(holesOffFace(mountingFace, holes), []);
    expectEqual(holesOffFace(mountingFace, [vector(2, 2, 3.1) * inch]), [0]);
}

export function testDefinedDevicePlacesLikeTheModel()
{
    // Placed, a port is where its mate connector is on the model, moved as the device is
    const mountingFace = coordSystem(vector(1, 2, 3) * inch, vector(0, 1, 0), vector(1, 0, 0));
    const portFrameOnModel = coordSystem(vector(0, 2.5, 3.5) * inch, vector(0, 0, 1), vector(0, 1, 0));
    const ports = [{ "name" : "Power", "wireType" : WireType.POWER, "frame" : portFrameOnModel, "leadLength" : 1 * inch, "extraLength" : 0 * inch, "deviceLead" : 0 * inch }];
    const spec = definedDeviceSpec("Test", "#10", mountingFace, [], undefined, ports);
    const placement = coordSystem(vector(10, 0, 0) * inch, vector(0, 0, 1), vector(0, 1, 0));
    const moved = toWorld(placement) * fromWorld(deviceFrame(mountingFace));
    const placed = portFrame(placement, spec.ports[0]);
    expectTolerantEquals(placed.origin, moved * portFrameOnModel.origin);
    expectTolerantEquals(placed.zAxis, moved.linear * portFrameOnModel.zAxis);
}

function placedPdp(key is string, origin is Vector) returns WiringDevice
{
    return { "key" : key, "name" : "PDP 2.0", "spec" : deviceSpec(ElectronicsDevice.PDP_2), "frame" : coordSystem(origin, vector(1, 0, 0), vector(0, 0, 1)) } as WiringDevice;
}

export function testFreePortsSkipOtherTypesAndUsedPorts()
{
    const pdp = placedPdp("pdp", vector(0, 0, 0) * inch);
    const power = freePorts(pdp, WireType.POWER, []);
    expectEqual(size(power), 4);
    expectTrue(all(power, end => end.port.wireType == WireType.POWER), "only power ports");
    const rest = freePorts(pdp, WireType.POWER, ["pdp/Channel 1", "pdp/Channel 3"]);
    expectEqual(mapArray(rest, end => end.port.port), ["Channel 2", "Channel 4"]);
    expectEqual(freePorts(pdp, WireType.ETHERNET, []), []);
}

export function testClosestPortsBetweenDevices()
{
    const pdp = placedPdp("pdp", vector(0, 0, 0) * inch);
    // Channel 4 is at x = 3 in.; a mate connector off to the +x side picks it
    const connector = { "frame" : coordSystem(vector(10, 2.5, 0) * inch, vector(1, 0, 0), vector(0, 0, 1)) } as PortEnd;
    const ends = closestEnds(freePorts(pdp, WireType.POWER, []), [connector]);
    expectEqual(ends.from.port.port, "Channel 4");
    expectEqual(ends.to, connector);

    // Between two devices' ports, the closest pair
    const other = placedPdp("other", vector(-20, 0, 0) * inch);
    const pair = closestEnds(freePorts(pdp, WireType.POWER, []), freePorts(other, WireType.POWER, []));
    expectEqual([pair.from.port.port, pair.to.port.port], ["Channel 1", "Channel 4"]);
}

export function testSamePortIsNoWire()
{
    const pdp = placedPdp("pdp", vector(0, 0, 0) * inch);
    const can = freePorts(pdp, WireType.CAN, []);
    expectEqual(closestEnds(can, can), undefined);
}

export function testMotorIsItsDevice()
{
    const frame = coordSystem(vector(0, 0, 0) * inch, vector(1, 0, 0), vector(0, 0, 1));
    const kraken = motorDevice({ "key" : "motor1", "motor" : "Kraken X60", "frame" : frame } as MotorRecord);
    expectEqual(kraken.name, "Kraken X60");
    expectEqual(mapArray(freePorts(kraken, WireType.CAN, []), end => portKey(end.port)), ["motor1/CAN"]);
    expectEqual(motorDevice({ "key" : "motor2", "motor" : "Falcon 500", "frame" : frame } as MotorRecord), undefined);
}

export function testZipTieWrapsItsWires()
{
    const empty = zipTieLoop([], 0.25 * inch, 0.25 * inch, 0.125 * inch);
    expectTolerantEquals(empty.low, -0.25 * inch);
    expectTolerantEquals(empty.high, 0.25 * inch);
    expectTolerantEquals(empty.top, ZIP_TIE_THICKNESS / 2);
    expectTolerantEquals(empty.bottom, -0.125 * inch - ZIP_TIE_THICKNESS / 2);

    const mounted = [
        { "wire" : "a", "offset" : 0 * inch, "width" : 0.2 * inch, "height" : 0.1 * inch } as MountedWire,
        { "wire" : "b", "offset" : 0.3 * inch, "width" : 0.3 * inch, "height" : 0.15 * inch } as MountedWire
    ];
    const loop = zipTieLoop(mounted, 0.25 * inch, 0.25 * inch, 0.125 * inch);
    expectTolerantEquals(loop.low, -0.225 * inch);
    expectTolerantEquals(loop.high, 0.575 * inch);
    expectTolerantEquals(loop.top, 0.15 * inch + ZIP_TIE_THICKNESS / 2);
}

export function testPdpChannelSplitsToTerminals()
{
    const pdp = placedPdp("pdp", vector(0, 0, 0) * inch);
    const channel = freePorts(pdp, WireType.POWER, [])[0];
    expectEqual(channel.port.port, "Channel 1");
    // Side by side across the way the wire leaves (+y), 0.3 in. apart, 0.5 in. behind where the pair starts
    expectTolerantEquals(channel.frame.origin, vector(-3, 3, 0.75) * inch);
    expectTolerantEquals(channel.terminals[0], vector(-3.15, 2.5, 0.75) * inch);
    expectTolerantEquals(channel.terminals[1], vector(-2.85, 2.5, 0.75) * inch);
}

// Team 4201's PDP 2.0 definition, as Robot device definition recorded it in Onshape
export function testRecordedDefinitionPlaces()
{
    const recorded = {
            "frame" : coordSystem(vector(0, 0, 0) * meter, vector(1, 0, 0), vector(0, 0, 1)),
            "spec" : {
                "holes" : [vector(0.111125, -0.045974) * meter, vector(0.111125, 0.045974) * meter, vector(-0.111125, -0.045974) * meter, vector(-0.111125, 0.045974) * meter],
                "name" : "PDP 2.0",
                "ports" : [{
                        "deviceLead" : 0 * meter,
                        "direction" : vector(0, -0.6666666666666669, 0.7453559924999298),
                        "extraLength" : 0.0127 * meter,
                        "leadLength" : 0 * meter,
                        "name" : "Port 1",
                        "position" : vector(0.094548, -0.05060188473248897, 0.02480104474735389) * meter,
                        "terminals" : [vector(0.094548, -0.05060188473248897, 0.02480104474735389) * meter, vector(0.087048, -0.05060188473248897, 0.02480104474735389) * meter],
                        "wireType" : WireType.POWER
                    }],
                "screw" : "#8"
            }
        };
    var defined = recorded;
    defined.spec = asDeviceSpec(recorded.spec);
    const placed = { "key" : "e", "name" : "PDP 2.0", "spec" : defined.spec, "frame" : coordSystem(vector(1, 0, 0) * inch, vector(1, 0, 0), vector(0, 0, 1)) } as WiringDevice;
    expectTrue(deviceReach(defined.spec) > 0 * meter, "reaches");
    expectEqual(portEnd(placed, defined.spec.ports[0]).port.port, "Port 1");
}

enum VersionedWireType
{
    POWER
}

export function testForeignWireTypeTaggedAgain()
{
    expectEqual(asWireType(VersionedWireType.POWER), WireType.POWER);
    expectEqual(asWireType(WireType.CAN), WireType.CAN);
}

export function testWireWithNoLead()
{
    const path = wirePath(wireEnd(vector(0, 0, 0), vector(0, 0, 1), 0), [], wireEnd(vector(10, 0, 0), vector(0, 0, 1), 0), 0.5 * inch);
    expectEqual(path.error, undefined);
    expectTolerantEquals(path.points[0], vector(0, 0, 0) * inch);
}

export function testBentPreviewFitsTightCorners()
{
    // A 90° corner with 1 in. legs and a 2 in. radius: bent at the 0.5 in. that fits
    const points = [vector(0, 0, 0) * inch, vector(1, 0, 0) * inch, vector(1, 1, 0) * inch];
    const preview = bentPreview(points, 2 * inch);
    expectTolerantEquals(preview[1], vector(0.5, 0, 0) * inch);
    expectTolerantEquals(preview[size(preview) - 2], vector(1, 0.5, 0) * inch);
    for (var point in preview)
    {
        expectTrue(norm(point - vector(0.5, 0.5, 0) * inch) < 0.5 * inch + 1e-9 * meter || point == points[0] || point == points[2], "on the arc");
    }
}
