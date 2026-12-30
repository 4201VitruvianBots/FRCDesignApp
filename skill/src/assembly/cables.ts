import { type PageMesh, pageMesh } from "../../../fs/src/cli/page-mesh.ts";
import type { Color, PartMesh, Primitive } from "../../../fs/src/cli/part-mesh.ts";
import { PartsError } from "../library.ts";
import type { Units } from "./file.ts";
import { add, cross, dot, type Frame, norm, scale, sub, unit, type Vec3, WORLD } from "./frames.ts";
import type { Geometry } from "./geometry.ts";
import type { Assembly, Entry, Model, Part } from "./load.ts";
import { framesOf, type Held, type Position } from "./motion.ts";
import { eachFile } from "./names.ts";
import type { Operations, Wire, WireRoute } from "./operations.ts";
import type { Finding } from "./report.ts";
import { labelOf } from "./report.ts";
import { length } from "./world.ts";

/** A zip tie's width, and how far its band stands off the wire, in millimeters: Robot wire's. */
const TIE_WIDTH = 2.5;
const TIE_BAND = 1;
const SIDES = 12;
const NYLON: Color = [0.12, 0.12, 0.13, 1];

/** A routed wire. It's drawn where it runs at the start, in the robot's own axes. */
export interface CablePart extends Part {
    cable: CablePlace;
}

export interface CablePlace {
    id: string;
    /** The parts at its ends, and those its ties are on. */
    from: string;
    to: string;
    through: string[];
    wire: Wire;
    /** In millimeters. */
    length: number;
    /** What's between each pair of places it goes, first its start. */
    places: string[];
    problems: WireRoute["problems"];
    /** Whether any of its ends or ties moves, which it doesn't follow. */
    moves: boolean;
}

export function isCable(part: Part): part is CablePart {
    return "cable" in part;
}

