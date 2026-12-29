# Reaching Onshape through the browser

`fs` can reach Onshape through your signed-in browser instead of with API keys. That spends no API calls: Onshape's
limits count calls made with API keys and private OAuth apps, and not calls made from the browser with an Onshape
session ([API limits](https://onshape-public.github.io/docs/auth/limits/)). Onshape's page doesn't mention extensions.

It also reads what the API doesn't report: the FeatureScript notices pane, with compile errors and the real runtime
errors. So the whole loop runs from the terminal:

```
npm run fs -- push robotFrame --to team --notices   # push it, then show its compile errors
npm run fs -- notices "Frame example" --to team     # a Part Studio's failed features, and its notices
npm run fs -- view "Frame example" --to team        # a picture of it, Frame-example.png
```

## Setting it up

You need the Vitruvian Browser extension (Chrome or Edge), on the computer `fs` runs on. It lives in Team 4201's Hub
repository.

1. In the extension's popup, turn on **FeatureScript tools**. The browser asks for access to cad.onshape.com and
   127.0.0.1.
2. Run `npm run fs -- browser`, and paste the pairing code it prints in the popup. `--code` prints it again.
3. Open an Onshape document in a tab, and leave it open while you work.
4. The first time `fs` uses a document, it's refused. Click **Allow** in the popup, and run the command again.

## When it's used

- A document with `browser = true` in `fs.toml` (`team`) is always reached through the browser, so a push there can't
  spend API calls by mistake. It needn't be link-shared.
- `FS_BROWSER=1` reaches every document on cad.onshape.com that way. `FS_BROWSER=0` uses the API keys for all of them,
  as on a machine with no browser. Either can go in `.env`.
- `fs notices` and `fs view` always use the browser.
- An Enterprise's documents can't be reached this way: the extension works on cad.onshape.com only.

A cloud session can't reach the browser on your computer. Run these commands from a session on that computer.

## How it works

Nothing can call into a browser, so the extension asks for work:

1. While a command runs, `fs` listens on `127.0.0.1:47201` (`BrowserLink` in `fs/src/cli/browser.ts`).
2. While an Onshape tab is open, the extension polls that port.
3. `BrowserApi` hands each request over as a job. The extension makes it from the open Onshape tab, with its session.
4. For notices, the extension opens the tab in the background, opens the notices pane, and waits for its text to stop
   changing. Then it closes the tab. `--show` keeps it open, in front.

Commands running at once take turns on the port.

What keeps it safe:

- Each message carries an HMAC made with the pairing code, both ways. A web page, or another program on the port, can't
  hand the extension work. The code is in `~/.fs-browser`.
- The extension works only on documents allowed in its popup.
- It reads those documents, and changes tabs in their workspaces. It refuses anything else, such as creating versions,
  sharing, or deleting a document. So releases still need the API keys.

## Limits

- Onshape's rate limits per endpoint still apply (see [using-onshape.md](using-onshape.md#trying-changes-without-fs-push)).
  Running FeatureScript and changing features have low ones, with waits of hours.
- The notices pane is read by its place in Onshape's page, so a redesign of the page can break `fs notices`. The
  selectors are in the extension, in `readNotices`.
- Close a Feature Studio's tab before pushing it, as with any push.
