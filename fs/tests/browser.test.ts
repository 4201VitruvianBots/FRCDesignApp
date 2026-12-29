/** Tests for reaching Onshape through the browser extension, which a stand-in polls as. */

import * as fs from "node:fs";
import * as path from "node:path";
import { afterEach, beforeEach, expect, it, vi } from "vitest";
import { tempRepo } from "./cli-helpers.ts";
import { BrowserApi, BrowserLink, type Job, type JobResult, pairingCode, proof, usesBrowser } from "../src/cli/browser.ts";
import { Document, ConfigError, Role, parseConfig } from "../src/cli/config.ts";
import { drawPartStudio, failedFeatures, showNotices } from "../src/cli/notices.ts";
import { ApiError } from "../src/onshape-api/api.ts";

const CODE = "code";
const DOC = "7c62ccc72046d34b8c269680";
const WS = "8f6a232027cb153bae4e0740";
const team = new Document("team", Role.BACKEND, "https://cad.onshape.com", DOC, WS, null, true);

let link: BrowserLink;
let port: number;
let polling: AbortController;
let jobs: (Job & { id: string })[];

async function send(url: string, body = "", code = CODE): Promise<Response> {
    const headers = { "x-fs-nonce": "n", "x-fs-proof": proof(code, "extension", "n", body) };
    return fetch(`http://127.0.0.1:${port}${url}`, { method: "POST", headers, body });
}

/** Polls as the extension does, answering each job with what `answer` returns. */
async function extension(answer: (job: Job) => JobResult): Promise<void> {
    const { signal } = polling;
    while (!signal.aborted) {
        try {
            const response = await send("/next");
            const text = await response.text();
            expect(response.headers.get("x-fs-proof")).toBe(proof(CODE, "fs", "n", text));
            const job = JSON.parse(text);
            if (!job.id) continue;
            jobs.push(job);
            await send("/done", JSON.stringify({ id: job.id, ...answer(job) }));
        } catch {
            await new Promise((resolve) => setTimeout(resolve, 10));
        }
    }
}

const base64 = (value: unknown): string =>
    Buffer.from(typeof value === "string" ? value : JSON.stringify(value)).toString("base64");

beforeEach(() => {
    port = 20000 + Math.floor(Math.random() * 20000);
    link = new BrowserLink(CODE, { port, connectMs: 1000, pollMs: 50 });
    polling = new AbortController();
    jobs = [];
});

afterEach(() => {
    polling.abort();
    link.close();
    vi.unstubAllEnvs();
    vi.restoreAllMocks();
});

it("requests go through the extension, several at once", async () => {
    void extension((job) => ({ status: 200, body: base64({ path: (job as { path: string }).path }) }));
    const api = new BrowserApi(link);
    const answers = await Promise.all(["/a", "/b", "/c"].map((each) => api.get(each, { query: { x: true } })));
    expect(answers).toEqual(["/a", "/b", "/c"].map((each) => ({ path: `/api/v16${each}?x=True` })));
    await api.post("/d", { contents: "é" });
    const job = jobs.at(-1) as Job & { type: "request" };
    expect(job.method).toBe("POST");
    expect(JSON.parse(Buffer.from(job.body!, "base64").toString("utf-8"))).toEqual({ contents: "é" });
    expect(new TextDecoder().decode(await api.get("/e", { raw: true }))).toContain("/e");
});

it("onshape's errors and the extension's are reported", async () => {
    const answers: JobResult[] = [
        { status: 429, headers: { "retry-after": "60" }, body: base64("Too many") },
        { error: "fs isn't allowed" }
    ];
    void extension(() => answers.shift()!);
    const api = new BrowserApi(link);
    const error = await api.get("/a").catch((caught) => caught);
    expect(error).toBeInstanceOf(ApiError);
    expect(error.message).toContain("429: Too many (retry after 60 seconds)");
    await expect(api.get("/b")).rejects.toThrow("The browser extension: fs isn't allowed");
});

it("without the extension, says how to connect it", async () => {
    await expect(link.run({ type: "ping" })).rejects.toThrow("The browser extension didn't connect");
});

it("only the extension with the pairing code gets work", async () => {
    const run = link.run({ type: "ping" });
    run.catch(() => {});
    await new Promise((resolve) => setTimeout(resolve, 50));
    expect((await send("/next", "", "another code")).status).toBe(403);
    expect((await fetch(`http://127.0.0.1:${port}/next`, { method: "POST" })).status).toBe(403);
    await expect(run).rejects.toThrow("different pairing code");
});

