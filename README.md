# ECLIPSE (Electron)

A full rebuild of Eclipse as a desktop app, styled after the V.A.U.L.T. dashboard:
a rotating particle-sphere at the center, sparkline system stats on the left,
a command deck + schedule + activity feed on the right, and a chat dock at
the bottom.

## Run it

You need [Node.js](https://nodejs.org) installed first (this gives you `npm`).

```bash
cd eclipse-electron
npm install
npm start
```

That's it — no Python, no pip installs. Electron bundles its own Chromium +
Node runtime.

## Where things are

- `main.js` — the privileged process: reads real CPU/RAM/disk/battery stats,
  runs command-deck actions (screenshot, lock, sleep, volume, open folders),
  and reads/writes the local config file.
- `preload.js` — the only bridge between the page and `main.js` (kept narrow
  on purpose, for security).
- `index.html` / `style.css` / `renderer.js` — the UI itself: the particle
  sphere, sparklines, panels, chat, and voice.

## Gemini AI

Click the gear icon (top right) and paste in a free key from
https://aistudio.google.com/apikey. It's stored in a local JSON config file
in your OS's app-data folder — never sent anywhere except directly to
Google's API when you ask Eclipse something.

## Voice

Mic input uses the browser's built-in Web Speech API (no extra packages).
Text-to-speech uses the browser's built-in `speechSynthesis`. Both work
offline-ish but speech recognition specifically needs an internet connection
(it's cloud-backed in Chromium).

## What's real vs. decorative

- **System stats, command deck, directives, schedule, documents, activity
  feed, chat, voice** — all fully wired up and functional.
- **GPU usage** — shown as N/A. Reading GPU load cross-platform needs a
  native addon; wasn't worth the extra dependency for this pass.
- The three dots top-left are functional window controls (close / minimize
  / maximize), styled to match the reference image rather than looking like
  traffic lights.
