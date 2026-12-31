/**
 * Wires the example SDS Mk5n drivetrain offline: each Kraken's power to the PDH channel nearest it, through two zip
 * ties on the belly pan, routed by Robot wire's router (featurescripts/wiring/wireRoute.fs) with Robot electronics'
 * port data. Writes a 3D page of the drivetrain and its wires in `fs render`'s parts viewer. Each tie sits on the belly pan:
 * one just past the Kraken along its lead, one before the PDH along its channel.
 *
 *     npx tsx scripts/wire-route/drivetrain.ts --out <folder>
 */
import { mkdirSync, writeFileSync } from "node:fs";
import { join, resolve } from "node:path";
import { parseArgs } from "node:util";
import { pageMesh } from "../../fs/src/cli/page-mesh.ts";
import { partPage, type PageEntry } from "../../fs/src/cli/part-page.ts";
import type {
    Color,
    MateConnector,
    PartMesh,
    Primitive
} from "../../fs/src/cli/part-mesh.ts";
import { loadGeometryKernel } from "../../fs/src/eval/geometry-node.ts";
import { toPython } from "../../fs/src/eval/index.ts";
import { sharedEvaluator } from "../../fs/src/eval/testing.ts";
import {
    routePolyline,
    routeScenario,
    type RouteScenario
} from "../../fs/tests/featurescript/wire-route-scenarios.ts";
import { partLibrary } from "../../skill/part-library.ts";
import {
    directionFrom,
    type Frame,
    pointFrom
} from "../../skill/src/assembly/frames.ts";
import { drawnOf, Loader } from "../../skill/src/assembly/load.ts";
import { loadSandbox } from "../../skill/src/assembly/sandbox.ts";

type Vec = [number, number, number];

const DRIVETRAIN =
    "skill/plugin/frcdesign/skills/frc-parts/examples/robot/Drivetrain.assembly.json";
// The belly pan's top, and how far past a Kraken's leads its first zip tie is, in millimeters
const PAN_TOP = 44.45;
const MOTOR_TIE = 60;
// How far from the PDH's side a wire's last tie is, in millimeters
const HUB_TIE = 60;
// Each Mk5n's motor faces, as sdsMk5n.fs and sdsMk5.fs place them: module type A's, B mirrored (x, y) to (-y, -x)
const MODULE_ORIGIN: Vec = [12.7, -12.7, 3.175];
const MOTOR_FACE = 21.43125;
const MK5N_MOTORS = [
    {
        name: "drive",
        device: "KRAKEN_X60",
        center: [-55.4482, 160.4518],
        direction: [
            Math.cos((110 * Math.PI) / 180),
            Math.sin((110 * Math.PI) / 180)
        ]
    },
    {
        name: "steer",
        device: "KRAKEN_X44",
        center: [-105.000044, 144.526],
        direction: [
            Math.cos((113 * Math.PI) / 180),
            Math.sin((113 * Math.PI) / 180)
        ]
    }
];

const add = (a: Vec, b: Vec): Vec => [a[0] + b[0], a[1] + b[1], a[2] + b[2]];
const sub = (a: Vec, b: Vec): Vec => [a[0] - b[0], a[1] - b[1], a[2] - b[2]];
const scale = (a: Vec, s: number): Vec => [a[0] * s, a[1] * s, a[2] * s];
const dot = (a: Vec, b: Vec): number => a[0] * b[0] + a[1] * b[1] + a[2] * b[2];
const cross = (a: Vec, b: Vec): Vec => [
    a[1] * b[2] - a[2] * b[1],
    a[2] * b[0] - a[0] * b[2],
    a[0] * b[1] - a[1] * b[0]
];
const norm = (a: Vec): number => Math.sqrt(dot(a, a));
const unit = (a: Vec): Vec => scale(a, 1 / norm(a));

interface Port {
    name: string;
    position: Vec;
    direction: Vec;
    lead: number;
}

