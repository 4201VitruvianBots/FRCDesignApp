FeatureScript 2960;
import(path : "onshape/std/common.fs", version : "2960.0");

import(path : "color/colorTables.gen.fs", version : "");
import(path : "core/robotProperties.fs", version : "");
import(path : "elevatorBlocks/blockShapes.fs", version : "");

/**
 * The connectors wires join by, in millimeters. Each is one half, its mating face on the XY plane and its body up +Z as
 * far as half the mated pair's length, so two halves face to face are the pair, with its wires leaving each end.
 */

const RED = STANDARD_COLORS[StandardColor.RED];

/** Anderson's SB120, from its data sheet: 104.6 mm mated, its contacts 19.1 mm apart. */
export const buildSb120 = function(context is Context, id is Id)
    {
        // TODO: its height is scaled off the data sheet's drawing, which doesn't label it
        buildPiece(context, id + "housing", RED, [[
                    prism(Z_DIRECTION, 0, 52.3, [roundedRectangle([-18.8, -10.3], [18.8, 10.3], 2)])
                ], [
                    prism(Z_DIRECTION, -1, 4, [rectangle([-15, -6], [-4, 6]), rectangle([4, -6], [15, 6])])
                ]], millimeter);
        buildPiece(context, id + "contacts", MEDIUM_GRAY, [[
                    prism(Z_DIRECTION, 3, 8, [rectangle([-14, -5], [-5, 5]), rectangle([5, -5], [14, 5])])
                ]], millimeter);
    };

/** A red and a black Powerpole PP45 housing, side by side as teams pair them: each 7.9 mm square, 41.2 mm mated. */
export const buildPowerpolePair = function(context is Context, id is Id)
    {
        buildPiece(context, id + "red", RED, [[prism(Z_DIRECTION, 0, 20.6, [rectangle([-0.1, -3.95], [7.9, 3.95])])]], millimeter);
        buildPiece(context, id + "black", BLACK, [[prism(Z_DIRECTION, 0, 20.6, [rectangle([-7.9, -3.95], [0.1, 3.95])])]], millimeter);
    };

/** A 2-pin Molex SL housing, its pins 2.54 mm apart. TODO: its size is assumed: Molex's drawing wasn't reachable. */
export const buildMolexSl = function(context is Context, id is Id)
    {
        buildPiece(context, id + "housing", BLACK, [[prism(Z_DIRECTION, 0, 12, [rectangle([-2.55, -3.3], [2.55, 3.3])])]], millimeter);
    };
