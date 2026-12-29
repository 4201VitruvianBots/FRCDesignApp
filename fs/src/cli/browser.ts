/**
 * Reaches Onshape through the signed-in browser, which spends no API calls: `fs` hands each request to the Vitruvian
 * Browser extension, which makes it from an open Onshape tab. See docs/featurescripts/browser.md.
 *
 * The extension asks for work, since nothing can call into a browser: `BrowserLink` listens on 127.0.0.1 while a
 * command runs, and the extension polls it. Each side proves it knows the pairing code, so no web page can hand the
 * extension work, and nothing else listening on the port can.
 */

import { createHmac, randomBytes, randomUUID, timingSafeEqual } from "node:crypto";
import * as fs from "node:fs";
import * as http from "node:http";
import * as os from "node:os";
import * as path from "node:path";
import { BROWSER_BASE_URL, type Document } from "./config.ts";
import { UsageError } from "./workspace.ts";
import { API_VERSION, Api, ApiError, type Body, type HttpMethod, type RequestOptions, encodeQuery } from "../onshape-api/api.ts";

/** The port the extension polls. */
export const PORT = 47201;
/** How long a poll is held open waiting for work: under the 30 seconds Chrome gives an idle extension worker. */
const POLL_MS = 15_000;
const CONNECT_MS = 30_000;
const REQUEST_MS = 150_000;
const PORT_BUSY_MS = 60_000;

/** What the extension is asked to do. */
export type Job =
    | { type: "ping" }
    | { type: "request"; method: HttpMethod; path: string; headers: Record<string, string>; body: string | null }
    | { type: "notices"; path: string; show: boolean };

/** What it answers: `error` when it couldn't do it. */
export interface JobResult {
    error?: string;
    /** request: Onshape's answer, its body in base64 */
    status?: number;
    headers?: Record<string, string>;
    body?: string;
    /** notices: the notices pane's text */
    text?: string;
    /** ping */
    version?: string;
    documents?: string[];
}

export interface LinkOptions {
    port?: number;
    connectMs?: number;
    pollMs?: number;
    requestMs?: number;
}

interface Pending {
    job: Job;
    resolve: (result: JobResult) => void;
}

/** What each side sends to prove it knows the code: an HMAC of who it is, the request's nonce, and the body. */
export function proof(code: string, side: "extension" | "fs", nonce: string, body: string): string {
    return createHmac("sha256", code).update(`${side}\n${nonce}\n${body}`).digest("hex");
}

function sameProof(a: string, b: string): boolean {
    return a.length === b.length && timingSafeEqual(Buffer.from(a), Buffer.from(b));
}

/** The local server the extension polls for work. It starts with the first job, and doesn't keep the process alive. */
export class BrowserLink {
    private server: http.Server | null = null;
    private starting: Promise<void> | null = null;
    private queue: string[] = [];
    private jobs = new Map<string, Pending>();
    private waiting: (() => void)[] = [];
    private connected = false;
    private wrongCode = false;
    private port: number;
    private connectMs: number;
    private pollMs: number;
    private requestMs: number;

    constructor(
        private code: string,
        { port = PORT, connectMs = CONNECT_MS, pollMs = POLL_MS, requestMs = REQUEST_MS }: LinkOptions = {}
    ) {
        this.port = port;
        this.connectMs = connectMs;
        this.pollMs = pollMs;
        this.requestMs = requestMs;
    }

    /** Has the extension do a job, waiting for it to connect if it hasn't yet. */
    async run(job: Job): Promise<JobResult> {
        this.starting ??= this.start();
        await this.starting;
        const id = randomUUID();
        return new Promise((resolve, reject) => {
            const finish = (): void => {
                clearTimeout(connecting);
                clearTimeout(timeout);
                this.jobs.delete(id);
                this.queue = this.queue.filter((other) => other !== id);
            };
            const connecting = setTimeout(() => {
                if (this.connected) return;
                finish();
                reject(new UsageError(this.unconnected()));
            }, this.connectMs);
            const timeout = setTimeout(() => {
                finish();
                reject(new UsageError("The browser took too long to answer. Is the Onshape tab still open and signed in?"));
            }, this.connectMs + this.requestMs);
            this.jobs.set(id, {
                job,
                resolve: (result) => {
                    finish();
                    resolve(result);
                }
            });
            this.queue.push(id);
            this.waiting.shift()?.();
        });
    }

    close(): void {
        this.server?.closeAllConnections();
        this.server?.close();
        this.server = null;
        this.starting = null;
    }

    private unconnected(): string {
        if (this.wrongCode) {
            return "The browser extension has a different pairing code: run `fs browser --code`, and paste its code in the extension.";
        }
        return (
            "The browser extension didn't connect. Open an Onshape document in a browser on this computer, with " +
            "FeatureScript tools turned on in the Vitruvian Browser extension. `fs browser` helps set it up; " +
            "FS_BROWSER=0 uses the API keys instead, which spends API calls."
        );
    }

    /** Listens, waiting for another `fs` command using the port to finish. */
    private async start(): Promise<void> {
        const deadline = Date.now() + PORT_BUSY_MS;
        for (;;) {
            try {
                await this.listen();
                return;
            } catch (error) {
                if ((error as NodeJS.ErrnoException).code !== "EADDRINUSE") throw error;
                if (Date.now() > deadline) {
                    throw new UsageError(`Port ${this.port} is in use, by another fs command or another program.`);
                }
                await new Promise((resolve) => setTimeout(resolve, 500));
            }
        }
    }

