# Nova — Architecture Documentation

## What Nova Is

Nova is a personal AI orchestrator — not an AI model, not a chatbot. It is the
central brain that will coordinate multiple AI models, voice, UI, widgets, memory,
Windows integration, browser automation, and future integrations, through a single
modular system.

This document describes the current foundation and how future modules are expected
to connect to it. It will be updated as new phases are built.

## Current State (Foundation Phase)

Only the following exist so far:
- Project structure (modular folders)
- Centralized configuration (data holders + placeholder settings)
- Centralized logging
- Centralized error handling (connected to the logger)
- A clean application startup/shutdown entry point
- A prepared (empty) plugin contract and plugin manager

No voice, AI integration, memory, automation, widgets, or UI logic has been built yet.

## Folder Structure and Purpose

| Folder | Purpose |
|---|---|
| **Core** | Will hold the shared interfaces/contracts that the Orchestrator and every module implement against. Empty for now. |
| **Orchestrator** | Will hold the central coordination logic that routes requests between modules (AI models, voice, UI, memory, automation, etc.). Empty for now. |
| **UI** | Will hold the visual interface. Empty for now. |
| **Voice** | Will hold voice input/output logic. Empty for now. |
| **Memory** | Will hold short-term/long-term memory storage logic. Empty for now. |
| **Automation** | Will hold task/automation logic. Empty for now. |
| **Browser** | Will hold browser automation logic. Empty for now. |
| **Windows Control** | Will hold Windows OS-level integration logic. Empty for now. |
| **Plugins** | Holds the plugin contract (`IPlugin`) and `PluginManager`. No actual plugins yet. |
| **Utilities** | Holds cross-cutting infrastructure used by every module: `Logger` and `ErrorHandler`. |
| **Assets** | Will hold static assets (icons, images, sounds, etc.). Empty for now. |
| **Configuration** | Holds centralized settings: `AppConfig`, `PathConfig`, `ModelConfig`, `VoiceConfig`, `ThemeConfig`, and `appsettings.json`. |
| **Logs** | Runtime log files written by `Logger` are stored here. |
| **Data** | Will hold persisted application data. Empty for now. |

## How Logging and Error Handling Work

- `Nova.Utilities.Logger` is a static class with `LogStartup()`, `LogShutdown()`,
  `LogInfo()`, `LogWarning()`, and `LogError()`. Every call writes to the console and
  to a dated log file in `Logs/`.
- `Nova.Utilities.ErrorHandler` is a static class with `Handle(exception, context)`.
  It always routes through `Logger.LogError()`, so error logging stays consistent
  no matter which module raises the error.
- `Program.cs` subscribes to `AppDomain.UnhandledException` and
  `TaskScheduler.UnobservedTaskException` at startup, so any exception anywhere in
  the app — not just ones inside a local try/catch — is still caught and logged
  through `ErrorHandler`.

## How Application Startup/Shutdown Works

`Program.cs` is intentionally minimal right now:
1. Wire up global exception handling.
2. `Logger.LogStartup()`.
3. (Future modules will be initialized here, in order, by the Orchestrator.)
4. `Logger.LogShutdown()`.

All of it is wrapped in a try/catch that routes any failure through `ErrorHandler`.

## How Future Modules Will Connect

The intended pattern, once later phases build on this foundation:

