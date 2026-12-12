FeatureScript 2960;
import(path : "onshape/std/common.fs", version : "2960.0");

import(path : "core/location.fs", version : "");
import(path : "core/robotFeature.fs", version : "");
// Exports MateConnectorAxisType, a parameter type
export import(path : "core/mounting.fs", version : "");
export import(path : "wiring/wiring.fs", version : "");

export enum WireMountType
{
    annotation { "Name" : "Zip tie" }
    ZIP_TIE
}

/**
 * Marks sketch points as places wires are tied down: a mate connector at each, on the part, which Robot wire routes
 * through and Robot wire mount holes cuts holes for.
 */
annotation { "Feature Type Name" : "Robot wire mount",
        "Feature Type Description" : "Mark points where wires are tied down to a part." ~ CREDIT,
        "Manipulator Change Function" : "angleOffsetManipulatorChange",
        "Icon" : RobotIcon::BLOB_DATA
    }
export const robotWireMount = defineFeature(function(context is Context, id is Id, definition is map)
    precondition
    {
        annotation { "Name" : "Type", "UIHint" : ["REMEMBER_PREVIOUS_VALUE"] }
        definition.mountType is WireMountType;

        annotation { "Name" : "Sketch points to place mounts",
                    "Filter" : (EntityType.VERTEX && SketchObject.YES && ModifiableEntityOnly.YES) || BodyType.MATE_CONNECTOR,
                    "UIHint" : UIHint.INITIAL_FOCUS }
        definition.locations is Query;

        annotation { "Name" : "Part", "Filter" : EntityType.BODY && BodyType.SOLID && ModifiableEntityOnly.YES, "MaxNumberOfPicks" : 1 }
        definition.part is Query;

        annotation { "Group Name" : "Wire direction", "Collapsed By Default" : false }
        {
            axisOrientationPredicate(definition);

            angleReferencePredicate(definition);

            angleOffsetPredicate(definition);
        }
    }
    {
        const locations = evaluateQuery(context, definition.locations);
        if (locations == [])
        {
            throw regenError("Select sketch points to place mounts.", ["locations"]);
        }
        if (isQueryEmpty(context, definition.part))
        {
            throw regenError("Select a part to mount wires on.", ["part"]);
        }

        for (var i, location in locations)
        {
            var plane = selectionPlane(context, location);
            plane = applyAngleReference(context, definition, plane, "locations");
            plane = applyAxisOrientation(definition, plane);
            if (i == 0)
            {
                addAngleOffsetManipulator(context, id, definition, plane, 1 * inch);
            }
            plane = applyAngleOffset(definition, plane);

            const mountId = id + ("mount" ~ i);
            opMateConnector(context, mountId, connectorDefinition(coordSystem(plane), definition.part));
            setAttribute(context, {
                        "entities" : qCreatedBy(mountId, EntityType.BODY),
                        "name" : MOUNT_ATTRIBUTE,
                        "attribute" : { "kind" : "zipTie" } as WiringMount
                    });
        }
        setAttribute(context, { "entities" : definition.part, "name" : MOUNT_PART_ATTRIBUTE, "attribute" : true });
    });
