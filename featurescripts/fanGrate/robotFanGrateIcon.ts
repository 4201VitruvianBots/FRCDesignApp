/**
 * Robot fan grate's icon: the plate icon (../plate/Plate_v2.svg) with three round ended slots through it, longest in
 * the middle, as a grate's are inside a fan's round opening. `fs gen` writes it to robotFanGrateIcon.svg (see
 * docs/featurescripts/icons.md).
 */

import { Icon, buffer, lineString, roundedRectangle } from "../../fs/src/cli/icons.ts";

export const X0 = 3.0; // the plate's face
export const X1 = 19.0;
export const CORNER = 3.4;
export const DEPTH = 2.2; // its thickness, going back
export const SLOT = 2.4; // each slot's width
export const PITCH = 3.6; // from one slot to the next
export const LENGTHS = [6.4, 10.0, 6.4]; // the slots' lengths, top to bottom

/** Drawn when `fs gen` asks for it, as drawing needs the geometry engine. */
export function ICON(): Icon {
    const center = (X0 + X1) / 2;
    const icon = new Icon().extrusion(roundedRectangle(X0, X0, X1, X1, CORNER), DEPTH);
    LENGTHS.forEach((length, i) => {
        const y = center + (i - 1) * PITCH;
        icon.through(buffer(lineString([[center - length / 2 + SLOT / 2, y], [center + length / 2 - SLOT / 2, y]]), SLOT / 2), { depth: 0.8 });
    });
    return icon;
}