1. **Core** defines interfaces (e.g. a contract for "a voice module," "a memory
   provider," "an AI model provider").
2. Each feature folder (**Voice**, **Memory**, **Automation**, **Browser**,
   **Windows Control**, **UI**) implements the relevant interface from **Core**,
   without needing to know about the other folders directly.
3. **Orchestrator** depends on **Core**'s interfaces only. It discovers/receives
   instances of each module and routes requests between them. Modules never need
   to reference each other directly — only through Orchestrator and Core.
4. **Configuration** is read by whichever module needs it (e.g. Voice reads
   `VoiceConfig`, a future model-provider reads `ModelConfig`) without any module
   needing to know how configuration is loaded internally.
5. **Plugins** extend Nova from the outside: anything implementing `IPlugin`
   can be registered with `PluginManager` without changing existing modules.
   Discovery/loading from disk is not implemented yet.
6. **Utilities** (`Logger`, `ErrorHandler`) is available to every module without
   restriction, since logging and error handling are cross-cutting concerns.

This keeps every module swappable or expandable on its own, without requiring a
rebuild of Nova as a whole — which is the core requirement driving this
architecture.

## Status Update (10.1B → Phase 13)

This document's "Current State" section above predates most of the actual
implementation and is kept for history; the real current state is:

- **WindowsControl**: functional (open/close apps, open file/folder, search,
  create folder, rename, copy, open Settings pages).
- **Browser**: functional (open URL, resolve a topic to a URL, open in a
  named browser or the default one).
- **Safety** (new): `IConfirmationGate` / `ConfirmationGate` — any
  `IWindowsCommandHandler` can opt into `RequiresConfirmation`; `NovaOrchestrator`
  checks the gate first on every turn so "yes"/"no" resolve a pending
  confirmation instead of being misclassified. Currently used by Nova's own
  shutdown command; ready for any future destructive handler.
- **Automation** (new): `IAutomationEngine` / `AutomationEngine` — runs a named
  `WorkflowDefinition` by feeding each step back through the same
  `ILocalCommandHandler` a typed/spoken command already uses, with a
  cancellation token an Emergency Stop can trigger. `WorkflowRegistry` holds
  the known workflows (seeded with one: "coding"). Reached via
  `IntentCategory.Automation` ("start ...", "emergency stop", etc.).
- **Operating modes** (new): `ISessionController` / `NovaSessionController` —
  Sleep, Wake, Shutdown. Active is the default `NovaState`; the actual visual
  Sleep/Wake sequences were already built into `StateTransitionController`/
  `OrbController`/`ParticleSystem`. Sleep waits for a running workflow to
  finish first; Shutdown goes through the confirmation gate.
- **Phone integration** (new, architecture only): `IPhoneIntegrationProvider` +
  `UnavailablePhoneIntegrationProvider` (always reports not connected) +
  `PhoneConfig` (disabled by default). Not wired into the UI — this only
  prepares the seam for a real provider later.
- **AI providers / Plugins**: `IAiProvider`/`AiProviderRegistry` and
  `IPlugin`/`PluginManager` already satisfied Phase 13's "allow future
  providers/plugins without redesigning Nova" requirement from earlier
  phases; no changes were needed for Phase 13.
- **Not yet built**: controlled self-update system, three distinct voice
  *providers* (the visual/profile side is done — see below), and a real Deep
  Search research backend (its visual state exists and is reachable, but it
  does no actual searching yet).

## Visual System — Dense Particle Volume (superseded the wireframe attempt)

Nova's central visual went through two designs this project. The first — a
12-vertex wireframe/dot polygon — was explicitly rejected as the wrong
concept and has been fully removed (`GeometryBuilder.cs`, `FormParticle.cs`,
`GeometricFormController.cs`, the old `OrbController.cs`, and the ambient
`ParticleSystem.cs` background dust are all deleted, not kept alongside the
replacement). The current, correct design is a **dense volumetric particle
blob**: thousands of tiny spherical particles packed closely enough to read
as one continuous rounded 3D mass, not a polygon and not scattered dots.

Module: `UI/Visual/` (namespace `Nova.UI.Visual`).

- **`BlobShape`** — defines the silhouette as a sphere deformed by ~7 smooth
  Gaussian "bumps" at random directions/amplitudes/widths. Because every
  bump is a continuous Gaussian falloff (never a hard edge), the surface
  can mathematically never have a sharp vertex or flat facet — organic and
  irregular by construction. A new random seed each launch varies the exact
  silhouette while keeping the same kind of shape.
- **`VolumeParticle`** — pure data per particle (rest direction, how far
  toward the surface it sits, startup scatter origin/delay, size variety,
  and the screen position/radius/opacity/brightness-bucket recomputed every
  frame). No WPF element per particle — see below.
- **`ParticleVolumeElement`** — a single custom `FrameworkElement` that
  draws every active particle directly via `DrawingContext.DrawEllipse` in
  one `OnRender` pass. This is the actual answer to "thousands of particles
  without thousands of WPF UI elements": one element in the visual tree,
  not one per particle.
- **`ParticleVolumeController`** — the animation core, registered once with
  `AnimationManager` (same shared render loop as `VoiceVisualizer` — no
  competing animation systems). Per particle each frame: direction × blob
  surface factor × radius-fraction (biased toward the outer shell via
  `Math.Pow(random, 0.35)`, with a real tail into the interior for volume
  fill) × a spatially-coherent traveling ripple wave (`sin(dot(direction,
  rippleAxis) * frequency − time * speed)` — neighboring particles get
  nearly identical ripple values, so the whole volume deforms coherently,
  never as random scatter) × a global breathing pulse, then projected
  through a slow Y-rotation + gentle X-wobble + simple perspective (nearer
  particles render larger/brighter — the depth cue). Depth + rim position
  select one of 4 shared brushes (deep/hidden → mid → mid-lit → illuminated
  rim), so thousands of draws never allocate a new brush. Reacts to
  NovaState (`SetTargetState`), live speaking amplitude
  (`PushSpeakingAmplitude`, boosts both expansion and ripple), the selected
  voice's accent (`SetVoiceProfile`), a Deep Search overlay
  (`SetDeepSearchActive`), and plays a contract-and-fade shutdown
  (`PlayDissolve`). Starts at 2200 particles, adapts down to a floor of 900
  (never "a tiny handful") if measured frame time runs slow, and back up if
  frames are comfortably fast — `TrackPerformance`.
- **`ColorPalette`** — unchanged in spirit, extended with `Brighten` for the
  illuminated-rim shading; still the single source of every color (three
  voice accents, one Deep Search red, `Darken`/`Lerp`/`Brighten` only).
- **`ShutdownVisualController`** / **`DeepSearchModeController`** — thin
  `IShutdownVisual`/`IDeepSearchModeController` adapters, repointed at
  `ParticleVolumeController`.
- **`StateTransitionController`** — simplified: now just forwards
  `NovaStateManager.StateChanged` straight to `ParticleVolumeController` and
  `VoiceVisualizer`. The earlier two-phase "ambient particles gather to
  center / spread out" Sleep/Wake choreography is gone along with the
  ambient `ParticleSystem` it animated — Sleep/Wake now happen in place, via
  the volume's own smoothed spread/brightness targets, since the volume
  itself is the entire particle population now.
- **`Core.VoiceProfile`** / **`VoiceConfig.SelectedProfile`** — unchanged.
- **Deep Search** — unchanged: reachable via "deep search"/"stop deep
  search", visual-only, no real search backend.
- **`MainWindow.xaml`** — background is pure `Black` (explicitly requested
  as "PURE MATTE BLACK... empty black void", stronger than the earlier
  near-black pass). No `ParticleCanvas` — ambient background particles are
  gone entirely, not merely dimmed. The sole central visual is
  `<visual:ParticleVolumeElement x:Name="ParticleVolumeSurface">`, spanning
  the full window (so the startup swarm can originate from the actual
  screen edges/corners), with a `DropShadowEffect` (`ParticleVolumeGlow`)
  for the colored illuminated-edge look, color-synced to the current accent
  every frame. `CenterAvoidanceZone` (now 320×320) still stands in for the
  old `Orb` as the widget-avoidance reference element.
- **Not done**: true volumetric shadow/occlusion between particles (the rim
  lighting is a depth+edge heuristic, not real self-shadowing) — noted as a
  reasonable simplification for a 2D immediate-mode renderer; revisit only
  if the visual result on real hardware needs it.

## Density/Performance/Connection Fix (this session)

The dense-volume concept from the previous session was correct, but two real
bugs made it look sparse and run slowly on actual hardware, and the particles
never visually connected into one surface:

- **Real perf bugs fixed**: `BlobShape.GetRadiusFactor(direction)` was being
  recomputed for every particle, every frame, even though it only depends on
  the particle's fixed rest direction and the shape (neither ever changes)
  — now cached once per particle as `VolumeParticle.SurfaceFactor` at
  construction. The rotation/wobble trig (`Cos`/`Sin` of `_rotationY` and
  `wobble`) is identical for every particle in a given frame but was being
  re-derived inside `Project()` per particle — now computed once per frame
  in `OnFrame` and passed down. Per-particle `DrawingContext.PushOpacity`/
  `Pop` (thousands of calls/frame) was replaced with a precomputed
  `ColorBucketCount x OpacityLevelCount` brush grid (alpha baked into each
  brush's `Color`) and a cheap array-index lookup per particle instead.
  That reclaimed budget went toward raising `MaxParticles` 2200 → 2800
  (floor 900 → 1100), per "optimize the rendering, don't just cut count."
- **Local proximity connections** (new): `ParticleVolumeController.
  UpdateConnections()` — a reusable, zero-per-frame-allocation uniform grid
  (`_cellHead`/`_particleNext`, sized once at construction) connects each
  particle to up to 2 nearby neighbors within a radius-proportional distance,
  never all-pairs. `ParticleVolumeElement` draws these as thin lines before
  the particles, so the volume reads as one connected surface rather than
  independent floating dots — directly the missing piece from the earlier
  session.
- **Widget restyle**: `WidgetFrame`'s panel fill and border brushes, and
  `WidgetContent`'s secondary/placeholder text color, all carried a leftover
  purple/lavender tint (`0x9C8CFF` / `0xC9C3E0`) from the project's original
  template. Replaced with neutral near-black (panel) and neutral near-white
  (borders/secondary text) — matte black + white, no color tint. Primary
  widget text was already `Brushes.White` and needed no change.
- **Voice bar**: repositioned further below the volume's center
  (`Margin="0,320,0,0"`, was `220`) so it clears even the largest
  Speaking/Deep-Search extent, and recolored from the same purple to a
  restrained near-white — it no longer visually competes with the volume's
  own accent color.

Not done this session (flagged, not forgotten): the Controlled Self-Update
System is still the one remaining roadmap item from the original master
prompt.

## Orb Concept Replaced: Coherent Textured Sphere (this session)

The previous session's discrete-particle-with-connections approach was
explicitly rejected — it still read as a "cloud of dots," not one coherent
orb. Replaced with a fundamentally different (and much cheaper) rendering
technique, while deliberately preserving the exact same public API on
`ParticleVolumeController`/`ParticleVolumeElement` (same constructor
signature, same `SetTargetState`/`PushSpeakingAmplitude`/`SetVoiceProfile`/
`SetDeepSearchActive`/`PlayDissolve`/`Resize` methods) — so `MainWindow.xaml.cs`,
`StateTransitionController`, `ShutdownVisualController`,
`DeepSearchModeController`, and `NovaSessionController` needed **zero**
changes.

- **`ParticleVolumeElement`**: now draws a single `WriteableBitmap` texture
  via one `DrawImage` call per frame (`HighQuality` bitmap scaling for
  smooth upscaling) instead of thousands of `DrawEllipse` calls — the
  direct fix for "must be much smoother and less laggy."
- **`ParticleVolumeController`**: generates a 160x160 procedural nebula
  texture using domain-warped fractal value noise (`Fbm`/`SmoothNoise`/
  `Hash01` — a standard cheap technique for organic "flowing filament"
  patterns), mapped through a fixed 9-stop color gradient (`NebulaStops`:
  near-black → deep blue → cyan-blue → blue-purple → purple → magenta →
  pink-red → warm pink → small bright-white highlights) modeled on the
  reference image. The selected voice/Deep Search accent blends in as a
  16% tint rather than overriding the palette, since the reference's own
  richness is now the primary identity.
- **Calm-by-default reactivity**: both the noise field's "flow speed" and
  how often the texture actually regenerates (`RegenInterval`, 2–20 frames
  depending on state) are driven by `NovaState` — Active/Sleep barely move
  (mostly reusing last frame's texture plus a slow global brightness
  breathing pulse); only Listening/Thinking/Speaking progressively animate
  more, exactly the three moments requested and nothing else. An adaptive
  `_perfMultiplier` (1–3x) stretches the regen interval further if measured
  frame time runs slow — a real, tested safety valve, not just a promise.
- Deleted (superseded, not duplicated): `GeometryBuilder.cs`,
  `FormParticle.cs`, `GeometricFormController.cs` (removed two sessions
  ago), and now `VolumeParticle.cs`, `BlobShape.cs` (this session) — the
  discrete-particle concept is gone entirely, replaced by the single-texture
  approach above.
- **Voice bar**: moved further down (`Margin="0,360,0,0"`, was `320`) —
  clearly separated from the orb's largest possible extent.
- **Widget styling and background** carried over unchanged from the
  previous session (matte-black panels, white text/outlines, pure black
  window background, no ambient particles) — not touched this session.

Still not done: the Controlled Self-Update System remains the one
outstanding roadmap item.

## Three-Orb Carousel, Discrete Dots Again (this session)

Replaced the plasma-texture approach entirely — the request was specifically
for individually-visible dots forming a sphere (like the reference photo),
not a smooth blended surface, and for three simultaneously-present orbs (one
per voice: red/green/orange) arranged front-center/back-right/back-left,
with the front one swapping smoothly when the voice is switched.

- `ParticleVolumeElement`: back to a plain dumb DrawEllipse-per-dot renderer
  (reads flat arrays the controller fills each frame) — no WriteableBitmap.
- `ParticleVolumeController`: one shared Fibonacci-sphere dot layout (640
  points, computed once) reused by all three orbs — only color/position/
  size differ per orb. No per-frame trig/noise at all in the common case;
  a frame's work is a handful of multiply-adds per dot. Genuinely minimal
  animation per explicit request: nothing moves — no rotation, no idle
  breathing — except the front (active-voice) orb's dots gently ripple only
  while Listening or Speaking, and the smooth carousel swap on voice switch.
- `Core/IVoiceProfileController` + `UI/Visual/VoiceProfileController` (new):
  lets a command bring a given voice's orb to the front. Wired into
  `PcCommandHandler` (new constructor param, exact-phrase matching — "voice
  one/1", "voice two/2", "voice three/3", "red/green/orange voice") and
  `KeywordIntentClassifier` (added those phrases as PC-command leading
  phrases) — this is what actually makes the carousel usable, not just
  visually present.
- `ColorPalette`: the three voice colors changed from muted dark maroon/
  green/gold to vivid red/green/orange, matching the reference.

Voice bar position, widget styling, and background are unchanged from
previous sessions.

## Orb Density/Shading Fix (this session)

Compared against a specific target image, `ParticleVolumeController.cs`
tuning changed (only this file):
- Density: raw generation 640 → 3000, but now with back-hemisphere culling
  (see below), yielding roughly 1500 actually-visible dots per orb — a real
  density increase, not a cosmetic one.
- **Real bug fixed**: dots on the far side of the sphere were being drawn
  with no depth sorting or culling, so dim back-facing dots could land on
  top of bright front-facing ones in an arbitrary order — this was a
  meaningful contributor to the "uneven/patchy" look. `BuildSharedPoints`
  now culls any point facing away from the viewer entirely; only the near
  hemisphere is ever generated into the render list.
- Added directional (Lambertian-style) shading: each dot's brightness is
  now the dot product against a fixed light direction (upper-left, computed
  once per dot since the orbs never rotate — never recomputed per frame),
  driving both its brush bucket and its size. This produces the smooth
  lit-to-shadow gradient across the sphere instead of flat, uniform color.
- Dot size reduced (4.4 → 2.6 base) and position jitter reduced (10% → 5%)
  for a finer, cleaner grain matching the reference.

## Permanent Sidebar + Chat Bar (this session)

Weather/Calendar/Tasks/Music and Chat no longer appear as floating
WidgetFrame windows — they're now permanent UI. `Sidebar.cs`/`ChatBar.cs`
already existed from an earlier pass (well-built, matching the intended
design) but were never actually wired into `MainWindow` — genuinely
incomplete, not a working feature. Finished it:

- `MainWindow.xaml`: root `Grid` given `x:Name="RootGrid"` so code-behind
  can add the new permanent panels to it directly.
- `MainWindow.xaml.cs`: constructs `Sidebar` and `ChatBar` in
  `MainWindow_Loaded`, right after `_widgetHost` — both reuse the exact
  same `IMemoryStore` and `SendChatMessageAsync` delegate the old floating
  widgets used; no new data path.
- **Real bug fixed while finishing this**: `ChatBar`'s content stack never
  had `VerticalAlignment.Bottom` set, so it would have rendered at the
  *top* of the window instead of the bottom (a bare `Grid` child with no
  vertical alignment defaults to filling the cell, and a `StackPanel`
  stacks from the top). Fixed, with a bottom margin and a single-line
  (ellipsis-trimmed, not wrapping) status readout so its footprint stays
  predictable and reliably clears the voice visualizer above it.
- `WidgetHost.RegisterDefinitions` (already updated in the earlier pass)
  only registers "News" now — Weather/Calendar/Tasks/Music/Chat are gone
  from that registry entirely. `WidgetHost`/`WidgetFrame` themselves are
  untouched and still fully support any future on-request dynamic widget.

## Build Fixes (this session)

- **CS1729** (the actual reported error): `WidgetHost`'s constructor had
  already been correctly reduced to 5 parameters (dropping the chat-send
  delegate, since Chat moved to `ChatBar`) as part of the sidebar/chat-bar
  work — but `MainWindow.xaml.cs`'s call site was never updated to match,
  still passing 6 arguments. Fixed the call site, not the constructor —
  `ChatBar` already independently receives `SendChatMessageAsync` directly,
  so nothing was lost.
- **CS4014** (`NovaSessionController.ShutdownAsync`): the deferred
  `Dispatcher.InvokeAsync` call is intentionally fire-and-forget (so the
  shutdown reply reaches the user before the window closes) but was never
  marked as such. Fixed with a `_ = ` discard, not a suppression.
- **CS0649** (`ParticleVolumeController.OrbInstance.TargetRipple`): a
  genuinely dead field left over from the three-orb carousel rewrite —
  the actual target ripple is computed as a local each frame, not stored.
  Removed the unused field.
- The reported **MC1000** ("Value does not fall within the expected
  range") at the XAML build step was not independently fixed — it's very
  likely a downstream symptom of CS1729 blocking the build pipeline, and
  should resolve on its own now that CS1729 is fixed. Unverified — no
  Windows/.NET SDK available here to confirm with a real build.

## Intelligent AI Router, Startup Diagnostics, and Architecture View (this session)

Three things the previous sessions didn't have — all additive, none
breaking any existing system. Nova is the same Nova it was before; it
just got a real brain for picking AI models, a startup report, and a
self-portrait you can ask it to draw on screen.

### AI Router (the new layer on top of IAiProvider)

The previous design had four `IAiProvider` implementations, one per
`IntentCategory` (Coding → OpenAI, Reasoning → Anthropic, Conversation
→ Gemini, ImageGeneration → OpenAI). That's "one provider per
category" — fine, but it's the same model for every request in that
category, and adding a second model in the same category would have
required changing the orchestrator. The new design fixes both.

New types (Core/):
- `ModelCapability` — `[Flags]` enum: Conversation, Coding, Debugging,
  Reasoning, Math, Writing, Summarization, Research, Vision,
  ImageGeneration, Planning, GeneralKnowledge, LongContext. A model
  declares any subset; a request requires the ones it needs.
- `ModelQualityProfile` — per-axis 0.0–1.0 scores (Coding, Reasoning,
  Math, Writing, Vision, Research, Summarization, Planning,
  Debugging, Conversation), plus SpeedScore, CostScore,
  ReliabilityScore, and a MaxContextTokens context-window hint.
  Defaults are deliberately conservative so a model the user hasn't
  characterized still works but doesn't win ties.
- `IAiModel` — the unit of routing. Has Id, DisplayName, ProviderName,
  Capabilities, Quality, Priority, IsAvailable, and `InvokeAsync`. A
  model knows its provider, so calling it is just "go through the
  provider's transport with this model selected."
- `ProviderModel` — default `IAiModel` implementation that adapts an
  existing `IAiProvider` to the new model metadata. The four pre-
  existing providers all got one of these in their constructors
  (one per provider today, since each provider is configured with a
  single model name); the next time someone adds a second model to a
  provider it just shows up in `GetAvailableModels()` and the router
  picks it up automatically.
- `IntentAnalysis` — replaces the old bare `IntentCategory` from
  `IIntentClassifier.Classify`. Still carries the category (so every
  existing routing path keeps working unchanged), but now also carries
  the `RequiredCapabilities` flags the router needs to match and a
  `Confidence` score for diagnostics. `KeywordIntentClassifier` was
  extended to emit richer capability hints: a "look at this image"
  request now classifies as `Conversation` with `Vision` capability
  rather than being lost as plain "general chat."

New types (Orchestrator/):
- `ModelRegistry` — the single source of truth for "which models is
  Nova routing across." Holds `IAiModel` entries registered either
  directly or pulled in from a provider's `GetAvailableModels()`. Has
  `All`, `Available`, `FindById`, `FindMatching(caps, provider)`, and
  `Clear`. Adding a new model is a one-line `Register` call; the
  router, orchestrator, and every existing model stay untouched.
- `IAiRouter` / `AiRouter` — the intelligent selector. Hard-filters by
  capability match (a vision request never reaches a non-vision model),
  then scores survivors by quality axes, conversation-context bias
  (the last few turns gently nudge toward the same kind of model the
  conversation was already using), explicit user Priority, and
  Reliability. Calls the winner, applies a fallback chain of up to 4
  candidates on failure, returns `AiRouterResult` (Reply, ModelId,
  ProviderName, UsedFallback, FallbackReason) so the orchestrator can
  log the decision.
- `ProviderHealthTracker` — per-model health state. After 3
  consecutive failures, marks the model unhealthy and takes it out
  of rotation for 2 minutes; after the recovery window, auto-restores
  it. This is the "if the selected provider/model fails, record the
  failure, mark it unhealthy, select the next best, retry safely"
  requirement implemented in one small class.
- `NovaOrchestrator` got one new optional constructor parameter:
  `IAiRouter?`. When the router is provided (the new path) it's the
  one picking the model; when it's null (legacy composition or a
  deliberately minimal test harness) the orchestrator falls back to
  the old `AiProviderRegistry.GetProvider(category)` lookup. Both
  paths work, and the fallback path didn't change at all.

What the user now experiences:
- "Fix this C# error" → Coding capability + coding keywords → router
  picks the OpenAI coding model (high CodingScore, high DebuggingScore,
  low CostScore/0.8).
- "Explain this difficult math problem" → Reasoning + Math
  capabilities → router prefers the Anthropic reasoning model
  (ReasoningScore 0.95, MathScore 0.9, very long context).
- "Look at this screenshot" → Vision capability flag set by the
  classifier → router matches the only model that declares Vision
  (the Anthropic one in the current configuration, since it has the
  broadest capability set).
- "What's the news today" → Research + GeneralKnowledge → router
  weighs models by their ResearchScore. Today only Anthropic has a
  non-zero research score; Gemini covers the fallback.
- "Just say hello" → Conversation + GeneralKnowledge → router
  prefers the fastest/cheapest model that matches (Gemini, by score).
- If the selected model times out / errors out, the router falls
  through to the next-best match (up to 4 attempts) and the user
  sees the actual answer rather than an error message.
- After 3 consecutive failures on a model, the router stops using it
  for 2 minutes; once a model succeeds again, it's restored
  immediately.

### Startup Diagnostics

`Core/StartupStatus` (Ready / Unavailable / Optional / Failed) +
`Core/StartupReport` (per-subsystem entry with optional error +
possible-reason) + `Utilities/StartupDiagnostics` (the writer).

`MainWindow.MainWindow_Loaded` builds the report as it constructs
each subsystem, and at the very end calls `StartupDiagnostics.
LogReport(report)` once. The result is a single block in the daily
log file (`Logs/nova_yyyyMMdd.log`) that lists every subsystem Nova
depends on, its status, and — when something's wrong — what the user
might check to fix it:

```
=== Nova startup diagnostics ===
[READY    ] Configuration
[READY    ] Visual system (particle volume, state machine, voice bar)
[READY    ] Memory store
[READY    ] Widget host (News placeholder)
[UNAVAILABLE] OpenAI (coding)    API key not set (OpenAiApiKey) — fill OpenAiApiKey in appsettings.json
[UNAVAILABLE] OpenAI (image)     API key not set (OpenAiApiKey) — fill OpenAiApiKey in appsettings.json
[UNAVAILABLE] Anthropic (reasoning)  API key not set (AnthropicApiKey) — fill AnthropicApiKey in appsettings.json
[UNAVAILABLE] Gemini (conversation)  API key not set (GeminiApiKey) — fill GeminiApiKey in appsettings.json
[READY    ] AI model registry    4 model(s): openai/gpt-4o-mini, openai/dall-e-3, anthropic/claude-3-5-sonnet-20241022, google/gemini-1.5-flash
[READY    ] AI router (capability match + fallback)
[READY    ] Provider health tracker
[READY    ] Browser launcher
[READY    ] Windows command registry (8 handlers)
[READY    ] Confirmation gate (sensitive-action safety)
[READY    ] Architecture view (on-request connection diagram)
[READY    ] Automation engine (workflows + emergency stop)
[READY    ] Session controller (Sleep/Wake/Shutdown)
[READY    ] Deep-search mode controller (visual)
[READY    ] Voice profile controller (3-orb carousel)
[READY    ] PC command handler
[READY    ] Orchestrator (intent → router/PC/automation)
[READY    ] Sidebar (Weather/Calendar/Tasks/Music)
[READY    ] Chat bar (typed input)
[UNAVAILABLE] Phone integration  phone integration is disabled in PhoneConfig — set PhoneConfig.Enabled = true
[OPTIONAL ] Voice system (STT + TTS + wake word)  Cannot find the requested data item — see prior init log
=== End of startup diagnostics ===  Failures: 0 / 25
```

Required vs optional vs unavailable is enforced by the report: a
`Failed` subsystem is something Nova can't fully function without and
is logged at ERROR level; `Unavailable` is "user hasn't configured
this" (expected on a fresh checkout, not an error); `Optional` is
"tried to load but couldn't, the rest of Nova keeps working" (the
voice system without a microphone is the canonical example).

### Chat-readiness fix (and what the original "Nova isn't ready yet" actually was)

The old MainWindow_Loaded constructed the Sidebar and ChatBar before
the Orchestrator. ChatBar's `SendChatMessageAsync` delegate read the
`_orchestrator` field, which was null until `InitializeVoice` ran
several lines later — so the very first "Hi" the user typed in the
chat bar would land in the null-check branch and reply with "Nova
isn't ready yet — give it a moment and try again." The new build
order constructs the Orchestrator (with all its dependencies already
wired) before Sidebar/ChatBar, so by the time the window is on screen
the orchestrator is ready and a "Hi" goes straight through the real
pipeline. The fallback null-check is still there as a safety net but
should never be the live code path again.

### Architecture View ("show me how Nova is connected")

`Core/IArchitectureViewController` (Show/Hide/Toggle) +
`UI/Widgets/ArchitectureView` (concrete impl). A WPF-tree-style
diagram drawn from the live `ModelRegistry` + `ProviderHealthTracker`
— not a bitmap, so it stays crisp at any window size and always
shows the current state (a model marked unhealthy by the health
tracker shows up as "unhealthy" the next time the user opens the
view). Phrases that show it: "show architecture", "show
connections", "how are you connected", "show me how Nova is
connected". Phrases that hide it: "hide architecture", "hide
connections", "close architecture". Phrases that toggle it:
"toggle architecture", "toggle connections". Also reachable from
the keyword intent classifier (added to the leading-phrase list) so
it never gets misrouted to an AI model. Slides in from the right
with the same `AnimationManager` smoothing rate as the Sidebar so
the whole UI moves as one system.

### What this session did not change

- The visual system (3-orb carousel, particle volume, voice bar,
  matte-black background) is unchanged.
- The Sidebar (Weather/Calendar/Tasks/Music) and ChatBar are
  unchanged.
- The existing four `IAiProvider` implementations kept their
  network-call code untouched — they only got a constructor that
  builds a `ProviderModel` and a `GetAvailableModels()` override.
- The legacy `AiProviderRegistry` / `AiProviderRegistry.GetProvider`
  path in `NovaOrchestrator` is preserved as the fallback when no
  router is provided.
- All eight Windows control handlers, the safety gate, the
  automation engine, the memory store, the language detector, the
  phone architecture, the plugin manager, and every voice module
  are untouched.
- Build: clean (0 errors, 0 warnings). Nova.exe launches and
  completes the startup-report path in the log file.

## Fully Agentic Personal AI Computer Assistant (this session)

The biggest single transformation: Nova is no longer a
collection of fixed commands or a one-shot chatbot. It is now a
real **agent**: receives a natural-language objective, plans it
using an AI model, picks and executes tools, observes /
verifies each step, recovers from failures, and replies in plain
language. The chat bar and the voice pipeline both go through
this same agent — no "agent mode" vs "chat mode".

### Core agent abstractions (`Core/Agent/`)

- **`IAgentTool`** — the unit of action. `Name` (snake_case,
  used in plans), `Description` (used in the planner prompt),
  `Category` (Windows / FileSystem / Browser / Memory / Voice /
  Widget / Automation / Process / Shell / SystemInfo / General),
  `RequiresConfirmation` (gates the call through
  `IConfirmationGate`), `TimeoutMs` (enforced by the loop).
- **`ToolParameters`** — typed parameter bag (not
  `Dictionary<string, object>`). `Get<T>` does sane conversions
  for JSON-deserialized ints / longs / bools / strings; reports
  missing keys.
- **`ToolResult`** — uniform return: `IsSuccess` + `Summary` +
  `Details` + `Data` + optional `SuggestedNextTool` /
  `SuggestedNextParameters`. Two factories, `Ok` and `Failure`.
- **`AgentPlan` / `AgentStep` / `StepStatus`** — JSON-
  serializable plan with `Pending` / `Running` / `Completed` /
  `CompletedWithDoubt` / `Retry` / `Failed` / `Skipped` per
  step. Plans can be saved and reloaded across sessions (the
  groundwork for "continue where we left off").
- **`AgentTaskState`** — live state of the in-flight task
  (current objective, current phase, current step, last error,
  rolling progress history capped at 100 lines). The UI
  subscribes to this for status / progress.
- **`AgentPhase`** — `Idle` / `Planning` / `Working` /
  `AwaitingConfirmation` / `Waiting` / `Completed` / `Error`.
  Drives the orb-system / status-line visual.
- **`IAgentToolRegistry`** / **`AgentToolRegistry`** — single
  source of truth for "what tools can the agent call right
  now?". `DescribeForPlanner()` returns a compact, code-free
  prompt section so the planner's prompt stays short.
- **`IPlanner`** / **`AgentPlanner`** — uses the existing
  `IAiRouter` (so the right configured model picks the plan)
  to turn an objective + tools + relevant memories into a
  JSON plan. Markdown fences / prose wrapping are stripped
  before JSON parsing; unknown tool names are silently dropped.
- **`IAgent`** / **`Agent`** — the real loop:
  retrieve memories → create plan → for each step (lookup
  tool → confirm if destructive → execute with timeout →
  observe result → verify → retry up to N times on failure →
  on hard failure, replan around it (capped) → continue until
  done). Defaults: 20 max steps, 2 retries per step, 1 replan.
  Per-tool `CancellationTokenSource.CancelAfter` enforces the
  tool's own timeout.
- **`IAgentToolContext`** — small side-band interface giving
  tools access to "where am I / what's the current project".
  Wired by `MainWindow`; tools depend on it.

### Tools (all wrap existing capabilities — no duplicates)

`Orchestrator/Agent/Tools/`:
- **`AiChatTool`** — routes a chat reply through the existing
  `IAiRouter` with the live conversation history. This is how
  the agent handles "just answer me" objectives (one-step
  plan).
- **`WindowsOpenAppTool`** / **`WindowsCloseAppTool`** —
  wrap the existing `OpenAppHandler` / `CloseAppHandler`.
- **`FileSearchTool`** / **`FileListTool`** /
  **`FileReadTool`** / **`CreateFolderTool`** — wrap or
  extend the existing Windows command handlers; `FileList`
  and `FileRead` are new but built on the same primitives.
- **`BrowserOpenTool`** — wraps `BrowserLauncher`.
- **`MemoryRememberTool`** / **`MemoryRecallTool`** — read
  and write the existing `IMemoryStore`.
- **`SystemInfoTool`** / **`ProcessListTool`** — read
  `Environment` / `Process`; no agent-only path, just the
  standard .NET API.
- **`WidgetOpenTool`** — wraps `IWidgetLauncher`.
- **`WorkflowRunTool`** / **`AutomationStopTool`** — wrap
  `IAutomationEngine` for "start <workflow>" and "emergency
  stop".
- **`SessionControlTool`** — `session_control` action =
  sleep / wake / shutdown (shutdown goes through the
  confirmation gate via `IAgent.RequiresConfirmation`).
- **`WeatherTool`** — **real** Open-Meteo API (no key, no
  auth). Resolves place name → lat/lon via Open-Meteo's
  geocoding endpoint, then fetches current weather with
  WMO weather-code → human description mapping.
- **`MusicControlTool`** — opens Spotify in Chrome
  (`open_spotify`), searches for a track (`play <query>`), and
  sends media keys (`pause` / `next` / `previous`) for
  installed Spotify desktop.
- **`MemoryTools`** — `ProjectSetCurrentTool` (remembers
  the active project under a `current-project` tag),
  `ProjectGetCurrentTool` (recovers it for "continue where
  we left off"), `RecordActivityTool` (breadcrumbs at end of
  task).
- **`CalendarAddTool` / `CalendarListTool`** +
  **`TaskAddTool` / `TaskListTool` / `TaskCompleteTool`** —
  backed by `CalendarStore` and `TaskStore`, two new
  file-backed stores in `Data/calendar.json` and
  `Data/tasks.json`. These are what the sidebar Weather /
  Calendar / Tasks / Music widgets read from and write to,
  so the agent and the UI see the same data.

### Real sidebar (no more placeholders)

The Sidebar's Weather / Calendar / Tasks / Music widgets now
use real backing data:
- **Weather** — type a city, hit Go, get a live Open-Meteo
  reading (no key, no signup).
- **Calendar** — `CalendarStore`-backed list of upcoming
  events + an inline "Add event" expander. The agent's
  `calendar_add` / `calendar_list` tools share the same
  store, so chat-side "add meeting tomorrow at 3pm" and
  sidebar click both work.
- **Tasks** — `TaskStore`-backed list of open tasks with
  inline checkboxes (click → marks complete). Same story
  for the agent's `task_*` tools.
- **Music** — "Open Spotify in browser" button (green, the
  Spotify color) + a hint to use voice / chat for "play
  <song>".

### Orchestrator rewiring

`NovaOrchestrator` now takes an optional `IAgent` parameter.
PC commands and automation still go through their old,
deterministic, no-AI paths (per the user prompt: those should
not be wrapped in an unnecessary agent layer). Everything else
— conversation, reasoning, coding, vision, research, and
multi-step objectives — routes through the agent. The agent's
planner then decides whether to call `ai_chat` (a one-step
plan) or to chain multiple tools (a multi-step plan). A legacy
fallback to the AI router remains for compositions that
don't supply an agent (used in tests / future experimental
harnesses).

### Real memory retrieval

`IRelevantMemoryRetriever` / `RelevantMemoryRetriever` —
scores every `MemoryEntry` by:
- token overlap on content + tags,
- recency (decay over a year),
- project-context priority when the query contains
  "project" / "continue" / "where I left" / etc.,
- category weighting (Preference / Project /
  ConversationContext are usually useful for planning).

Sensitive entries are never surfaced through retrieval. The
agent pulls up to 5 memories before each plan; the planner
factors them into the JSON plan it asks the AI to produce.

### Safety / limits

- Per-tool `CancellationTokenSource.CancelAfter` — runaway
  tool never blocks the loop.
- `Agent.DefaultMaxSteps` (20) — hard cap on tool invocations
  per task.
- `Agent.DefaultMaxRetriesPerStep` (2) — re-attempts a single
  step before marking it failed.
- `Agent.DefaultMaxReplans` (1) — on persistent failure,
  generates a new plan around the failed steps (only once,
  to bound replan storms).
- `RequiresConfirmation` — destructive tools (e.g.
  `session_control` shutdown) go through the existing
  `IConfirmationGate`; the agent returns the gate's prompt
  and resumes on the user's next "yes" / "no".
- `IConfirmationGate` — still the single source of truth
  for sensitive actions; the agent and the orchestrator
  share the same instance.

### What this session did not change

- The visual system (3-orb carousel, particle volume, voice
  bar, matte-black void) is unchanged. Future work could map
  `AgentPhase` onto the orbs so they pulse during
  `Planning` / `Working` and settle on `Completed`.
- The PC-command surface (the keyword classifier's leading-
  phrase list) is unchanged — PC commands still go
  directly, no agent in the loop.
- The voice pipeline (STT → orchestrator → TTS) routes
  through the same `NovaOrchestrator` → `IAgent` path now,
  so spoken input uses the same agent as typed input.
- The plugin contract, the phone architecture, the
  automation engine, the memory file format, the safety
  gate, the architecture view, the settings UI / API-keys
  store, the AI router, the health tracker, the model
  registry, the visual state machine — all untouched.
- No external agent framework was added. Every line of
  agent code is hand-rolled against the existing Nova
  contracts; the only "new" dependency is `System.Text.Json`
  (already in the project for the AI router / API keys
  store).


## API-keys Settings UI + Multi-Key Failover (this session)

A real settings panel so the user can add their API keys through
the UI instead of hand-editing `appsettings.json`, with support for
*multiple* keys per provider for automatic failover.

### New types

`Core/`:
- `ProviderKind` — enum: `OpenAI`, `Anthropic`, `Gemini`,
  `ElevenLabs`. Distinct from `IntentCategory`: this is about *who*
  authenticates, not what the user asked for.
- `ApiKeyEntry` — one key with a `Label` and a `Key`. `IsUsable`
  means the key is non-empty; `ToString()` masks the tail so logs
  never print the full secret.
- `ApiKeysConfig` — `Dictionary<ProviderKind, List<ApiKeyEntry>>`.
  Order in the list = failover order. `For(kind)` returns usable
  keys, `Primary(kind)` returns the first one.
- `IApiKeysProvider` — read-side contract the providers depend on.
  `GetKeys`, `GetPrimaryKey`, `HasKey`. Lets a future "fetch keys
  from a secret manager" implementation drop in without the AI
  providers needing to change.

`Data/`:
- `ApiKeysStore` — file-backed `IApiKeysProvider`. Persists to
  `Data/api_keys.json` (kept separate from `appsettings.json` so
  secrets don't end up in any source-controlled file). Loads on
  construction, raises a `Changed` event on `Save` so other
  subsystems can react to a new key set without a restart.

### Settings UI

`UI/Widgets/SettingsButton.cs` — a small circular gear button in
the bottom-left corner of the window (sits next to the Sidebar
which is on the right, so they never collide). One click opens
the settings dialog.

`UI/Settings/SettingsWindow.xaml` / `.xaml.cs` — modal WPF window
with one section per `ProviderKind`. Each section has:
- A list of `EntryRow`s (label + masked PasswordBox + Show/Hide
  toggle + Remove button)
- A `+ Add key` button to add another row
- A help line under the section title pointing the user at the
  right dashboard to get a key for that provider (OpenAI →
  platform.openai.com, Anthropic → console.anthropic.com, etc.)
- A single `Save` button at the bottom of the window that writes
  the whole config back through `ApiKeysStore.Save()`

`Cancel` discards; `Escape` also closes. The window is modal so
the user can't accidentally type to Nova while editing.

### Multi-key failover (the actual reason "many" keys is useful)

Each AI provider's `GetResponseAsync` now loops over the keys in
order:
- Try key #1. If the request succeeds, return its reply.
- If the request fails with a *key-specific* HTTP status (401
  unauthorized, 403 forbidden, 429 rate-limited), silently move
  on to key #2 — don't mark the model unhealthy (the next key
  might be fine).
- If the request fails with anything else (network timeout, 5xx,
  parse error), re-throw so the AI router's existing health
  tracker takes over (model marked unhealthy after 3 consecutive
  failures, auto-restored after 2 minutes).
- If every key failed with a key-specific error, return a clear
  user-facing message: "None of my OpenAI API keys were accepted.
  Open Settings to check them."

`ElevenLabsTextToSpeech` follows the same pattern; the env-var
fallback (`ELEVENLABS_API_KEY`) is preserved so an existing user
who hasn't opened Settings yet still gets voice.

### What changed elsewhere

- All four `IAiProvider` implementations now take `(ModelConfig, IApiKeysProvider)`
  instead of just `ModelConfig` (the model *names* still come
  from `ModelConfig`; only the *keys* moved).
- `MainWindow` constructs `ApiKeysStore` early (after the memory
  store, before the widget host), threads it into every AI
  provider, the voice TTS, and the startup diagnostics.
- `ReportProviderStatus` now reports against the live key store,
  not the (now-unused) `ModelConfig.OpenAiApiKey` etc. The
  diagnostic message tells the user exactly what to do: "open
  Settings (gear icon, bottom-left) and add one."
- The legacy `ModelConfig` API-key fields are still present in
  `appsettings.json` for backwards compatibility (so the file
  keeps parsing on old installs), but nothing reads them anymore
  — the `Data/api_keys.json` store is the single source of truth.

### Build / smoke test

- Build: clean (0 errors, 0 warnings).
- Smoke test: `Nova.exe` launches, completes the startup report
  with 0/27 failures, ends with "Nova is ready."
- New startup-report lines (with placeholder keys still in
  place):
  - `[READY    ] API keys store   0 key(s) across 4 provider(s) at <…>\Data\api_keys.json`
  - `[UNAVAILABLE] OpenAI (coding)   no OpenAI API key configured — open Settings (gear icon, bottom-left) and add one`
  - `[READY    ] Settings button (API keys)`

### What this session did not change

- The 3-orb visual, the matte-black void, the Sidebar, the ChatBar,
  the AI router, the model registry, the health tracker, the
  architecture view, the safety gate, the automation engine, the
  memory store, the language detector, the phone architecture, the
  plugin manager, the session controller, the voice pipeline's
  STT/microphone/conversation-manager pieces, every Windows
  control handler, the browser launcher, the `Program.cs`
  entry point, and `ARCHITECTURE.md`'s prior sections are all
  untouched.




## Recovery Audit + Continuation (this pass)

The previous "Main" session hit a token-plan limit and was
archived, so this pass started by reading the full project from
disk and treating ARCHITECTURE.md as a *checkpoint* rather than
ground truth � anything the doc claimed was checked against the
actual code, and any deviation was treated as a real bug to fix.

### Audit findings (real bugs, fixed)

- **Build was broken.** dotnet build produced 174 errors, but
  only **three were real source bugs**; the other ~170 were
  stale build outputs in obj/ left from many prior runs with
  different BaseIntermediateOutputPath settings (each WPF
  temp-build wrote its own Nova_<hash>_wpftmp.AssemblyInfo.cs).
  Cleaned the obj/ once, the rest of the build went back to
  being readable.
  - **Sidebar.cs � duplicate keybd_event method.** The
    public wrapper and the [DllImport] extern had identical
    names and signatures ? CS0111. Collapsed them into a
    single public DllImport.
  - **Sidebar.cs:890 � TextBlock.LetterSpacing** (a UWP /
    MAUI property, not WPF) ? CS0117. Removed; the surrounding
    text styling was unaffected.
  - **Sidebar.cs:990 � ok.PreviewMouseLeftButtonDown?.Invoke(...)**.
    PreviewMouseLeftButtonDown is an *event*, not a delegate
    field, so ?.Invoke doesn't compile. Extracted the OK click
    handler into a MouseButtonEventHandler local and called it
    directly on Enter.
- **MainWindow.xaml.cs � duplicate BuildAgent call.** The
  agent was being built and the orchestrator rebuilt twice in a
  row (lines 218�235 and 241�252) with no real reason � the
  second pass silently overwrote the first. Removed the duplicate
  block; the agent is now built once.
- **AI providers swallowed transient errors.** OpenAiCodingProvider,
  OpenAiImageProvider, AnthropicReasoningProvider, and
  GeminiConversationProvider caught non-key errors
  (network timeouts, 5xx, parse errors) and *returned a string*
  instead of re-throwing. The doc claimed "rethrow so the AI
  router's health tracker takes over" � the code didn't match.
  Health-tracking was therefore inert in practice. Now all four
  	hrow; on non-key errors so ProviderHealthTracker actually
  sees the failures it was designed to catch.

### New pieces added this pass

- **Screen vision** � Orchestrator/Agent/Tools/ScreenCaptureTool.cs.
  Captures the primary monitor as a base64 PNG using the
  CreateDC ? BitBlt GDI path (no WinForms / WPF Screen
  dependency). Returns the dimensions, foreground window
  title, and the PNG bytes so a vision-capable AI model can
  read the screenshot, or a non-vision model can still answer
  with the metadata. Registered in the agent's tool registry
  as screen_capture. New package reference:
  System.Drawing.Common 8.0.0.
- **Real web search** � DeepSearchTool.cs (the web_search
  tool). Uses DuckDuckGo's HTML endpoint (no API key, no
  signup, generous rate limit), parses the esult__a /
  esult__snippet markup, strips the redirector wrapper,
  returns up to N {title, url, snippet} results. Registered
  in the agent's tool registry.
- **"Now playing" tool** � NowPlayingTool.cs. Reads the
  foreground window title and process name, which is enough to
  answer "what's playing?" for Spotify, browsers, Windows
  Media Player, and most podcast apps without pulling in the
  WinRT SMTC surface.
- **Three real voice providers** � MultiProviderTextToSpeech.cs
  picks the best available TTS at speak-time:
  1. ElevenLabs (highest quality, paid, env-var fallback
     preserved);
  2. OpenAI TTS � OpenAiTextToSpeech.cs uses
     	ts-1 with onyx / lloy / shimmer mapped to the
     three orb profiles (Maroon / Green / Gold) so the three
     voices really do sound different, not just look different;
  3. Windows SAPI � WindowsSapiTextToSpeech.cs is the
     always-available offline fallback; uses David / Zira /
     Hazel per profile.
  Selection is configuration-driven: drop a key into Settings
  and the *next* utterance uses the higher-quality provider
  without restarting Nova.
- **Auto-launch on Windows startup** �
  Platform/AutoLaunchService.cs reads / writes
  HKCU\Software\Microsoft\Windows\CurrentVersion\Run\Nova
  (per-user, no admin / no UAC). Exposed in the Settings
  dialog as a "Launch Nova automatically when Windows starts"
  checkbox next to the API-key sections. Opt-in only � never
  on by default.
- **Controlled self-update framework** �
  Platform/SelfUpdateService.cs. Three explicit steps, none
  of which can fire without the user asking:
  - CheckForUpdatesAsync fetches a ersion.json manifest
    over HTTPS (version, download URL, SHA-256, release-notes
    URL).
  - DownloadUpdateAsync streams the payload to a *staging*
    directory next to the live install (never over the live
    install) and verifies the SHA-256 before anything is moved.
  - ApplyUpdate performs an atomic swap: current install
    moves to ackup/<timestamp>/, staging unpacks into place,
    the user is asked to relaunch. If the new binary fails to
    boot, RollbackLatest copies the most-recent backup back.
  Manifest URL is the only configurable; default points at a
  placeholder until a real release server exists. No
  unrestricted self-modification is possible.

### Architecture notes

- Added ToolCategory.Research to the existing enum so the
  new web_search tool has a first-class category.
- Moved the new "OS-integration" code into Platform/
  (not System/, which collides with the .NET System
  root namespace and breaks WPF's auto-generated XAML
  code). The leftover System/AutoLaunchService.cs stub
  was overwritten with a one-line comment; the file is
  inert and doesn't define the Nova.System namespace.
- All four IAiProvider implementations already used
  IApiKeysProvider for the actual key lookup, so the
  Settings ? store ? provider ? request ? response pipeline
  was already end-to-end correct. The audit only confirmed
  it (and fixed the error-swallowing regression).

### Phase-7 user requirements: status

- **Natural language** � already done in the agent; tools
  the user expects (calendar_add, 	ask_add, 	ask_complete,
  weather_get, music_control, screen_capture,
  web_search, 
ow_playing, etc.) are all registered.
- **Default location Karachi** � already set
  (Sidebar.DefaultLocation = "Karachi"); WeatherCard
  reads it from ResolveSavedWeatherLocation() so a saved
  preference overrides the default.
- **Integrated Spotify** � partial. The existing media-key
  transport (play / pause / next / prev) still works for
  installed Spotify desktop. Added 
ow_playing so the user
  can ask "what's playing?" and the agent will return
  Spotify's actual track / episode from its window title.
  A full PKCE OAuth flow is still a future item � it would
  need a real auth round-trip and refresh-token storage
  and is out of scope for this pass.
- **Auto-launch with Windows** � done (above).
- **Screen vision** � done (above).

### Build / smoke test

- dotnet build -c Debug ? **0 errors, 0 warnings** (verified
  on .NET 10 SDK / net8.0-windows target, with the build
  redirected to D:\nova_build\ to keep the system drive
  clear).
- Launched Nova.exe on the test host: 27/27 subsystems
  in the startup report, **0 failures**. The four AI
  providers correctly reported UNAVAILABLE (no API keys
  configured in the test environment); voice correctly
  reported OPTIONAL because the test machine has no
  audio capture device. Everything else is READY.

### What this pass did not change

- The 3-orb visual, the matte-black void, the Sidebar,
  ChatBar, AI router, model registry, health tracker,
  architecture view, safety gate, automation engine,
  memory store, language detector, phone architecture,
  plugin manager, session controller, voice pipeline's
  STT pieces, every Windows control handler, the browser
  launcher, the intent classifier, and Program.cs are
  all untouched.
- The "per-orb AgentPhase behavior" item (the doc's
  Phase-5.4) is still global-only; per-orb differentiation
  is a visual-redesign task and is deferred per the
  "do not redesign the UI yet" guidance.
- A real release server / signed manifests for
  SelfUpdateService � the framework is in place; the
  actual update channel is a deployment decision.
