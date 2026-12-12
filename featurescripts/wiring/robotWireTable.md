# Robot wires table

A Part Studio table of every Robot wire: name, gauge, from, to, length, cut length and mass, the cut list for making
them. Each row highlights its wire. See `wiring.md` for what the lengths and mass are.

## Changelog

Unreleased.

## Strings

| String | Where |
| --- | --- |
| Robot wires | table name and title |
| Name, Gauge, From, To, Length, Cut length, Mass | columns |

## How it works

Every solid with a `wiringWire` attribute, its `WireRecord` read back, sorted by wire type then name (`wireOrder`),
one row each (`wireRowCells`). Lengths and mass are values, which Onshape shows in the Part Studio's units.

No `try`s, and no errors.