const { values } = parseArgs({ options: { out: { type: "string" } } });
if (!values.out) throw new Error("Give --out <folder>");
const root = resolve(import.meta.dirname, "../..");

await Promise.all([loadGeometryKernel(), loadSandbox()]);
const library = await partLibrary(root, "examples");
const assembly = new Loader(library).load(join(root, DRIVETRAIN));
const frames = assembly.placed("start");
const evaluate = (expression: string, module: string): unknown =>
    toPython(sharedEvaluator().eval(expression, module));

/** A device's ports, in its own millimeters, from Robot electronics' list. */
function portsOf(device: string): Port[] {
    return evaluate(
        `mapArray(deviceSpec(ElectronicsDevice.${device}).ports, p => { "name" : p.name, "position" : p.position / millimeter, "direction" : p.direction, "lead" : p.leadLength / millimeter })`,
        "wiring/electronicsDevices.fs"
    ) as Port[];
}

const placedPort = (frame: Frame, port: Port): Port => ({
    ...port,
    position: pointFrom(frame, port.position),
    direction: directionFrom(frame, port.direction)
});

const hubIndex = assembly.parts.findIndex(
    (part) => part.id === "Electronics/Power Distribution Hub"
);
const hubFrame = frames[hubIndex];
const channels = portsOf("POWER_DISTRIBUTION_HUB")
    // Channels 0 to 19 are the 40 A ones a Kraken needs
    .filter((port) => /^Channel (1?\d)$/.test(port.name))
    .map((port) => placedPort(hubFrame, port));

// Each Kraken: its device frame (Robot electronics': z into the motor, its bump at -y) in the module's, then the world's
const motors: { label: string; frame: Frame; device: string }[] = [];
assembly.parts.forEach((part, i) => {
    if (!part.id.endsWith("Module")) return;
    const mirrored =
        (part.model.choices?.moduleType ??
            (part.entry as { choices?: Record<string, string> }).choices
                ?.moduleType) === "B";
    const flip = ([x, y]: number[]): [number, number] =>
        mirrored ? [-y, -x] : [x, y];
    for (const motor of MK5N_MOTORS) {
        const [cx, cy] = flip(motor.center);
        const [dx, dy] = flip(motor.direction);
        const face = add(MODULE_ORIGIN, [cx, cy, MOTOR_FACE]);
        // The block motor's bump is along `direction`, its body below the face
        const bump: Vec = [dx, dy, 0];
        const side = cross([0, 0, 1], bump);
        const local: Frame = {
            origin: face,
            x: scale(side, -1),
            y: scale(bump, -1),
            z: [0, 0, -1]
        };
        const frame: Frame = {
            origin: pointFrom(frames[i], local.origin),
            x: directionFrom(frames[i], local.x),
            y: directionFrom(frames[i], local.y),
            z: directionFrom(frames[i], local.z)
        };
        motors.push({
            label: `${part.id.replace(" Module", "")} ${motor.name}`,
            frame,
            device: motor.device
        });
    }
});

const spec = evaluate(
    `{ "diameter" : cableWidth(wireSpec(WireType.POWER)) / millimeter, "bendRadius" : wireSpec(WireType.POWER).bendRadius / millimeter }`,
    "wiring/wiring.fs"
) as { diameter: number; bendRadius: number };

interface Routed {
    label: string;
    channel: string;
    length: number;
    legs: Vec[][];
    problems: { leg: number; reason: string }[];
    ties: { position: Vec; run: Vec }[];
    ends: Port[];
}