    private listen(): Promise<void> {
        const server = http.createServer((request, response) => {
            this.handle(request, response).catch(() => response.destroy());
        });
        server.on("connection", (socket) => socket.unref());
        return new Promise((resolve, reject) => {
            server.once("error", reject);
            server.listen(this.port, "127.0.0.1", () => {
                server.unref();
                this.server = server;
                resolve();
            });
        });
    }

    private async handle(request: http.IncomingMessage, response: http.ServerResponse): Promise<void> {
        const chunks: Buffer[] = [];
        for await (const chunk of request) chunks.push(chunk as Buffer);
        const body = Buffer.concat(chunks).toString("utf-8");
        const nonce = String(request.headers["x-fs-nonce"] ?? "");
        const given = String(request.headers["x-fs-proof"] ?? "");
        if (request.method !== "POST" || !nonce || !sameProof(given, proof(this.code, "extension", nonce, body))) {
            if (given) this.wrongCode = true;
            response.writeHead(403).end();
            return;
        }
        this.connected = true;
        const answer = (value: unknown): void => {
            const text = JSON.stringify(value);
            response
                .writeHead(200, { "Content-Type": "application/json", "X-Fs-Proof": proof(this.code, "fs", nonce, text) })
                .end(text);
        };
        if (request.url === "/done") {
            const { id, ...result } = JSON.parse(body) as JobResult & { id: string };
            answer({});
            this.jobs.get(id)?.resolve(result);
            return;
        }
        const id = await this.next(response);
        // The extension went away while its poll was held: the job is for its next one
        if (id !== undefined && response.destroyed) this.queue.unshift(id);
        else answer(id === undefined ? {} : { id, ...this.jobs.get(id)!.job });
    }

    /** The next job's id, waiting a while for one. */
    private async next(response: http.ServerResponse): Promise<string | undefined> {
        if (!this.queue.length) {
            await new Promise<void>((resolve) => {
                const done = (): void => {
                    clearTimeout(timer);
                    this.waiting = this.waiting.filter((each) => each !== done);
                    resolve();
                };
                const timer = setTimeout(done, this.pollMs);
                timer.unref();
                response.once("close", done);
                this.waiting.push(done);
            });
        }
        return this.queue.shift();
    }
}

/** The Onshape API, through the signed-in browser. */
export class BrowserApi extends Api {
    constructor(
        public link: BrowserLink,
        logging = false
    ) {
        super({ baseUrl: "", logging, version: API_VERSION });
    }

    async request(method: HttpMethod, path: string, body: Body, options: RequestOptions = {}): Promise<unknown> {
        const query = encodeQuery(options.query);
        const url = this.baseUrl + path + (query ? `?${query}` : "");
        if (this.logging) console.info(`browser request: ${method} ${url}`);
        const payload = typeof body === "string" || body instanceof Uint8Array ? body : JSON.stringify(body);
        const result = await this.link.run({
            type: "request",
            method,
            path: url,
            headers: { "Content-Type": "application/json", Accept: "application/json", ...options.headers },
            body: method === "GET" || !payload.length ? null : Buffer.from(payload).toString("base64")
        });
        const answer = Buffer.from(answered(result).body ?? "", "base64");
        const status = result.status ?? 500;
        if (status < 200 || status >= 300) {
            const retry = result.headers?.["retry-after"];
            throw new ApiError(answer.toString("utf-8") + (retry ? ` (retry after ${retry} seconds)` : ""), status);
        }
        if (options.raw) return new Uint8Array(answer);
        const text = answer.toString("utf-8");
        try {
            return JSON.parse(text);
        } catch {
            return text;
        }
    }

    /** The text of the FeatureScript notices pane, with a tab of a document open. */
    async notices(document: Document, workspaceId: string, elementId: string, show = false): Promise<string> {
        const path = `/documents/${document.documentId}/w/${workspaceId}/e/${elementId}`;
        return answered(await this.link.run({ type: "notices", path, show })).text ?? "";
    }
}

/** The result, unless the extension couldn't do the job. */
export function answered(result: JobResult): JobResult {
    if (result.error !== undefined) throw new UsageError(`The browser extension: ${result.error}`);
    return result;
}

/**
 * Whether a document is reached through the browser: what fs.toml says, unless FS_BROWSER is 1 (every document the
 * browser can reach) or 0 (none).
 */
export function usesBrowser(document: Document, env: Record<string, string | undefined>): boolean {
    if (env.FS_BROWSER === "0") return false;
    if (env.FS_BROWSER === "1") return document.keys === null && document.baseUrl === BROWSER_BASE_URL;
    return document.browser;
}

function codeFile(): string {
    return path.join(os.homedir(), ".fs-browser");
}

/** This computer's pairing code, made the first time (or `renew`ed), and whether it was made now. */
export function pairingCode(renew = false, file = codeFile()): { code: string; made: boolean } {
    if (!renew && fs.existsSync(file)) return { code: fs.readFileSync(file, "utf-8").trim(), made: false };
    const code = randomBytes(24).toString("base64url");
    fs.writeFileSync(file, code + "\n", { mode: 0o600 });
    return { code, made: true };
}

let shared: BrowserLink | null = null;

/** The API through the browser. Every document's shares one link, as the port does. */
export function browserApi(logging = false): BrowserApi {
    shared ??= new BrowserLink(pairingCode().code);
    return new BrowserApi(shared, logging);
}
