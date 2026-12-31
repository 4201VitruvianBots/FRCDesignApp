import { type PageMesh, pageMesh } from "../../../fs/src/cli/page-mesh.ts";
import type {
    Color,
    PartMesh,
    Primitive
} from "../../../fs/src/cli/part-mesh.ts";
import { PartsError } from "../library.ts";
import type { Units } from "./file.ts";
import {
    add,
    cross,
    dot,
    type Frame,
    frame,
    norm,
    scale,
    sub,
    unit,
    type Vec3,
    WORLD
} from "./frames.ts";
import type { Geometry } from "./geometry.ts";
import type { Assembly, Entry, Model, Part } from "./load.ts";
import { framesOf, type Held, type Position } from "./motion.ts";
import { eachFile } from "./names.ts";
import type { Operations, Wire, WireRoute } from "./operations.ts";
import { type Finding, labelOf } from "./report.ts";
import { MM_IN } from "./shapes.ts";
import { length } from "./world.ts";

/** A zip tie's width, and how far its band stands off the wire, in millimeters: Robot wire's. */
const TIE_WIDTH = 2.5;
// Off the plate by a hair, so that touching it is not overlapping it
const LIFT = 0.3;
const TIE_BAND = 1;
/** How far a wire runs straight through a drilled hole, in millimeters. */
const HOLE_RUN = 3;
/** Between wires side by side in a zip tie, in millimeters. */
const BUNDLE_GAP = 0.3;
const SIDES = 12;
/** What the two halves of a pair of terminals are named after it, such as `powerPositive`, a wire's first color first. */
const HALVES = [
    ["Positive", "Negative"],
    ["High", "Low"]
];
/** How far out from a pair of terminals its wires come together, for how far apart they are. */
const FAN = 0.6;
const LEAST_FAN = 6;
const FAN_STEPS = 12;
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
    /** Where its middle runs, in the robot's axes, in millimeters. */
    line: Vec3[];
    /** The holes it's drawn through that it's too wide for, by what they're in. */
    tight: { place: string; width: number; diameter: number }[];
    /** The zip ties it's first in that hold more than fit between their holes, in millimeters. */
    crowded: { place: string; width: number; across: number }[];
    /** Its half of its joint's connector, in the robot's axes. */
    housing?: { id: string; part: Housing; at: Frame; on: string };
    /** Its joint: whether another wire plugs into it, or it into another's, and whether the two halves match. */
    plug?: {
        kind: JointKind;
        isPlugged: boolean;
        mate?: string;
        isMatched: boolean;
    };
}

type JointKind = "powerpole" | "molex-sl" | "ethernet" | "sb120";

/** A library part, or a model exported from FRCDesignLib, given where its own axes sit in the half's. */
export type Housing =
    | string
    | {
          model: string;
          at: Frame;
          buy: {
              name: string;
              vendor: string;
              partNumber: string;
              url: string;
          };
          massLb: number;
          color: string;
      };

/**
 * Each joint's connector: its name, and the library part each side's half is, drawn from where they meet to `half`
 * millimeters back, where its wires go in, resting `lift` above what its wire is tied to. Single wires go in
 * `spacing` apart, positive to the joint's +X. One the library hasn't is drawn as a sleeve.
 */
const JOINTS: Record<
    JointKind,
    {
        name: string;
        part?: Housing;
        half: number;
        lift: number;
        spacing: number;
        color?: Color;
    }
