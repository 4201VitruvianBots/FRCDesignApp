/**
 * What Onshape makes of a tab, read through the browser: `fs notices` reads the FeatureScript notices pane (compile
 * and runtime errors, which the API doesn't report) and which features failed, and `fs view` draws a Part Studio.
 */

import type { BrowserApi } from "./browser.ts";
import type { Document } from "./config.ts";
import { UsageError } from "./workspace.ts";
import { getDefaultWorkspace, getDocumentElements, getFeatures, getShadedViews } from "../onshape-api/endpoints.ts";
import { DocumentPath, ElementPath, type InstancePath } from "../onshape-api/paths.ts";
import { type DocumentElement, ElementType } from "../onshape-api/types.ts";

/** Onshape's named views, and isometric, which it takes only as a matrix. */
export const VIEWS: Record<string, string> = {
    iso: "0.612,0.612,0,0,-0.354,0.354,0.707,0,0.707,-0.707,0.707,0",
    front: "front",
    back: "back",
    top: "top",
    bottom: "bottom",
    left: "left",
    right: "right"
};

/** A document's workspace, and its tabs of those names (or element ids), a studio's with or without its `.fs`. */
export async function findTabs(
    api: BrowserApi,
    document: Document,
    names: string[],
    types: string[]
): Promise<[InstancePath, DocumentElement[]]> {
    const instance = document.instance ?? (await getDefaultWorkspace(api, new DocumentPath(document.documentId)));
    const elements = (await getDocumentElements(api, instance)).filter((element) => types.includes(element.elementType));
    const tabs = names.map((name) => {
        const found = elements.filter((element) => element.id === name || [name, `${name}.fs`].includes(element.name));
        if (found.length > 1) throw new UsageError(`${document.name} has ${found.length} tabs named ${name}; give an element id.`);
        if (!found.length) {
            const have = elements.map((element) => element.name).join(", ") || "none";
            throw new UsageError(`${document.name} has no tab named ${name} (it has ${have}).`);
        }
        return found[0]!;
    });
    return [instance, tabs];
}

/** The features of a Part Studio which didn't regenerate cleanly, each as "name: STATUS". */
export function failedFeatures(response: any): string[] {
    const states = response?.featureStates ?? {};
    return (response?.features ?? [])
        .map((feature: any) => [feature.name, states[feature.featureId]?.featureStatus ?? "OK"])
        .filter(([, status]: [string, string]) => status !== "OK" && status !== "INFO")
        .map(([name, status]: [string, string]) => `${name}: ${status}`);
}

/** Prints each tab's failed features and notices. Whether every feature worked. */
export async function showNotices(
    api: BrowserApi,
    document: Document,
    names: string[],
    show: boolean,
    print: (text: string) => void
): Promise<boolean> {
    const [instance, tabs] = await findTabs(api, document, names, [ElementType.FEATURE_STUDIO, ElementType.PART_STUDIO]);
    let worked = true;
    for (const tab of tabs) {
        print(`${tab.name}:`);
        if (tab.elementType === ElementType.PART_STUDIO) {
            const failed = failedFeatures(await getFeatures(api, ElementPath.fromInstance(instance, tab.id)));
            if (failed.length) worked = false;
            print(failed.length ? failed.map((line) => `  ${line}`).join("\n") : "  Every feature regenerated.");
        }
        const text = (await api.notices(document, instance.instanceId, tab.id, show)).trim();
        print(text ? text.replace(/^/gm, "  | ") : "  The notices pane is empty.");
    }
    return worked;
}

/** A PNG of a Part Studio. */
export async function drawPartStudio(api: BrowserApi, document: Document, name: string, view: string, size: number): Promise<Uint8Array> {
    const matrix = VIEWS[view];
    if (matrix === undefined) throw new UsageError(`No view named ${view} (there's ${Object.keys(VIEWS).join(", ")}).`);
    const [instance, [tab]] = await findTabs(api, document, [name], [ElementType.PART_STUDIO]);
    const response = await getShadedViews(api, ElementPath.fromInstance(instance, tab!.id), matrix, size);
    const image = response.images?.[0];
    if (!image) throw new UsageError(`Onshape drew nothing for ${tab!.name}.`);
    return new Uint8Array(Buffer.from(image, "base64"));
}
