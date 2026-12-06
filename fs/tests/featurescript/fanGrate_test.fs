FeatureScript 2960;
import(path : "onshape/std/common.fs", version : "2960.0");
import(path : "fanGrate/robotFanGrate.fs", version : "");
import(path : "testing.fs", version : "");

function grate(pattern is FanGratePattern, fanSize is FanSize) returns map
{
    return {
            "pattern" : pattern,
            "fanSize" : fanSize,
            "slotWidth" : 0.25 * inch,
            "webWidth" : 0.125 * inch,
            "spokes" : 4
        };
}

export function testEightyMillimeterFan()
{
    const fan = fanSpec(FanSize._80_MM);
    expectTolerantEquals(fan.opening, 76 * millimeter);
    expectTolerantEquals(fan.holeSpacing, 71.5 * millimeter);
    expectEqual(fan.screw, "M4");
}

export function testSlotsStayInsideTheOpening()
{
    for (var fanSize in [FanSize._40_MM, FanSize._60_MM, FanSize._80_MM, FanSize._92_MM, FanSize._120_MM])
    {
        const definition = grate(FanGratePattern.SLOTS, fanSize);
        const radius = fanSpec(fanSize).opening / 2;
        const layout = fanGrateLayout(definition);
        expectTrue(size(layout.slots) > 1, "a fan has several slots");
        for (var slot in layout.slots)
        {
            // The far side of each round end touches the opening at most
            expectTrue(tolerantLessThanOrEqual(norm(slot.end) + definition.slotWidth / 2, radius), "a slot leaves the opening");
            expectTolerantEquals(norm(slot.start), norm(slot.end));
        }
    }
}

export function testSlotsAreAWebApart()
{
    const definition = grate(FanGratePattern.SLOTS, FanSize._80_MM);
    const slots = fanGrateLayout(definition).slots;
    // (76 mm - 1/4 in.) across fits 8 slots at 3/8 in.
    expectEqual(size(slots), 8);
    for (var i = 1; i < size(slots); i += 1)
    {
        expectTolerantEquals(slots[i].start[1] - slots[i - 1].start[1], definition.slotWidth + definition.webWidth);
    }
    expectTolerantEquals(slots[0].start[1], -slots[7].start[1]);
}

export function testRingsLeaveSpokes()
{
    const definition = grate(FanGratePattern.RINGS, FanSize._80_MM);
    const arcs = fanGrateLayout(definition).arcs;
    // Three rings of four; a fourth ring's spokes would leave its slots no length
    expectEqual(size(arcs), 12);
    for (var i, arc in arcs)
    {
        expectTrue(tolerantLessThanOrEqual(arc.radius + definition.slotWidth / 2, fanSpec(FanSize._80_MM).opening / 2), "a ring leaves the opening");
        expectTrue(arc.endAngle > arc.startAngle, "a ring's slot has length");
        // The chord between neighbouring slots' end centers leaves a web between their round ends
        const next = arcs[i % 4 == 3 ? i - 3 : i + 1];
        const gap = (next.startAngle + (i % 4 == 3 ? 360 * degree : 0 * degree)) - arc.endAngle;
        expectTolerantEquals(2 * arc.radius * sin(gap / 2) - definition.slotWidth, definition.webWidth);
    }
}

export function testNothingFitsWhenSlotsAreTooWide()
{
    var definition = grate(FanGratePattern.SLOTS, FanSize._40_MM);
    definition.slotWidth = 40 * millimeter;
    expectEqual(fanGrateLayout(definition), { "slots" : [], "arcs" : [] });
}
