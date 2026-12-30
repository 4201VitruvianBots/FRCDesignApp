/**
 * Robot electronics' devices that FRCDesign models, built offline: their holes and ports, measured from those models,
 * are on them.
 */

import { beforeAll, expect, it } from "vitest";
import { loadConfig } from "../../src/cli/config.ts";
import { loadGeometryKernel } from "../../src/eval/geometry-node.ts";
import { Evaluator, toPython } from "../../src/eval/index.ts";
import { nodeFiles } from "../../src/util/node-files.ts";

type Vec = [number, number, number];

interface Measured {
    min: Vec;
    max: Vec;
    /** Each hole's center: whether the model has material there, just below its top. */
    holesSolid: boolean[];
    terminals: Vec[];
}

let evaluator: Evaluator;

beforeAll(async () => {
    await loadGeometryKernel();
    evaluator = new Evaluator(nodeFiles, loadConfig(nodeFiles, process.cwd()).root, { geometry: true });
}, 60_000);

const MODELED = ["POWER_DISTRIBUTION_HUB", "SYSTEMCORE", "PIGEON_2"];

function measure(device: string): Measured {
    const expression = `(function() {
        // FRCDesign's own model, before Robot electronics cuts the holes through
        var context = newContextWithDefaults();
        DEVICE_MODELS[ElectronicsDevice.${device}](context, makeId("device"));
        const bodies = qEverything(EntityType.BODY)->qBodyType(BodyType.SOLID);
        const box = evBox3d(context, { "topology" : bodies, "tight" : true });
        const spec = deviceSpec(ElectronicsDevice.${device});
        var terminals = [];
        for (var devicePort in spec.ports)
        {
            terminals = concatenateArrays([terminals, devicePort.terminals ?? [devicePort.position]]);
        }
        return {
            "min" : box.minCorner / meter,
            "max" : box.maxCorner / meter,
            "holesSolid" : mapArray(spec.holes, hole => !isQueryEmpty(context, qContainsPoint(bodies, vector(hole[0], hole[1], box.maxCorner[2] - 0.5 * millimeter)))),
            "terminals" : mapArray(terminals, terminal => terminal / meter)
        };
    })()`;
    return toPython(evaluator.eval(expression, "wiring/electronicsDevices.fs")) as Measured;
}

it.each(MODELED)("%s's holes are its model's", (device) => {
    const { holesSolid } = measure(device);
    expect(holesSolid.length).toBeGreaterThan(0);
    expect(holesSolid).toEqual(holesSolid.map(() => false));
}, 60_000);

it.each(MODELED)("%s's ports are on its model", (device) => {
    const { min, max, terminals } = measure(device);
    // A wire's terminal is at the model's edge or inside it: within 2 mm of its box
    const margin = 0.002;
    for (const terminal of terminals) {
        for (const i of [0, 1, 2]) {
            expect(terminal[i]).toBeGreaterThanOrEqual(min[i]! - margin);
            expect(terminal[i]).toBeLessThanOrEqual(max[i]! + margin);
        }
    }
}, 60_000);