const MM = 1 / 25.4;
const free = new Set(channels.map((channel) => channel.name));
const routed: Routed[] = motors.map((motor, n) => {
    const start = placedPort(
        motor.frame,
        portsOf(motor.device).find((port) => port.name === "Power")!
    );
    const channel = channels
        .filter((c) => free.has(c.name))
        .sort(
            (a, b) =>
                norm(sub(a.position, start.position)) -
                norm(sub(b.position, start.position))
        )[0];
    free.delete(channel.name);
    // A tie on the pan just past the motor, along the way its lead leaves, and one before the channel, along its wire
    const height = PAN_TOP + spec.diameter / 2;
    const flat = (v: Vec): Vec => unit([v[0], v[1], 0]);
    const out = flat(start.direction);
    const into = scale(flat(channel.direction), -1);
    const tieAt = (at: Vec, run: Vec) => {
        const across = cross([0, 0, 1], run);
        return {
            position: add(
                [at[0], at[1], height],
                scale(across, (n % 2 === 0 ? 1 : -1) * spec.diameter * 0.6)
            ),
            run
        };
    };
    const ties = [
        tieAt(add(start.position, scale(out, MOTOR_TIE)), out),
        tieAt(add(channel.position, scale(channel.direction, HUB_TIE)), into)
    ];
    const scenario: RouteScenario = {
        name: motor.label,
        start: {
            position: scale(start.position, MM),
            direction: start.direction,
            lead: start.lead * MM
        },
        end: {
            position: scale(channel.position, MM),
            direction: channel.direction,
            lead: channel.lead * MM
        },
        mounts: ties.map((tie) => ({
            position: scale(tie.position, MM),
            run: tie.run,
            width: 2.5 * MM
        })),
        bendRadius: spec.bendRadius * MM
    };
    const route = routeScenario(scenario);
    return {
        label: motor.label,
        channel: channel.name,
        length: route.length * 1000,
        legs: route.legs.map((leg) =>
            routePolyline({ ...route, pieces: leg.pieces }).map((p) =>
                scale(p, 1000)
            )
        ),
        problems: route.problems,
        ties,
        ends: [start, channel]
    };
});

// The page's one part: every drivetrain part where it is, then the wires, ties and their mate connectors, in meters
const primitives: Primitive[] = [];
const edges: Vec[][] = [];
assembly.parts.forEach((part, i) => {
    const frame = frames[i];
    const { mesh } = drawnOf(part.model);
    for (const primitive of mesh.primitives) {
        const positions: number[] = [];
        const normals: number[] = [];
        for (let k = 0; k < primitive.positions.length; k += 3) {
            const p = pointFrom(frame, [
                primitive.positions[k] * 1000,
                primitive.positions[k + 1] * 1000,
                primitive.positions[k + 2] * 1000
            ]);
            positions.push(p[0] / 1000, p[1] / 1000, p[2] / 1000);
            normals.push(
                ...directionFrom(frame, [
                    primitive.normals[k],
                    primitive.normals[k + 1],
                    primitive.normals[k + 2]
                ])
            );
        }
        primitives.push({
            color: primitive.color,
            positions,
            normals,
            indices: primitive.indices
        });
    }
});

const RED: Color = [0.8, 0.1, 0.1, 1];
const ORANGE: Color = [1, 0.5, 0, 1];
const TIE: Color = [0.15, 0.15, 0.15, 1];

/** A tube of `radius` along `points`, in millimeters. */
function tube(points: Vec[], radius: number, color: Color): Primitive {
    const sides = 12;
    const positions: number[] = [];
    const normals: number[] = [];
    const indices: number[] = [];
    let side: Vec = [0, 0, 1];
    points.forEach((point, i) => {
        const along = unit(
            sub(
                points[Math.min(i + 1, points.length - 1)],
                points[Math.max(i - 1, 0)]
            )
        );
        if (Math.abs(dot(side, along)) > 0.9) side = [1, 0, 0];
        const u = unit(cross(along, side));
        const v = cross(along, u);
        side = v;
        for (let s = 0; s < sides; s++) {
            const angle = (2 * Math.PI * s) / sides;
            const normal = add(
                scale(u, Math.cos(angle)),
                scale(v, Math.sin(angle))
            );
            const p = add(point, scale(normal, radius));
            positions.push(p[0] / 1000, p[1] / 1000, p[2] / 1000);
            normals.push(...normal);
        }
        if (i === 0) return;
        for (let s = 0; s < sides; s++) {
            const a = (i - 1) * sides + s;
            const b = (i - 1) * sides + ((s + 1) % sides);
            indices.push(a, b, a + sides, b, b + sides, a + sides);
        }
    });
    return { color, positions, normals, indices };
}

