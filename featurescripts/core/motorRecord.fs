FeatureScript 2960;
import(path : "onshape/std/common.fs", version : "2960.0");

/** On a motor Robot motor builds: a `MotorRecord`, so Robot wire can route to the motor's ports. */
export const MOTOR_ATTRIBUTE = "robotMotor";

/**
 * A motor Robot motor placed.
 *
 * @param value {{
 *      @field key {string} : Which feature placed it, unique in the Part Studio.
 *      @field motor {string} : The motor's name, like `"Kraken X60"`.
 *      @field frame {CoordSystem} : Its mounting face: origin at the face's center, z into the motor's body.
 * }}
 */
export type MotorRecord typecheck canBeMotorRecord;

export predicate canBeMotorRecord(value)
{
    value is map;
    value.key is string;
    value.motor is string;
    value.frame is CoordSystem;
}