> = {
    powerpole: {
        name: "Anderson Powerpole",
        part: "electronics/powerpolePair",
        half: 20.6,
        lift: 3.95,
        spacing: 7.92
    },
    "molex-sl": {
        name: "Molex SL connector",
        part: "electronics/molexSl",
        half: 11.7,
        lift: 2.65,
        spacing: 2.54
    },
    ethernet: {
        name: "Ethernet coupler",
        half: 22.5,
        lift: 9,
        spacing: 0,
        color: [0.85, 0.85, 0.85, 1]
    },
    // FRCDesignLib's Battery Connector, in Control System
    sb120: {
        name: "SB120",
        part: {
            model: "sb120",
            at: frame([0, -10.31, 24.71], [0, 1, 0], [-1, 0, 0]),
            buy: {
                name: "SB120 Connector",
                vendor: "AndyMark",
                partNumber: "am-3858",
                url: "https://andymark.com/products/sb120-anderson-powerpole-4-gauge-connector-with-contacts"
            },
            // AndyMark's, with its contacts
            massLb: 0.2,
            color: "#c8102e"
        },
        half: 52.4,
        lift: 10.31,
        spacing: 24.2
    }
};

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
    const files = eachFile(assembly);
    /** What a reference names: its part as its file has it, and the connector's name. */
    const named = (reference: string) => {
        const [path, connector = ""] = reference.split(".");
        const slash = path.lastIndexOf("/");
        const inside = files.find(
            ({ folder }) => folder === path.slice(0, slash + 1)
        );
        return {
            entry: inside?.file.parts[path.slice(slash + 1)],
            word: connector.split("#")[0],
            mm: inside ? MM_IN[inside.file.units] : 1
        };
    };
    /** How wide the opening a reference names is, where it isn't a zip tie, in millimeters. */
    const openingOf = (reference: string): number | undefined => {
        const { entry, word, mm } = named(reference);
        const opening = entry?.connectors?.[word]?.hole;
        if (opening) return opening.diameter * mm;
        if (!entry || !("shape" in entry)) return undefined;
        if (
            (entry.shape === "plate" || entry.shape === "tube") &&
            entry.ties?.[word]
        )
            return undefined;
        const holes = ("holes" in entry ? entry.holes : undefined) as
            | Record<string, { diameter: number }>
            | undefined;
        return holes?.[word] && holes[word].diameter * mm;
    };
    /** A zip tie's `across`, in millimeters. */
    const acrossOf = (reference: string): number | undefined => {
        const { entry, word, mm } = named(reference);
        if (!entry || !("shape" in entry)) return undefined;
        if (entry.shape !== "plate" && entry.shape !== "tube") return undefined;
        const tie = entry.ties?.[word];
        return tie && tie.across * mm;
    };
    /** What a zip tie at a part's own connector goes around. */
    const ribOf = (reference: string): Band["rib"] => {
        const { entry, word, mm } = named(reference);
        const rib = entry?.connectors?.[word]?.tie;
        return (
            rib && {
                across: rib.across * mm,
                thickness: rib.thickness * mm,
                turn: ((rib.turn ?? 0) * Math.PI) / 180
            }
        );
    };
    const laid = files.flatMap(({ file, folder }) =>
        Object.entries(file.cables ?? {}).map(([name, cable]) => {
            const id = folder + name;
            const one = (reference: string): Held => {
                const held = heldAt(id, folder, reference);
                if (held.length === 1) return held[0];
                throw new PartsError(
                    `${id} goes to ${reference}, which is ${held.length} places. Name one, like ${reference}#1`
                );
            };
            /** Where a wire's end is, and where its conductors come from where they're two terminals. */
            const endAt = (reference: string): End => {
                const { entry, word } = named(folder + reference);
                const joins = entry?.connectors?.[word]?.joins;
                const [path] = reference.split(".");
                const pair = halvesOf(
                    joins ? `${path}.${joins}` : reference,
                    one
                );
                if (!pair) {
                    const held = one(reference);
                    return { held: [held], at: framesOf(held, start)[0] };
                }
                const [first, second] = pair.map(
                    (held) => framesOf(held, start)[0]
                );
                if (cable.conductor) {
                    return {
                        held: pair,
                        at: cable.conductor === "positive" ? first : second
                    };
                }
                const apart = sub(first.origin, second.origin);
                if (joins) {
                    const { origin, z } = framesOf(one(reference), start)[0];
                    return {
                        held: pair,
                        at: frame(origin, z, apart),
                        fan: [first, second]
                    };
                }
                const out = unit(add(first.z, second.z));
                const middle = add(second.origin, scale(apart, 0.5));
                const reach = Math.max(norm(apart) * FAN, LEAST_FAN);
                return {
                    held: pair,
                    at: frame(add(middle, scale(out, reach)), out, apart),
                    fan: [first, second]
                };
            };
            const plugsInto =
                cable.to?.endsWith(".joint") &&
                folder + cable.to.slice(0, -".joint".length);
            const fromEnd = endAt(cable.from);
            const toEnd = cable.to && !plugsInto ? endAt(cable.to) : undefined;
            const tied = (cable.through ?? []).map(one);
            const from = fromEnd.at;
            const ties = tied.map((held) => framesOf(held, start)[0]);
            if (!cable.to) {
                if (!cable.joint) {
                    throw new PartsError(
                        `${id} needs a to, or a joint to end in`
                    );
                }
            }
            const pair = operations.wire(cable.wire, cable.gauge);
            const wire = cable.conductor
                ? {
                      ...pair,
                      colors: [
                          pair.colors[cable.conductor === "positive" ? 0 : 1]
                      ],
                      gramsPerMm: pair.gramsPerMm / pair.colors.length
                  }
                : pair;
            const through = (cable.through ?? []).map(
                (reference) => folder + reference
            );
            const holes = through.map(openingOf);
            return {
                id,
                file,
                folder,
                cable,
                ends: [...fromEnd.held, ...tied, ...(toEnd?.held ?? [])],
                from,
                ties,
                own: toEnd?.at,
                fans: [fromEnd.fan, toEnd?.fan],
                plugsInto: plugsInto || undefined,
                wire,
                through,
                holes
            };
        })
    );
    // A joint is `slack` past the last tie, the way the wire leaves it: its Z, out of the joint, that way
    const jointOf = ({
        cable,
        file,
        from,
        ties,
        holes,
        wire
    }: (typeof laid)[number]) => {
        const last = ties.at(-1);
        if (!last) {
            const slack = (cable.slack ?? 2) * MM_IN[file.units];
            return frame(
                add(from.origin, scale(from.z, slack)),
                from.z,
                cross([0, 0, 1], from.z)
            );
        }
        const isHole = Boolean(holes.at(-1));
        const before = ties.at(-2) ?? from;
        const run = isHole ? last.z : last.x;
        const way = scale(
            run,
            Math.sign(dot(run, sub(last.origin, before.origin))) || 1
        );
        const at = isHole
            ? last.origin
            : add(last.origin, scale(last.z, wire.conductor / 2 + LIFT));
        const slack = (cable.slack ?? 2) * MM_IN[file.units];
        const up = isHole ? ([0, 0, 1] as Vec3) : last.z;
        return frame(add(at, scale(way, slack)), way, cross(up, way));
    };
    // Where a conductor's contact sits across its connector
    const sign = (conductor?: string) =>
        conductor === "positive" ? 1 : conductor === "negative" ? -1 : 0;
    const joints = new Map(
        laid
            .filter(({ cable }) => !cable.to)
            .map((each) => [each.id, jointOf(each)])
    );
    // Which wire's joint each goes into, and whether from that wire's own side: a wire may name any other in the joint
    const sideOf = (
        id: string,
        seen: string[] = []
    ): { root: string; near: boolean } => {
        const each = laid.find((other) => other.id === id);
        if (!each?.cable.joint || seen.includes(id))
            return { root: id, near: true };
        if (!each.plugsInto) return { root: id, near: true };
        const named = sideOf(each.plugsInto, [...seen, id]);
        return {
            root: named.root,
            near: each.cable.beside ? named.near : !named.near
        };
    };
    const plugged = new Set(
        laid.flatMap(({ id }) => {
            const { root, near } = sideOf(id);
            return near ? [] : [root];
        })
    );
    const resolved = laid.map((each) => {
        const { id, cable, own, plugsInto } = each;
        let to: Frame;
        const { root, near: isNear } = sideOf(id);
        const joint = joints.get(root);
        if (own) to = own;
        else if (!joint) {
            throw new PartsError(
                `${id} plugs into ${cable.to}, but ${plugsInto} is no wire that ends in a joint`
            );
        } else {
            // Its wire goes in the back of its half, the other half's from the far side
            const { half, spacing } = JOINTS[cable.joint!];
            // Its contact, beside the wire that placed the joint
            const placer = laid.find((other) => other.id === root)!;
            const side =
                ((sign(cable.conductor) - sign(placer.cable.conductor)) *
                    spacing) /
                2;
            const near = isNear ? -1 : 1;
            to = frame(
                add(
                    add(joint.origin, scale(joint.z, near * half)),
                    scale(joint.x, side)
                ),
                scale(joint.z, near),
                joint.x
            );
        }
        const mate =
            plugsInto && laid.find(({ id: other }) => other === plugsInto);
        const isMatched =
            !mate ||
            (mate.cable.joint === cable.joint &&
                mate.cable.wire === cable.wire &&
                mate.wire.gauge === each.wire.gauge);
        // Its end rests where the joint does, on what the other half is tied to last
        const restsOn = mate ? mate.through.slice(-1) : [];
        return {
            ...each,
            to,
            root,
            isNear,
            restsOn,
            plug: cable.joint && {
                kind: cable.joint,
                isPlugged: plugged.has(root),
                mate: plugsInto,
                isMatched
            }
        };
    });

    const keyOf = (tie: Frame) =>
        tie.origin.map((each) => each.toFixed(1)).join();
    const keys = resolved.map(({ ties }) => ties.map(keyOf));
    const trunk = trunksOf(resolved, keys);

    // Wires through one zip tie or hole lie side by side in it, each on the side it comes from and goes to
    const bundles = new Map<string, { at: number; tie: number }[]>();
    resolved.forEach(({ ties }, at) =>
        ties.forEach((_, i) => {
            const key = keys[at][i];
            if (trunk.nodes.has(key)) return;
            bundles.set(key, [...(bundles.get(key) ?? []), { at, tie: i }]);
        })
    );
    const offsets = resolved.map(({ ties }) => ties.map(() => 0));
    const bands = resolved.map(() => [] as Band[]);
    const crowded = resolved.map(
        () => [] as { place: string; width: number; across: number }[]
    );
    const tight = resolved.map(
        () => [] as { place: string; width: number; diameter: number }[]
    );
    for (const members of bundles.values()) {
        const [{ at: owner, tie: i }] = members;
        const first = resolved[owner];
        const tie = first.ties[i];
        const hole = first.holes[i];
        const side = canonical(hole ? tie.x : cross(tie.z, tie.x));
        const along = ({ at, tie: k }: { at: number; tie: number }) => {
            const points = [
                resolved[at].from,
                ...resolved[at].ties,
                resolved[at].to
            ].map(({ origin }) => dot(sub(origin, tie.origin), side));
            const ends = points[0] + points[points.length - 1];
            return points[k] + points[k + 2] + ends / 100;
        };
        const sorted = [...members].sort(
            (a, b) => along(a) - along(b) || a.at - b.at
        );
        const widths = sorted.map(({ at }) => widthOf(resolved[at].wire));
        const width =
            widths.reduce((a, b) => a + b, 0) +
            BUNDLE_GAP * (widths.length - 1);
        let past = -width / 2;
        sorted.forEach(({ at, tie: k }, n) => {
            offsets[at][k] = dot(
                scale(side, past + widths[n] / 2),
                hole ? tie.x : cross(tie.z, tie.x)
            );
            past += widths[n] + BUNDLE_GAP;
        });
        const place = labelOf(first.through[i].replace(/[.#].*$/, ""));
        if (hole) {
            // A hole through both walls is named at each
            const isBack =
                i > 0 &&
                first.holes[i - 1] &&
                first.through[i - 1].replace(/[.#].*$/, "") ===
                    first.through[i].replace(/[.#].*$/, "");
            const diameter = hole;
            if (!isBack && width > diameter) {
                tight[owner].push({ place, width, diameter });
            }
            continue;
        }
        const height = Math.max(
            ...sorted.map(({ at }) => resolved[at].wire.conductor)
        );
        bands[owner].push({
            tie,
            width,
            height,
            rib: ribOf(first.through[i])
        });
        const across = acrossOf(first.through[i]);
        if (across !== undefined && width > across + 0.01) {
            crowded[owner].push({ place, width, across });
        }
    }

    // A joint sits beside the others from its tie, as its wire does in it
    const shifts = new Map(
        resolved.flatMap(({ id, cable, ties, holes }, at) => {
            const i = ties.length - 1;
            if (cable.to || i < 0) return [];
            const tie = ties[i];
            const side = holes[i] ? tie.x : cross(tie.z, tie.x);
            return [[id, scale(side, offsets[at][i])] as const];
        })
    );
    resolved.forEach((each) => {
        const shift = shifts.get(each.root);
        if (shift) each.to = { ...each.to, origin: add(each.to.origin, shift) };
    });
    // Each side's half of a joint's connector, resting on what its wire is tied to
    const housings = new Map(
        resolved.flatMap(({ id, cable, ties, holes, wire }) => {
            if (cable.to || !cable.joint) return [];
            const { part, lift, spacing } = JOINTS[cable.joint];
            const joint = joints.get(id)!;
            const last = ties.at(-1);
            const rest =
                last && !holes.at(-1)
                    ? scale(last.z, lift - wire.conductor / 2)
                    : ([0, 0, 0] as Vec3);
            const at = add(
                add(joint.origin, shifts.get(id) ?? [0, 0, 0]),
                add(
                    rest,
                    scale(joint.x, (-sign(cable.conductor) * spacing) / 2)
                )
            );
            return part
                ? [[id, { part, at: frame(at, joint.z, joint.x) }] as const]
                : [];
        })
    );

    for (const node of trunk.nodes.values()) {
        const [owner, i] = node.first;
        const first = resolved[owner];
        const place = labelOf(first.through[i].replace(/[.#].*$/, ""));
        if (node.isHole) {
            const hole = first.holes[i]!;
            const isBack =
                i > 0 &&
                first.holes[i - 1] &&
                first.through[i - 1].replace(/[.#].*$/, "") ===
                    first.through[i].replace(/[.#].*$/, "");
            const diameter = hole;
            const width = Math.max(node.width, node.height);
            if (!isBack && width > diameter) {
                tight[owner].push({ place, width, diameter });
            }
            continue;
        }
        bands[owner].push({
            tie: first.ties[i],
            width: node.width,
            height: node.height,
            rib: ribOf(first.through[i])
        });
        const across = acrossOf(first.through[i]);
        if (across !== undefined && node.width > across + 0.01) {
            crowded[owner].push({ place, width: node.width, across });
        }
    }

    return resolved.map(
        (
            {
                id,
                file,
                folder,
                cable,
                ends,
                from,
                ties,
                to,
                fans,
                wire,
                holes,
                plug,
                restsOn,
                plugsInto,
                root,
                isNear
            },
            at
        ): CablePart => {
            const own = cable.joint ? housings.get(root) : undefined;
            const housing =
                own && !cable.beside
                    ? {
                          id: `${id} ${JOINTS[cable.joint!].name}`,
                          part: own.part,
                          // Each half's body runs back from where they meet, toward its own wires
                          at: frame(
                              own.at.origin,
                              scale(own.at.z, isNear ? -1 : 1),
                              own.at.x
                          ),
                          // What holds its wire last
                          on: (cable.through?.at(-1) ?? cable.from).replace(
                              /[.#].*$/,
                              ""
                          )
                      }
                    : undefined;
            const reaches =
                own &&
                (housing?.id ?? `${plugsInto} ${JOINTS[cable.joint!].name}`);
            const mounts = ties.map((tie, i) =>
                holes[i]
                    ? {
                          at: add(tie.origin, scale(tie.x, offsets[at][i])),
                          run: tie.z,
                          halfWidth: HOLE_RUN / 2
                      }
                    : {
                          at: add(
                              add(
                                  tie.origin,
                                  scale(tie.z, wire.conductor / 2 + LIFT)
                              ),
                              scale(cross(tie.z, tie.x), offsets[at][i])
                          ),
                          run: tie.x,
                          halfWidth: TIE_WIDTH / 2
                      }
            );
            const route = routeOf(
                operations,
                trunk,
                at,
                keys[at],
                wire,
                { at: from.origin, along: from.z },
                mounts,
                { at: to.origin, along: scale(to.z, -1) }
            );
            const key = `cable ${cable.wire} ${cable.gauge} ${cable.joint} ${hashOf(
                JSON.stringify(
                    [route.legs, bands[at], fans],
                    (_, v: unknown) =>
                        typeof v === "number" ? Math.round(v * 100) : v
                )
            )}`;
            const model = modelOf(key, () =>
                cableModel(
                    key,
                    file.units,
                    wire,
                    route,
                    from,
                    ties,
                    holes.map(Boolean),
                    to,
                    fans,
                    bands[at],
                    plug && !plug.mate && !JOINTS[plug.kind].part
                        ? plug.kind
                        : undefined,
                    isDrawn
                )
            ) as CableModel;
            const partOf = (reference: string) =>
                folder + reference.replace(/[.#].*$/, "");
            const entry: Entry = {
                id,
                folder,
                entry: cable,
                units: file.units,
                model,
                connectors: new Map()
            };
            return {
                id,
                entry,
                model,
                cable: {
                    id,
                    from: partOf(cable.from),
                    to: reaches ?? (cable.to ? partOf(cable.to) : id),
                    through: [
                        ...(cable.through ?? []).map(partOf),
                        ...restsOn.map((reference) =>
                            reference.replace(/[.#].*$/, "")
                        )
                    ],
                    wire,
                    length: model.length,
                    places: [
                        ...[cable.from, ...(cable.through ?? [])].map(
                            (reference) => labelOf(partOf(reference))
                        ),
                        cable.to
                            ? labelOf(partOf(cable.to))
                            : `its ${JOINTS[cable.joint!].name}`
                    ],
                    problems: route.problems,
                    moves: ends.some(({ joint }) => joint !== undefined),
                    line: route.legs.flatMap((leg, i) =>
                        i ? leg.slice(1) : leg
                    ),
                    tight: tight[at],
                    crowded: crowded[at],
                    plug,
                    housing
                }
            };
        }
    );
}

interface Laid {
    from: Frame;
    ties: Frame[];
    to: Frame;
    wire: Wire;
    holes: unknown[];
}

/** Where wires that run together between two ties are tied: they're one round bundle there. */
interface TrunkNode {
    center: Vec3;
    run: Vec3;
    side: Vec3;
    up: Vec3;
    isHole: boolean;
    /** Each wire's middle, across and up from `center`, by `cable:tie`. */
    slots: Map<string, [number, number]>;
    width: number;
    height: number;
    /** The first wire in it, and which of its ties this is. */
    first: [number, number];
}

interface Trunks {
    nodes: Map<string, TrunkNode>;
    /** Between two nodes that two or more wires run between, by `edgeOf`. */
    edges: Map<string, { a: string; b: string; bend: number }>;
}

const edgeOf = (a: string, b: string) => (a < b ? `${a}|${b}` : `${b}|${a}`);

/** The stretches that two or more wires run along together, from tie to tie, and where each wire lies in them. */
function trunksOf(laid: Laid[], keys: string[][]): Trunks {
    const counts = new Map<string, { a: string; b: string; at: Set<number> }>();
    keys.forEach((each, at) =>
        each.forEach((key, i) => {
            const next = each[i + 1];
            if (next === undefined || next === key) return;
            const edge = edgeOf(key, next);
            const [a, b] = key < next ? [key, next] : [next, key];
            const counted = counts.get(edge) ?? { a, b, at: new Set() };
            counted.at.add(at);
            counts.set(edge, counted);
        })
    );
    const edges: Trunks["edges"] = new Map();
    for (const [edge, { a, b, at }] of counts) {
        if (at.size < 2) continue;
        const bend = Math.max(...[...at].map((k) => laid[k].wire.bend));
        edges.set(edge, { a, b, bend });
    }
    const isKept = (a: string, b: string) => edges.has(edgeOf(a, b));
    const members = new Map<string, [number, number][]>();
    for (const { a, b } of edges.values()) {
        members.set(a, []);
        members.set(b, []);
    }
    keys.forEach((each, at) =>
        each.forEach((key, i) => members.get(key)?.push([at, i]))
    );

    const nodes: Trunks["nodes"] = new Map();
    const order = [...members.entries()].sort(
        ([, a], [, b]) => b.length - a.length
    );
    for (const [key, list] of order) {
        const [owner, i] = list[0];
        const tie = laid[owner].ties[i];
        const isHole = Boolean(laid[owner].holes[i]);
        const run = isHole ? tie.z : tie.x;
        const flat: Vec3 = sub([0, 0, 1], scale(run, run[2]));
        const up = isHole ? (norm(flat) > 0.1 ? unit(flat) : tie.x) : tie.z;
        const side = cross(up, run);
        const circles = list.map(([at, k]) => {
            const { from, ties, to, wire } = laid[at];
            const points = [from, ...ties, to].map(({ origin }) => origin);
            let back = k;
            while (back > 0 && isKept(keys[at][back - 1], keys[at][back]))
                back--;
            let ahead = k;
            while (
                ahead < ties.length - 1 &&
                isKept(keys[at][ahead], keys[at][ahead + 1])
            )
                ahead++;
            const lean = [points[back], points[ahead + 2]]
                .map((point) => dot(unit(sub(point, tie.origin)), side))
                .reduce((x, y) => x + y, 0);
            const known = [k - 1, k + 1]
                .map((j) => {
                    const near = nodes.get(keys[at][j]);
                    const slot = near?.slots.get(`${at}:${j}`);
                    return (
                        near &&
                        slot && [
                            slot[0] * Math.sign(dot(near.side, side) || 1),
                            slot[1]
                        ]
                    );
                })
                .find(Boolean);
            return {
                id: `${at}:${k}`,
                lean,
                radius: (widthOf(wire) + BUNDLE_GAP) / 2,
                at: known ?? [0, 0]
            };
        });
        const area = circles.reduce((sum, { radius }) => sum + radius ** 2, 0);
        // Pulled to the side each wire goes to, less where a hole holds them together
        const reach = Math.sqrt(area / 0.8) * (isHole ? 0.1 : 0.35);
        circles.forEach((circle, n) => {
            if (circle.at[0] || circle.at[1]) return;
            const angle = n * 2.4;
            circle.at = [
                circle.lean * reach + Math.cos(angle) * 0.01,
                Math.sin(angle) * 0.01
            ];
        });
        for (let pass = 0; pass < 400; pass++) {
            if (pass < 300) {
                for (const circle of circles) {
                    const goal = [circle.lean * reach, 0];
                    circle.at = [
                        circle.at[0] + (goal[0] - circle.at[0]) * 0.05,
                        circle.at[1] + (goal[1] - circle.at[1]) * 0.15
                    ];
                }
            }
            for (let m = 0; m < circles.length; m++) {
                for (let n = m + 1; n < circles.length; n++) {
                    const [p, q] = [circles[m], circles[n]];
                    const du = q.at[0] - p.at[0];
                    const dv = q.at[1] - p.at[1];
                    const apart = Math.hypot(du, dv) || 1e-6;
                    const overlap = p.radius + q.radius - apart;
                    if (overlap <= 0) continue;
                    const [eu, ev] = [du / apart, dv / apart];
                    p.at = [
                        p.at[0] - (eu * overlap) / 2,
                        p.at[1] - (ev * overlap) / 2
                    ];
                    q.at = [
                        q.at[0] + (eu * overlap) / 2,
                        q.at[1] + (ev * overlap) / 2
                    ];
                }
            }
        }
        const lows = circles.map(({ at, radius }) => [
            at[0] - radius,
            at[1] - radius
        ]);
        const highs = circles.map(({ at, radius }) => [
            at[0] + radius,
            at[1] + radius
        ]);
        const [u0, v0] = [0, 1].map((d) => Math.min(...lows.map((l) => l[d])));
        const [u1, v1] = [0, 1].map((d) => Math.max(...highs.map((h) => h[d])));
        const [width, height] = [u1 - u0, v1 - v0];
        const [mu, mv] = [(u0 + u1) / 2, (v0 + v1) / 2];
        nodes.set(key, {
            center: isHole
                ? tie.origin
                : add(tie.origin, scale(up, height / 2 + LIFT)),
            run,
            side,
            up,
            isHole,
            slots: new Map(
                circles.map(({ id, at }) => [id, [at[0] - mu, at[1] - mv]])
            ),
            width: width - BUNDLE_GAP,
            height: height - BUNDLE_GAP,
            first: [owner, i]
        });
    }
    return { nodes, edges };
}

const routes = new Map<string, WireRoute>();

function routeOnce(
    operations: Operations,
    start: { at: Vec3; along: Vec3 },
    mounts: { at: Vec3; run: Vec3; halfWidth: number }[],
    end: { at: Vec3; along: Vec3 },
    bend: number
): WireRoute {
    const key = JSON.stringify([start, mounts, end, bend], (_, v: unknown) =>
        typeof v === "number" ? Math.round(v * 1000) : v
    );
    let route = routes.get(key);
    if (!route) {
        route = operations.wireRoute(start, mounts, end, bend);
        routes.set(key, route);
    }
    return route;
}

/** A wire's route: on its own between its ends and the bundles it joins, and in its place in each bundle. */
function routeOf(
    operations: Operations,
    trunk: Trunks,
    at: number,
    keys: string[],
    wire: Wire,
    start: { at: Vec3; along: Vec3 },
    mounts: { at: Vec3; run: Vec3; halfWidth: number }[],
    end: { at: Vec3; along: Vec3 }
): WireRoute {
    const n = mounts.length;
    const points = [start.at, ...mounts.map(({ at }) => at), end.at];
    const nodeAt = (i: number) => trunk.nodes.get(keys[i]);
    const slotAt = (i: number): Vec3 => {
        const node = nodeAt(i)!;
        const [u, v] = node.slots.get(`${at}:${i}`)!;
        return add(add(node.center, scale(node.side, u)), scale(node.up, v));
    };
    const travelAt = (i: number): Vec3 => {
        const { run } = nodeAt(i)!;
        return scale(
            run,
            Math.sign(dot(run, sub(points[i + 2], points[i]))) || 1
        );
    };
    const isTrunk = (s: number) =>
        s >= 1 && s <= n - 1 && trunk.edges.has(edgeOf(keys[s - 1], keys[s]));
    const legs: Vec3[][] = [];
    const problems: WireRoute["problems"] = [];
    let s = 0;
    while (s <= n) {
        if (isTrunk(s)) {
            const edge = trunk.edges.get(edgeOf(keys[s - 1], keys[s]))!;
            const [a, b] = [trunk.nodes.get(edge.a)!, trunk.nodes.get(edge.b)!];
            const way = sub(b.center, a.center);
            const [signA, signB] = [a, b].map(
                ({ run }) => Math.sign(dot(run, way)) || 1
            );
            const route = routeOnce(
                operations,
                { at: a.center, along: scale(a.run, signA) },
                [],
                { at: b.center, along: scale(b.run, signB) },
                edge.bend
            );
            const isForward = keys[s - 1] === edge.a;
            const [ia, ib] = isForward ? [s - 1, s] : [s, s - 1];
            const [ua, va] = a.slots.get(`${at}:${ia}`)!;
            const [ub, vb] = b.slots.get(`${at}:${ib}`)!;
            const line = route.legs.flatMap((leg, i) =>
                i ? leg.slice(1) : leg
            );
            const runs = line.map((_, j) =>
                j ? norm(sub(line[j], line[j - 1])) : 0
            );
            const total = runs.reduce((x, y) => x + y, 0) || 1;
            let gone = 0;
            const placed = line.map((point, j) => {
                gone += runs[j];
                const t = gone / total;
                const tangent = unit(
                    sub(
                        line[Math.min(j + 1, line.length - 1)],
                        line[Math.max(j - 1, 0)]
                    )
                );
                const up = unit(add(scale(a.up, 1 - t), scale(b.up, t)));
                const side = unit(cross(up, tangent));
                const lifted = cross(tangent, side);
                const u = ua * signA * (1 - t) + ub * signB * t;
                const v = va * (1 - t) + vb * t;
                return add(add(point, scale(side, u)), scale(lifted, v));
            });
            legs[s] = isForward ? placed : placed.reverse();
            if (route.problems.length) {
                problems.push({ leg: s, reason: route.problems[0].reason });
            }
            s++;
            continue;
        }
        let e = s;
        while (e + 1 <= n && !nodeAt(e)) e++;
        const route = routeOnce(
            operations,
            s === 0 ? start : { at: slotAt(s - 1), along: travelAt(s - 1) },
            mounts.slice(s, e),
            e === n ? end : { at: slotAt(e), along: travelAt(e) },
            wire.bend
        );
        route.legs.forEach((leg, i) => (legs[s + i] = leg));
        problems.push(
            ...route.problems.map((problem) => ({
                ...problem,
                leg: problem.leg + s
            }))
        );
        s = e + 1;
    }
    const length = legs
        .flatMap((leg) => leg.map((p, j) => (j ? norm(sub(p, leg[j - 1])) : 0)))
        .reduce((x, y) => x + y, 0);
    return { length, legs, problems };
}

function hashOf(text: string): string {
    let hash = 0x811c9dc5;
    for (let i = 0; i < text.length; i++) {
        hash = Math.imul(hash ^ text.charCodeAt(i), 0x01000193);
    }
    return (hash >>> 0).toString(16);
}

/** The way along a line whose largest part is positive, so that two frames on one line agree. */
function canonical(side: Vec3): Vec3 {
    const largest = side.reduce((a, b) => (Math.abs(b) > Math.abs(a) ? b : a));
    return largest < 0 ? scale(side, -1) : side;
}

/** How wide a wire is, lying flat. */
function widthOf(wire: Wire): number {
    return wire.conductor + (wire.colors.length === 2 ? wire.spacing : 0);
}

/** A zip tie's band around the wires in it: `width` across them, `height` the thickest. */
interface Band {
    tie: Frame;
    width: number;
    height: number;
    /** What it goes around with them, where it isn't through a plate's holes. */
    rib?: { across: number; thickness: number; turn: number };
}

/** Where a routed wire is: fixed in the robot's axes, as it's routed there. */
export const CABLE_PLACE: Held = { at: WORLD };

interface CableModel extends Model {
    route: WireRoute;
    /** With what its conductors run past it to their own terminals, in millimeters. */
    length: number;
}

/** Where a wire's end is, and its two terminals where it has them: its first conductor's, then its second's. */
interface End {
    held: Held[];
    at: Frame;
    fan?: Fan;
}

type Fan = [Frame, Frame];

/** The two terminals a reference is to, where its part has it in two halves. */
function halvesOf(
    reference: string,
    one: (reference: string) => Held
): [Held, Held] | undefined {
    for (const [first, second] of HALVES) {
        try {
            return [one(reference + first), one(reference + second)];
        } catch (error) {
            if (!(error instanceof PartsError)) throw error;
        }
    }
    return undefined;
}

/** From a conductor's own terminal to where it joins the other at `end`, the way it leaves the terminal. */
function fanned(terminal: Frame, end: Vec3, along: Vec3): Vec3[] {
    const start = terminal.origin;
    const reach = norm(sub(end, start)) * 0.33;
    const [a, b] = [
        add(start, scale(terminal.z, reach)),
        sub(end, scale(along, reach))
    ];
    return Array.from({ length: FAN_STEPS }, (_, i) => {
        const t = i / FAN_STEPS;
        const weights = [
            (1 - t) ** 3,
            3 * t * (1 - t) ** 2,
            3 * t * t * (1 - t),
            t ** 3
        ];
        return [start, a, b, end]
            .map((point, k) => scale(point, weights[k]))
            .reduce(add);
    });
}

const lengthOf = (line: Vec3[]) =>
    line.reduce((sum, p, i) => (i ? sum + norm(sub(p, line[i - 1])) : 0), 0);

function cableModel(
    key: string,
    units: Units,
    wire: Wire,
    route: WireRoute,
    from: Frame,
    ties: Frame[],
    isHole: boolean[],
    to: Frame,
    [start, finish]: (Fan | undefined)[],
    held: Band[],
    joint: JointKind | undefined,
    isDrawn: boolean
): CableModel {
    const conductors = alongside(route.legs, from, ties, isHole, to, wire).map(
        ({ line, color }, k) => ({
            color,
            line: [
                ...(start ? fanned(start[k], line[0], from.z) : []),
                ...line,
                ...(finish
                    ? fanned(finish[k], line.at(-1)!, to.z).toReversed()
                    : [])
            ]
        })
    );
    const past = Math.max(...conductors.map(({ line }) => lengthOf(line)));
    const total = start || finish ? past : route.length;
    const tubes = conductors.map(({ line, color }) =>
        tube(line, wire.conductor / 2, color)
    );
    const bands = held.map(band);
    if (joint) {
        const { half, lift, color } = JOINTS[joint];
        // A sleeve from its wire's end through the far half, resting on what its wire is tied to
        const last = ties.at(-1);
        const end =
            last && !isHole.at(-1)
                ? add(
                      route.legs.at(-1)!.at(-1)!,
                      scale(last.z, lift - wire.conductor / 2)
                  )
                : route.legs.at(-1)!.at(-1)!;
        bands.push(tube([end, add(end, scale(to.z, -2 * half))], lift, color!));
    }
    const gauge = wire.gauge ? `${wire.gauge} ` : "";
    return {
        key,
        name: `${gauge}${wire.name} wire, ${length(total, units)}`,
        isStandIn: false,
        massGrams: wire.gramsPerMm * total,
        geometry: geometryOfTubes(tubes),
        connectors: new Map(),
        taps: [],
        route,
        length: total,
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
function alongside(
    legs: Vec3[][],
    from: Frame,
    ties: Frame[],
    isHole: boolean[],
    to: Frame,
    wire: Wire
): { line: Vec3[]; color: Color }[] {
    // A pair lies flat in each zip tie, and turns smoothly between them
    const anchors = [
        from.x,
        ...ties.map(({ x, z }, i) => (isHole[i] ? x : cross(z, x))),
        to.x
    ];
    const sides = legs.flatMap((leg, i) => {
        const tangents = leg.map((_, j) =>
            unit(
                sub(
                    leg[Math.min(j + 1, leg.length - 1)],
                    leg[Math.max(j - 1, 0)]
                )
            )
        );
        let across = flat(anchors[i], tangents[0]);
        const moved = tangents.map((tangent, j) => {
            if (j) across = transported(across, tangents[j - 1], tangent);
            return across;
        });
        const last = tangents[tangents.length - 1];
        let target = flat(anchors[i + 1], last);
        const isTie = i + 1 < anchors.length - 1;
        if (isTie && dot(target, across) < 0) target = scale(target, -1);
        const twist = Math.atan2(
            dot(cross(across, target), last),
            dot(across, target)
        );
        const lengths = leg.map((_, j) =>
            j ? norm(sub(leg[j], leg[j - 1])) : 0
        );
        const total = lengths.reduce((a, b) => a + b, 0) || 1;
        let run = 0;
        const turned = moved.map((side, j) => {
            run += lengths[j];
            return turnedAbout(side, tangents[j], (twist * run) / total);
        });
        if (isTie) anchors[i + 1] = target;
        return i ? turned.slice(1) : turned;
    });
    const points = legs.flatMap((leg, i) => (i ? leg.slice(1) : leg));
    const offsets =
        wire.colors.length === 2 ? [wire.spacing / 2, -wire.spacing / 2] : [0];
    return wire.colors.map((rgb, k) => ({
        line: points.map((point, i) => add(point, scale(sides[i], offsets[k]))),
        color: [...rgb, 1] as Color
    }));
}

/** `side` square to `tangent`. */
function flat(side: Vec3, tangent: Vec3): Vec3 {
    const across = unit(sub(side, scale(tangent, dot(side, tangent))));
    return Number.isFinite(across[0]) ? across : perpendicularTo(tangent);
}

function turnedAbout(v: Vec3, axis: Vec3, angle: number): Vec3 {
    const [cos, sin] = [Math.cos(angle), Math.sin(angle)];
    return add(
        add(scale(v, cos), scale(cross(axis, v), sin)),
        scale(axis, dot(axis, v) * (1 - cos))
    );
}

/** `v` turned the least that takes direction `from` to `to`. */
function transported(v: Vec3, from: Vec3, to: Vec3): Vec3 {
    const axis = cross(from, to);
    const sin = norm(axis);
    if (sin < 1e-9) return v;
    const k = scale(axis, 1 / sin);
    const cos = dot(from, to);
    const turned = add(
        add(scale(v, cos), scale(cross(k, v), sin)),
        scale(k, dot(k, v) * (1 - cos))
    );
    return unit(sub(turned, scale(to, dot(turned, to))));
}

function perpendicularTo(v: Vec3): Vec3 {
    return unit(cross(v, Math.abs(v[2]) < 0.9 ? [0, 0, 1] : [1, 0, 0]));
}

function tube(line: Vec3[], radius: number, color: Color): Tube {
    const tangents = line.map((_, i) =>
        unit(
            sub(
                line[Math.min(i + 1, line.length - 1)],
                line[Math.max(i - 1, 0)]
            )
        )
    );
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

/** A zip tie's flat band around its wires, `TIE_WIDTH` wide along them. */
function band({ tie, width, height, rib }: Band): Tube {
    const along = turnedAbout(tie.x, tie.z, rib?.turn ?? 0);
    const side = cross(tie.z, along);
    const under = rib ? rib.thickness + LIFT : 0;
    const middle = add(tie.origin, scale(tie.z, (height - under) / 2 + LIFT));
    const [a, b] = [
        Math.max(width / Math.cos(rib?.turn ?? 0), rib?.across ?? 0) / 2 +
            TIE_BAND,
        (height + under) / 2 + TIE_BAND
    ];
    // Around a rib it's pulled square to its corners
    const power = rib ? 0.35 : 1;
    const square = (value: number) =>
        Math.sign(value) * Math.abs(value) ** power;
    const around = Array.from({ length: SIDES }, (_, s) => {
        const angle = (2 * Math.PI * (s + (rib ? 0.5 : 0))) / SIDES;
        return [square(Math.cos(angle)), square(Math.sin(angle))] as const;
    });
    const normals = around.map(([cos, sin]) =>
        unit(add(scale(side, cos * b), scale(tie.z, sin * a)))
    );
    const rings = [-1, 1].map((end) =>
        around.map(([cos, sin]) =>
            add(
                add(middle, scale(along, (end * TIE_WIDTH) / 2)),
                add(scale(side, cos * a), scale(tie.z, sin * b))
            )
        )
    );
    return { color: NYLON, rings, normals: [normals, normals] };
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
        mesh: {
            triangles: new Float64Array(triangles),
            normals: new Float64Array(normals)
        },
        holes: [],
        shanks: [],
        bounds: [least, most]
    };
}

function drawnOf(tubes: Tube[]): { mesh: PartMesh; page: PageMesh } {
    const primitives: Primitive[] = tubes.map(({ color, rings, normals }) => ({
        color,
        positions: rings
            .flat()
            .flatMap((point) => point.map((value) => value / 1000)),
        normals: normals.flat().flat(),
        indices: quads(rings.length).flatMap((triangle) =>
            triangle.map(([i, s]) => i * SIDES + s)
        )
    }));
    const all = primitives.flatMap(({ positions }) => positions);
    const bounds = [0, 1, 2].map((axis) => {
        const values = all.filter((_, k) => k % 3 === axis);
        return [
            values.reduce((a, b) => Math.min(a, b), Infinity),
            values.reduce((a, b) => Math.max(a, b), -Infinity)
        ];
    });
    const mesh: PartMesh = {
        primitives,
        edges: [],
        mateConnectors: [],
        bounds: [
            bounds.map(([low]) => low) as Vec3,
            bounds.map(([, high]) => high) as Vec3
        ],
        metallic: 0
    };
    return { mesh, page: pageMesh(mesh) };
}

/** Each wire that doesn't fit where it's routed, or doesn't follow what it's on as that moves. */
export function checkCables(
    { parts, file }: Pick<Assembly, "parts" | "file">,
    findings: Finding[]
): void {
    for (const { cable } of parts.filter(isCable)) {
        const own = labelOf(cable.id);
        for (const { place, width, diameter } of cable.tight) {
            findings.push({
                check: "wire-route",
                severity: "error",
                parts: [cable.id],
                message: `${own} doesn't fit through its hole in ${place}.`,
                fix: `Make the hole ${length(width, file.units)} or more across. It's ${length(diameter, file.units)}.`,
                inFile: "Change that hole's diameter"
            });
        }
        for (const { place, width, across } of cable.crowded) {
            findings.push({
                check: "wire-route",
                severity: "error",
                parts: [cable.id],
                message: `A zip tie on ${place} holds more wires than fit between its holes.`,
                fix: `Space its holes ${length(width, file.units)} or more apart. They're ${length(across, file.units)}.`,
                inFile: "Change that tie's across, or move a wire to a tie of its own"
            });
        }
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
        const { plug } = cable;
        if (plug && !plug.isMatched) {
            findings.push({
                check: "wire-route",
                severity: "error",
                parts: [cable.id, plug.mate!],
                message: `${own} and ${labelOf(plug.mate!)} don't match where they join.`,
                fix: "Give both the same joint, wire and gauge.",
                inFile: "Change its joint, wire or gauge"
            });
        }
        if (plug && !plug.isPlugged && file.kind === "robot") {
            findings.push({
                check: "wire-route",
                severity: "warning",
                parts: [cable.id],
                message: `Nothing plugs into ${own}'s ${JOINTS[plug.kind].name}.`,
                fix: `Run a wire to ${cable.id}.joint, or leave it for what's added later.`,
                inFile: "Add a cable whose to is its joint"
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