const mateConnectors: MateConnector[] = [];
const meters = (v: Vec): Vec => scale(v, 1 / 1000);
for (const wire of routed) {
    wire.legs.forEach((leg, i) => {
        const broken = wire.problems.some((problem) => problem.leg === i);
        primitives.push(tube(leg, spec.diameter / 2, broken ? ORANGE : RED));
    });
    for (const tie of wire.ties) {
        primitives.push(
            tube(
                [
                    sub(tie.position, scale(tie.run, 2.5)),
                    add(tie.position, scale(tie.run, 2.5))
                ],
                spec.diameter / 2 + 1.5,
                TIE
            )
        );
    }
    const [start, end] = wire.ends;
    mateConnectors.push(
        {
            id: `${wire.label} power`,
            origin: meters(start.position),
            xAxis: anyPerpendicular(start.direction),
            zAxis: start.direction
        },
        {
            id: `PDH ${wire.channel}`,
            origin: meters(end.position),
            xAxis: anyPerpendicular(end.direction),
            zAxis: end.direction
        }
    );
}

function anyPerpendicular(z: Vec): Vec {
    return unit(cross(z, Math.abs(z[2]) < 0.9 ? [0, 0, 1] : [1, 0, 0]));
}

const bounds: [Vec, Vec] = [
    [Infinity, Infinity, Infinity],
    [-Infinity, -Infinity, -Infinity]
];
for (const { positions } of primitives) {
    for (let k = 0; k < positions.length; k++) {
        bounds[0][k % 3] = Math.min(bounds[0][k % 3], positions[k]);
        bounds[1][k % 3] = Math.max(bounds[1][k % 3], positions[k]);
    }
}
const mesh: PartMesh = {
    primitives,
    edges,
    mateConnectors,
    bounds,
    metallic: 0
};
const LEGS = ["Kraken to its tie", "between the ties", "PDH tie to PDH"];
const problems = routed.flatMap((wire) =>
    wire.problems.map(
        (problem) =>
            `${wire.label}: ${LEGS[problem.leg]} ${problem.reason.toLowerCase()}.`
    )
);
const page = pageMesh(
    mesh,
    problems.length
        ? { type: "WARNING", message: problems.join(" "), parameters: [] }
        : undefined
);
const entry: PageEntry = {
    key: "drivetrain",
    label: "Kraken power to the PDH",
    studio: "SDS Mk5n example drivetrain",
    target: "drivetrain",
    configuration: {},
    choices: routed.map((wire) => [
        wire.label,
        `${wire.channel}, ${(wire.length / 25.4).toFixed(1)} in${wire.problems.length ? ", doesn't fit" : ""}`
    ]),
    metadata: {
        parts: [{ name: "Drivetrain wiring" }],
        mateConnectors: mateConnectors.map(({ id, origin }) => ({
            id,
            origin
        })),
        bounds: { size: [0, 1, 2].map((a) => bounds[1][a] - bounds[0][a]) }
    },
    mesh: page
};
const { page: html, data } = partPage("Drivetrain wiring", [entry], {
    artifact: true
});
mkdirSync(values.out, { recursive: true });
writeFileSync(join(values.out, "index.html"), html);
writeFileSync(join(values.out, "parts.json"), data!);
for (const wire of routed) {
    console.log(
        `${wire.label} -> ${wire.channel}: ${(wire.length / 25.4).toFixed(1)} in${wire.problems.length ? ` (${wire.problems.map((p) => `${LEGS[p.leg]}: ${p.reason}`).join(", ")})` : ""}`
    );
}
console.log(`Wrote ${values.out}`);
