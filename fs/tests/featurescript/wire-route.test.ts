// Tests of the wire router (`wireRoute` in featurescripts/wiring/wireRoute.fs), checking each route's geometry: its
// pieces join end to end without a kink, every bend is at the bend radius, it leaves and enters its ports along their
// directions, and it runs straight through each zip tie along the tie's run
import { describe, expect, it } from "vitest";
import { INCH, ROUTE_SCENARIOS, routeProblems, routeScenario, unit, type RouteScenario, type Vec, norm, sub } from "./wire-route-scenarios.ts";

describe("wire routes", () => {
    it.each(ROUTE_SCENARIOS.map((s) => [s.name, s] as const))("%s", (_name, scenario) => {
        const route = routeScenario(scenario);
        expect(route.error?.leg).toBe(scenario.errorLeg);
        // A leg that doesn't fit is a straight line in its place, kinked at each end
        if (scenario.errorLeg === undefined) expect(routeProblems(scenario, route)).toEqual([]);
    });

    it("a quarter turn cuts the corner", () => {
        const route = routeScenario(ROUTE_SCENARIOS.find((s) => s.name === "Quarter turn, no mounts")!);
        // 6 in out and 6 in over at a 1 in radius: an eighth turn each end, and the diagonal between them
        expect(route.length / INCH).toBeCloseTo(Math.PI / 2 + 5 * Math.SQRT2, 6);
    });

    it("a straight route is as long as its ports are apart", () => {
        const route = routeScenario(ROUTE_SCENARIOS[0]!);
        expect(route.length / INCH).toBeCloseTo(10, 9);
        expect(route.pieces.every((piece) => piece.center === undefined)).toBe(true);
    });

    it("goes through a tie facing back the way the wire travels", () => {
        const route = routeScenario(ROUTE_SCENARIOS.find((s) => s.name === "Ties facing back the other way")!);
        expect(route.runs.map((run) => Math.sign(run[0]))).toEqual([1, 1]);
    });

    it("routes random cases", () => {
        let seed = 4201;
        const random = (): number => {
            seed = (seed * 1103515245 + 12345) % 2 ** 31;
            return seed / 2 ** 31;
        };
        const point = (): Vec => [random() * 30, random() * 30, random() * 30];
        const direction = (): Vec => unit([random() - 0.5, random() - 0.5, random() - 0.5]);
        for (let i = 0; i < 20; i++) {
            const mounts: RouteScenario["mounts"] = [];
            // Mounts at least 6 bend radii from each other and the ports, so every leg has room
            const taken: Vec[] = [];
            const spaced = (): Vec => {
                for (;;) {
                    const candidate = point();
                    if (taken.every((other) => norm(sub(candidate, other)) > 6)) {
                        taken.push(candidate);
                        return candidate;
                    }
                }
            };
            const start = { position: spaced(), direction: direction(), lead: 0.5 };
            const count = Math.floor(random() * 5);
            for (let m = 0; m < count; m++) mounts.push({ position: spaced(), run: direction(), width: 0.1 });
            const end = { position: spaced(), direction: direction(), lead: 0.5 };
            const scenario: RouteScenario = { name: `random ${i}`, start, end, mounts, bendRadius: 1 };
            const route = routeScenario(scenario);
            expect(route.legs.every((leg) => leg.solved), scenario.name).toBe(true);
            expect(routeProblems(scenario, route), scenario.name).toEqual([]);
        }
    });
});
