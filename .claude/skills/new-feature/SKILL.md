---
name: new-feature
description: Write a new FeatureScript feature from scratch with this repo's tooling, test it offline, and try it in Team 4201's Onshape document. Use when asked to start, prototype or build a new FeatureScript.
---

# Writing a new feature

The loop is offline until the last step: write, check, test and audit locally, and reach Onshape only to try the
feature there. `fs/AGENTS.md` and `docs/featurescripts/` hold the rules this follows.

## Before writing

1. Read `docs/featurescripts/featurescript-style.md` and the parts of `docs/featurescripts/fsdoc/` the feature needs
   (`uispec.md` for its dialog). Check std's source (`fs/std/`, `npm run fs -- doc NAME`) before relying on how a
   function behaves.
2. Find a released feature shaped like the new one (`featurescripts/released/`) and copy its layout: its imports of
   `core/`, how it declares parameters, and where its editing logic lives.

## Writing

1. Put the feature in its own folder, `featurescripts/<feature>/<featureName>.fs`. Start it with the `FeatureScript`
   line and std import the other files use (`head -2 featurescripts/released/gear/robotGear.fs`). Import the repo's
   modules by path, with `version : ""`.
2. Keep what computes values (lengths, angles, lookup tables, editing logic, manipulator change functions, sketches)
   in functions that don't query the Part Studio, so the evaluator can test them.
3. Give it a writeup beside it, `<featureName>.md` (`docs/featurescripts/feature-writeups.md`), and an icon
   (`docs/featurescripts/icons.md`, the `feature-icon` skill).

## Checking and testing

1. `npm run fs -- format <file>` and `npm run fs -- check <file>`: fix every problem (`--fix` fixes the obvious ones).
2. Test the computed values in `fs/tests/featurescript/<featureName>_test.fs`, as `docs/featurescripts/testing.md`
   says, and run `npx vitest run --project fs fs/tests/featurescript`. Geometry can be tested too, with the
   evaluator's OpenCascade kernel.
3. Show the dialog and writeup with the `feature-audit` skill, and iterate on the user's comments.

## Trying it in Onshape

These go through the browser and need no asking. Push, read the errors, fix them and push again until it works. A push
overwrites the team document's tabs of the same names, so if one holds something that isn't in git, tell the user first.

```
npm run fs -- push <featureName> --dry-run --to team    # what would be pushed
npm run fs -- push <featureName> --to team --notices    # the feature, with every studio it imports, then its errors
npm run fs -- notices "<Part Studio>" --to team         # its failed features and runtime errors
npm run fs -- view "<Part Studio>" --to team            # a picture of it
```

`team` (`[documents.team]` in `fs.toml`) is Team 4201's document. These reach it through the browser the user is signed
in to Onshape with, on the same computer, and spend no API calls; `docs/featurescripts/browser.md` sets it up. In a
cloud session, give the user the commands to run instead. Never use a plain `fs push`: that writes to FRCDesign's
backend.

Fix what the notices report, and push again. Adding the feature to a Part Studio the first time is done in Onshape, so
ask the user to.
