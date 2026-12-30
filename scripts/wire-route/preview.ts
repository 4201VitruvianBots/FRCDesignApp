// Builds a page drawing each wire routing case in `fs/tests/featurescript/wire-route-scenarios.ts`, routed by the
// evaluator with `wireRoute` (featurescripts/wiring/wireRoute.fs).
// npx tsx scripts/wire-route/preview.ts --out <file.html>
import { readFileSync, writeFileSync } from "node:fs";
import { dirname, join } from "node:path";
import { fileURLToPath } from "node:url";
import {
    INCH,
    ROUTE_SCENARIOS,
    routePolyline,
    routeProblems,
    routeScenario,
    type Route,
    type Vec
} from "../../fs/tests/featurescript/wire-route-scenarios.ts";

const out = process.argv[process.argv.indexOf("--out") + 1];
if (!out || !process.argv.includes("--out"))
    throw new Error("Usage: preview.ts --out <file.html>");

const inches = (points: Vec[]): Vec[] =>
    points.map((p) => p.map((x) => +(x / INCH).toFixed(5)) as Vec);

const cases = ROUTE_SCENARIOS.map((scenario) => {
    const started = performance.now();
    const route: Route = routeScenario(scenario);
    const ms = performance.now() - started;
    // Each leg's points, so the page can mark the one that doesn't fit
    const legs: Vec[][] = route.legs.map((leg) =>
        inches(routePolyline({ ...route, pieces: leg.pieces }))
    );
    return {
        name: scenario.name,
        scenario,
        points: inches(routePolyline(route)),
        legs,
        length: route.length / INCH,
        turns: route.legs.map((leg) => (leg.turn * 180) / Math.PI),
        runs: route.runs,
        problems: route.problems.map((problem) => ({
            ...problem,
            room: problem.room / INCH,
            neededRoom:
                problem.neededRoom === undefined
                    ? undefined
                    : problem.neededRoom / INCH,
            turn: (problem.turn * 180) / Math.PI
        })),
        geometry:
            route.legs.some((leg) => !leg.solved) || scenario.bendRadius === 0
                ? []
                : routeProblems(scenario, route),
        ms
    };
});

const here = dirname(fileURLToPath(import.meta.url));
const page = readFileSync(join(here, "page.html"), "utf8").replace(
    /\/\*DATA\*\/\s*\[\]/,
    () => JSON.stringify(cases).replace(/</g, "\\u003c")
);
writeFileSync(out, page);
console.log(`Wrote ${out}: ${cases.length} cases`);