it("two commands at once take turns on the port", async () => {
    void extension(() => ({ version: "1" }));
    const other = new BrowserLink(CODE, { port, connectMs: 3000, pollMs: 50 });
    expect((await link.run({ type: "ping" })).version).toBe("1");
    const waiting = other.run({ type: "ping" });
    setTimeout(() => link.close(), 100);
    expect((await waiting).version).toBe("1");
    other.close();
});

it("a document is reached through the browser as fs.toml or FS_BROWSER says", () => {
    const usual = new Document("usual", Role.BACKEND, "https://cad.onshape.com", "a".repeat(24), WS);
    const enterprise = new Document("e", Role.BACKEND, "https://frcdesign.onshape.com", "b".repeat(24), WS, "KEYS");
    expect([team, usual, enterprise].map((each) => usesBrowser(each, {}))).toEqual([true, false, false]);
    expect([team, usual, enterprise].map((each) => usesBrowser(each, { FS_BROWSER: "1" }))).toEqual([true, true, false]);
    expect(usesBrowser(team, { FS_BROWSER: "0" })).toBe(false);

    const parse = (entry: Record<string, unknown>) =>
        parseConfig("/r", { documents: { team: { role: "backend", url: `https://cad.onshape.com/documents/${DOC}/w/${WS}`, ...entry } } });
    expect(parse({ browser: true }).documents[0]!.browser).toBe(true);
    expect(parse({}).documents[0]!.browser).toBe(false);
    expect(() => parse({ browser: "yes" })).toThrow(ConfigError);
    expect(() => parse({ browser: true, keys: "KEYS" })).toThrow(/only for documents on/);
});

it("the pairing code is kept, until a new one is asked for", () => {
    const file = path.join(tempRepo(), "code");
    const { code, made } = pairingCode(false, file);
    expect(made).toBe(true);
    expect(pairingCode(false, file)).toEqual({ code, made: false });
    expect(pairingCode(true, file).code).not.toBe(code);
    if (process.platform !== "win32") expect(fs.statSync(file).mode & 0o777).toBe(0o600);
});

/** Onshape, with a Feature Studio and a Part Studio whose second feature failed. */
function onshape(job: Job): JobResult {
    if (job.type === "notices") return { text: `Notices of ${job.path}\nline 2` };
    if (job.type !== "request") return {};
    const answer = job.path.includes("/elements")
        ? [
              { id: "s1", name: "robotFrame.fs", elementType: "FEATURESTUDIO" },
              { id: "p1", name: "Frame example", elementType: "PARTSTUDIO" }
          ]
        : job.path.includes("/shadedviews")
          ? { images: [base64("a png")] }
          : {
                features: [
                    { featureId: "1", name: "Sketch 1" },
                    { featureId: "2", name: "Robot frame 1" }
                ],
                featureStates: { 1: { featureStatus: "OK" }, 2: { featureStatus: "ERROR" } }
            };
    return { status: 200, body: base64(answer) };
}

it("notices shows each tab's notices, and a Part Studio's failed features", async () => {
    void extension(onshape);
    const lines: string[] = [];
    const api = new BrowserApi(link);
    const worked = await showNotices(api, team, ["robotFrame", "Frame example"], false, (text) => lines.push(text));
    expect(worked).toBe(false);
    expect(lines).toEqual([
        "robotFrame.fs:",
        `  | Notices of /documents/${DOC}/w/${WS}/e/s1\n  | line 2`,
        "Frame example:",
        "  Robot frame 1: ERROR",
        `  | Notices of /documents/${DOC}/w/${WS}/e/p1\n  | line 2`
    ]);
    await expect(showNotices(api, team, ["gone"], false, () => {})).rejects.toThrow("it has robotFrame.fs, Frame example");
    expect(failedFeatures({ features: [{ featureId: "1", name: "A" }] })).toEqual([]);
});

it("view saves Onshape's picture of a Part Studio", async () => {
    void extension(onshape);
    const png = await drawPartStudio(new BrowserApi(link), team, "Frame example", "front", 100);
    expect(new TextDecoder().decode(png)).toBe("a png");
    expect((jobs.at(-1) as Job & { type: "request" }).path).toContain("shadedviews?viewMatrix=front&outputWidth=100");
    await expect(drawPartStudio(new BrowserApi(link), team, "Frame example", "side", 100)).rejects.toThrow("No view named side");
});
