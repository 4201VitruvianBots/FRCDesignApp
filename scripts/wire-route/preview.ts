// Builds a page drawing each wire routing case in `fs/tests/featurescript/wire-route-scenarios.ts`, routed by the
// evaluator with `wireRoute` (featurescripts/wiring/wireRoute.fs), beside the polyline router it replaces.
// npx tsx scripts/wire-route/preview.ts --out <file.html>
import { readFileSync, writeFileSync } from "node:fs";
import { dirname, join } from "node:path";
import { fileURLToPath } from "node:url";
import { toPython } from "../../fs/src/eval/index.ts";
import { sharedEvaluator } from "../../fs/src/eval/testing.ts";
import {
    INCH,
    ROUTE_SCENARIOS,
    routePolyline,
    routeProblems,
    routeScenario,
    type Route,
    type RouteScenario,
    type Vec
} from "../../fs/tests/featurescript/wire-route-scenarios.ts";

const out = process.argv[process.argv.indexOf("--out") + 1];
if (!out || !process.argv.includes("--out"))
    throw new Error("Usage: preview.ts --out <file.html>");

const vec = (v: Vec): string => `vector(${v.join(", ")})`;
const inches = (points: Vec[]): Vec[] =>
    points.map((p) => p.map((x) => +(x / INCH).toFixed(5)) as Vec);

/** The polyline router's path for a scenario, bent as its preview draws it. */
function oldRoute(scenario: RouteScenario): { points: Vec[]; error?: string } {
    const { start, end } = scenario;
    const waypoints = scenario.mounts.map(
        (m) =>
            `{ "position" : ${vec(m.position)} * inch, "run" : normalize(${vec(m.run)}) } as WireWaypoint`
    );
    const expression = `(function() {
        const path = wirePath({ "position" : ${vec(start.position)} * inch, "direction" : normalize(${vec(start.direction)}), "leadLength" : ${start.lead} * inch } as WireEnd,
            [${waypoints.join(", ")}],
            { "position" : ${vec(end.position)} * inch, "direction" : normalize(${vec(end.direction)}), "leadLength" : ${end.lead} * inch } as WireEnd,
            ${scenario.bendRadius} * inch);
        return { "points" : bentPreview(path.points, ${scenario.bendRadius} * inch), "error" : path.error == undefined ? undefined : toString(path.error) };
    })()`;
    try {
        return toPython(
            sharedEvaluator().eval(expression, "wiring/wiring.fs")
        ) as { points: Vec[]; error?: string };
    } catch (error) {
        return { points: [], error: String(error) };
    }
}

const cases = ROUTE_SCENARIOS.map((scenario) => {
    const started = performance.now();
    const route: Route = routeScenario(scenario);
    const ms = performance.now() - started;
    // Each leg's points, so the page can mark the one that doesn't fit
    const legs: Vec[][] = route.legs.map((leg) =>
        inches(routePolyline({ ...route, pieces: leg.pieces }))
    );
    const old = oldRoute(scenario);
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
        ms,
        old: { points: inches(old.points), error: old.error }
    };
});

const here = dirname(fileURLToPath(import.meta.url));
const page = readFileSync(join(here, "page.html"), "utf8").replace(
    "/*DATA*/[]",
    JSON.stringify(cases).replace(/</g, "\\u003c")
);
writeFileSync(out, page);
console.log(`Wrote ${out}: ${cases.length} cases`);