/** Every routed wire, as a part where it runs, with its route's problems. */
export function cableParts(
    assembly: Pick<Assembly, "file" | "assemblies">,
    heldAt: (from: string, folder: string, reference: string) => Held[],
    start: Position,
    operations: Operations,
    modelOf: (key: string, make: () => Model) => Model,
    isDrawn: boolean
): CablePart[] {
    return eachFile(assembly).flatMap(({ file, folder }) =>
        Object.entries(file.cables ?? {}).map(([name, cable]): CablePart => {
            const id = folder + name;
            const one = (reference: string): Held => {
                const held = heldAt(id, folder, reference);
                if (held.length === 1) return held[0];
                throw new PartsError(`${id} goes to ${reference}, which is ${held.length} places. Name one, like ${reference}#1`);
            };
            const ends = [cable.from, ...(cable.through ?? []), cable.to].map(one);
            const [from, ...ties] = ends.map((held) => framesOf(held, start)[0]);
            const to = ties.pop()!;
            const wire = operations.wire(cable.wire, cable.gauge);
            const key = JSON.stringify(["cable", cable.wire, cable.gauge, from, ties, to]);
            let route: WireRoute | undefined;
            const model = modelOf(key, () => {
                route = operations.wireRoute(
                    { at: from.origin, along: from.z },
                    ties.map((tie) => ({ at: add(tie.origin, scale(tie.z, wire.conductor / 2)), run: tie.x, halfWidth: TIE_WIDTH / 2 })),
                    { at: to.origin, along: scale(to.z, -1) },
                    wire.bend
                );
                return cableModel(key, file.units, wire, route, from, ties, isDrawn);
            });
            route ??= (model as CableModel).route;
            const partOf = (reference: string) => folder + reference.replace(/[.#].*$/, "");
            const entry: Entry = { id, folder, entry: cable, units: file.units, model, connectors: new Map() };
            return {
                id,
                entry,
                model,
                cable: {
                    id,
                    from: partOf(cable.from),
                    to: partOf(cable.to),
                    through: (cable.through ?? []).map(partOf),
                    wire,
                    length: route.length,
                    places: [cable.from, ...(cable.through ?? []), cable.to].map((reference) => labelOf(partOf(reference))),
                    problems: route.problems,
                    moves: ends.some(({ joint }) => joint !== undefined)
                }
            };
        })
    );
}

/** Where a routed wire is: fixed in the robot's axes, as it's routed there. */
export const CABLE_PLACE: Held = { at: WORLD };

interface CableModel extends Model {
    route: WireRoute;
}

function cableModel(key: string, units: Units, wire: Wire, route: WireRoute, from: Frame, ties: Frame[], isDrawn: boolean): CableModel {
    const points = route.legs.flatMap((leg, i) => (i ? leg.slice(1) : leg));
    const conductors = alongside(points, from.x, wire);
    const tubes = conductors.map(({ line, color }) => tube(line, wire.conductor / 2, color));
    const bands = ties.map((tie) => {
        const across = wire.conductor + wire.spacing;
        const at = add(tie.origin, scale(tie.z, wire.conductor / 2));
        const half = scale(tie.x, TIE_WIDTH / 2);
        return tube([sub(at, half), add(at, half)], across / 2 + TIE_BAND, NYLON);
    });
    const gauge = wire.gauge ? `${wire.gauge} ` : "";
    return {
        key,
        name: `${gauge}${wire.name} wire, ${length(route.length, units)}`,
        isStandIn: false,
        massGrams: wire.gramsPerMm * route.length,
        geometry: geometryOfTubes(tubes),
        connectors: new Map(),
        taps: [],
        route,
        ...(isDrawn && { drawn: drawnOf([...tubes, ...bands]) })
    };
}

interface Tube {
    color: Color;
    /** Rings of points, and each point's way out, in millimeters. */
    rings: Vec3[][];
    normals: Vec3[][];
}

/** Each conductor's centerline: side by side across `side`, carried along the wire without twisting. */
function alongside(points: Vec3[], side: Vec3, wire: Wire): { line: Vec3[]; color: Color }[] {
    const tangents = points.map((_, i) => unit(sub(points[Math.min(i + 1, points.length - 1)], points[Math.max(i - 1, 0)])));
    let across = unit(sub(side, scale(tangents[0], dot(side, tangents[0]))));
    if (!Number.isFinite(across[0])) across = perpendicularTo(tangents[0]);
    const sides = tangents.map((tangent, i) => {
        if (i) across = transported(across, tangents[i - 1], tangent);
        return across;
    });
    const offsets = wire.colors.length === 2 ? [wire.spacing / 2, -wire.spacing / 2] : [0];
    return wire.colors.map((rgb, k) => ({
        line: points.map((point, i) => add(point, scale(sides[i], offsets[k]))),
        color: [...rgb, 1] as Color
    }));
}

/** `v` turned the least that takes direction `from` to `to`. */
function transported(v: Vec3, from: Vec3, to: Vec3): Vec3 {
    const axis = cross(from, to);
    const sin = norm(axis);
    if (sin < 1e-9) return v;
    const k = scale(axis, 1 / sin);
    const cos = dot(from, to);
    const turned = add(add(scale(v, cos), scale(cross(k, v), sin)), scale(k, dot(k, v) * (1 - cos)));
    return unit(sub(turned, scale(to, dot(turned, to))));
}

function perpendicularTo(v: Vec3): Vec3 {
    return unit(cross(v, Math.abs(v[2]) < 0.9 ? [0, 0, 1] : [1, 0, 0]));
}

function tube(line: Vec3[], radius: number, color: Color): Tube {
    const tangents = line.map((_, i) => unit(sub(line[Math.min(i + 1, line.length - 1)], line[Math.max(i - 1, 0)])));
    let u = perpendicularTo(tangents[0]);
    const rings: Vec3[][] = [];
    const normals: Vec3[][] = [];
    line.forEach((point, i) => {
        if (i) u = transported(u, tangents[i - 1], tangents[i]);
        const v = cross(tangents[i], u);
        const around = Array.from({ length: SIDES }, (_, s) => {
            const angle = (2 * Math.PI * s) / SIDES;
            return add(scale(u, Math.cos(angle)), scale(v, Math.sin(angle)));
        });
        normals.push(around);
        rings.push(around.map((normal) => add(point, scale(normal, radius))));
    });
    return { color, rings, normals };
}

/** Each quad between two rings, as two triangles: corner indices of ring `i - 1` and `i`. */
function quads(count: number): [number, number][][] {
    const out: [number, number][][] = [];
    for (let i = 1; i < count; i++) {
        for (let s = 0; s < SIDES; s++) {
            const t = (s + 1) % SIDES;
            out.push(
                [
                    [i - 1, s],
                    [i - 1, t],
                    [i, s]
                ],
                [
                    [i - 1, t],
                    [i, t],
                    [i, s]
                ]
            );
        }
    }
    return out;
}

function geometryOfTubes(tubes: Tube[]): Geometry {
    const triangles: number[] = [];
    const normals: number[] = [];
    const least: Vec3 = [Infinity, Infinity, Infinity];
    const most: Vec3 = [-Infinity, -Infinity, -Infinity];
    for (const { rings } of tubes) {
        for (const triangle of quads(rings.length)) {
            const [a, b, c] = triangle.map(([i, s]) => rings[i][s]);
            triangles.push(...a, ...b, ...c);
            normals.push(...unit(cross(sub(b, a), sub(c, a))));
            for (const point of [a, b, c]) {
                for (let axis = 0; axis < 3; axis++) {
                    least[axis] = Math.min(least[axis], point[axis]);
                    most[axis] = Math.max(most[axis], point[axis]);
                }
            }
        }
    }
    return {
        mesh: { triangles: new Float64Array(triangles), normals: new Float64Array(normals) },
        holes: [],
        shanks: [],
        bounds: [least, most]
    };
}

function drawnOf(tubes: Tube[]): { mesh: PartMesh; page: PageMesh } {
    const primitives: Primitive[] = tubes.map(({ color, rings, normals }) => ({
        color,
        positions: rings.flat().flatMap((point) => point.map((value) => value / 1000)),
        normals: normals.flat().flat(),
        indices: quads(rings.length).flatMap((triangle) => triangle.map(([i, s]) => i * SIDES + s))
    }));
    const all = primitives.flatMap(({ positions }) => positions);
    const bounds = [0, 1, 2].map((axis) => {
        const values = all.filter((_, k) => k % 3 === axis);
        return [values.reduce((a, b) => Math.min(a, b), Infinity), values.reduce((a, b) => Math.max(a, b), -Infinity)];
    });
    const mesh: PartMesh = {
        primitives,
        edges: [],
        mateConnectors: [],
        bounds: [bounds.map(([low]) => low) as Vec3, bounds.map(([, high]) => high) as Vec3],
        metallic: 0
    };
    return { mesh, page: pageMesh(mesh) };
}

/** Each wire that doesn't fit where it's routed, or doesn't follow what it's on as that moves. */
export function checkCables({ parts, file }: Pick<Assembly, "parts" | "file">, findings: Finding[]): void {
    for (const { cable } of parts.filter(isCable)) {
        const own = labelOf(cable.id);
        for (const { leg, reason } of cable.problems) {
            const between = `between ${cable.places[leg]} and ${cable.places[leg + 1]}`;
            findings.push({
                check: "wire-route",
                severity: "error",
                parts: [cable.id],
                message:
                    reason === "OVERLAP"
                        ? `${own} has no room to bend ${between}.`
                        : reason === "LOOPS"
                          ? `${own} has to loop around ${between}.`
                          : `${own} can't be routed ${between}.`,
                fix: `Move or turn a zip tie ${between}, or leave ${length(2 * cable.wire.bend, file.units)} to bend in.`,
                inFile: "Change its through, or where those ties are"
            });
        }
        if (cable.moves) {
            findings.push({
                check: "wire-route",
                severity: "warning",
                parts: [cable.id],
                message: `${own} goes to something that moves, so it's only drawn where it starts.`,
                fix: "Run it through an energy chain, or with slack where it moves."
            });
        }
    }
}
