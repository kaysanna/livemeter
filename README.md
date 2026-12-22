Download the release bro dont read this sonny

# LiveMeter

A live damage meter for the **Zenless Zone Zero CNBetaWin3.4.2 through CNBetaWin3.4.5 and CNBetaWin3.5.0 through CNBetaWin3.5.3** combat loggers, with support for existing 3.4.1 reports. Keep it open on a second monitor to see damage, DPS and buff uptime as you fight. LiveMeter also keeps a report for every battle you finish.

It is a Windows desktop app. It only **reads** the logger's `Combat Logs` folder and never writes to it.

## Team loadouts

LiveMeter 1.2.9 adds **Loadout**. Select the server folder and player UID, then drop a loadout JSON file or choose it from disk. The app checks the player's inventory without changing it. Select an agent card to see which items are **New**, come from **Inventory**, or are **Unchanged**.

**Apply loadout** checks the file and target again before equipping the listed W-Engines and drive discs together. Unlisted slots, Mindscape and Potential stay as they are. Use a matching kaysanrooms server and `rmctl.exe` with loadout support. If the app reports that equipment was applied but the client needs to reconnect, reconnect to refresh it.

LiveMeter 1.2.12 accepts both older loadouts and `endbattle_N_loadout.json` files containing `gameVersion`, `dataRevision` and optional `encounter` details. These fields leave equipment unchanged. For the newer files, use the updated kaysanrooms server and `rmctl.exe` together.

If a saved disc includes every stat's correct base value, LiveMeter preserves zero rolls and allows the main stat to appear once as a substat. Duplicate substats are still rejected.

## Small screens

LiveMeter 1.2.8 shrinks the whole window to fit screens that are smaller than its 1440×980 layout at their Windows scaling (for example a 1080p laptop at 125%), so nothing runs off the screen. It fits again after moving to another monitor or changing the display.

## 3.5.2 report scores

LiveMeter 1.2.7 reads the CNBetaWin3.5.2 settlement score in both Report and the battle list, using the version recorded by the logger. Earlier report layouts remain supported. This update covers settled scores; live result decoding remains gated to its supported client layouts.
## Current 3.5.1 compatibility

The 3.5.1 live decoder uses that client's applied damage, Daze and buildup fields;
settlement pre-HP-floor amounts remain a separate track. Damage/buff and V2
input/effect overlays share this versioned feed. Unknown client layouts are rejected.
The roster includes Hughie (client codename Hugie) and Secilia (also called Cecilia),
with 48 current skill IDs and reviewed button/automatic-follow-up metadata. Source
identities are recorded in `tools/catalog-351-sources.json`. Supplied logger capture
limitations still apply; the app cannot reconstruct fields the logger did not record.

For a future update, add an independent literal-offset fixture in LiveMeterChecks,
verify the result/string/effect layout and score wrapper against the exact client,
refresh missing roster and skill/input data without rewriting existing agents, then
replay closed captures through damage, both HUD feeds and settled/unsettled reports.
Do not declare a new client supported by changing only its version string. Keep
capture-local effect pointers out of persistent catalog data, and scope reviewed
property fallbacks to the exact supported client.

LiveMeter reads a matching patch companion's `input-live.tsv` for immediate input
starts, including before the first damage row. That native hook is part of the
client patch, not bundled in LiveMeter.exe. The updated Kaysan server patch includes
matching companions for 3.5.0 and the pinned 3.5.1 supplied logger. Run Build.cmd and
restart through Play.cmd to install the matching native companion. The app also
reads the logger's event/config streams; updating LiveMeter alone does not install
the native hook.

## What it shows

**Damage and DPS exclude overkill** when the capture records the target's HP loss.
For example, a 9M hit against an enemy with 3M HP left adds 3M to the team,
agent and skill totals. LiveMeter reads the original logs without changing them
or the battle score. Keep the matching state and damage files beside the report.
If the records cannot establish how much HP was left, the original hit is shown.

| Tab | What is in it |
|---|---|
| **Damage** | Team and per-character damage, share, DPS (over the fight and over the last 10 s), crit rate, hits, daze and anomaly buildup, live. The DPS chart marks recorded stun windows. |
| **Buff uptime** | How much of the fight each buff was up, with the holder, how often it was applied and a filter. |
| **Damage taken** | What the enemy dealt to your team. |
| **Battles** | Every earlier battle: start time, team, enemy, length, damage, score and team DPS. Click one to open it. |
| **Report** | The full report for a settled battle: team cards (W-Engine, drive discs, stats), damage split charts, damage in and out of stun, anomaly damage, buff uptimes with a timeline that marks when the enemy was stunned, and damage and daze by skill. Unsettled captures also open reports from their raw hit logs, with missing settlement details marked unavailable. Hover anything for the details. |
| **Clone Live Inv** | Paste ZOD JSON or drop a JSON file to generate a server inventory save containing only your exported live-owned characters. |
| **CTL** | Sends admin commands to the running game server through `rmctl.exe` from kaysanrooms: set an agent's mindscape (the agent also goes to level 60, promotion 6 and maximum skills, with core at 7), give W-Engines, make drive discs (one disc, or all six of a set from an agent's preset, with the substat totals shown first), and open Hadal entrances. Pick from lists with pictures or type any id. A light shows whether the server is running. Press **Server folder…** once and pick your kaysanrooms folder; it finds `rmctl.exe` and remembers it. |
| **Loadout** | Review and equip a team from a loadout JSON file. Supports one to eight owned agents in the `avatars` array, each with a `weapon`, `drive_discs`, or both. Uses the same server folder and UID as CTL. |
| **CTL → Potential** | Choose an owned agent and its target Potential unlock level. Only supported agents appear in the list; custom IDs are validated. Level 0 locks and disables Potential; positive levels unlock and enable it. Materials are unchanged. Requires the updated Kaysan server and `rmctl.exe`. |
| **CTL → Unlock** | Choose an agent or type its ID, then press **Unlock agent**. New agents start at level 1 and Mindscape 0; already-owned agents keep their progress and receive no duplicate rewards. Requires the updated Kaysan server and `rmctl.exe`. |
| **CTL → Disc → Copy Set** | Makes drive discs by copying existing ones: give it a screenshot of six disc cards (open it, paste it or drag it in) and Windows' built-in text recognition reads the set, level, main stat and substats of each card, or press **From HoYoLAB** to read an agent's equipped discs from your own account. Check or fix any disc in the editor, then make all six. For HoYoLAB you paste your `ltuid_v2` and `ltoken_v2` cookie values once (the app shows the steps); they are stored encrypted for your Windows user in `livemeter-hoyolab.dat` next to the exe, which is git-ignored, and are only sent to hoyolab.com. Needs an English text recognition language in Windows (on by default). |

The **Battles** list shows each team's portraits beside the battle name, and each agent's card in the **Report** shows theirs. The portraits are small copies of the agents' icons (from Gachabase, and Robin's from endgame.moe), kept in `portraits/` and built into the exe; they are game art and belong to their owners. An agent with no portrait there is simply left out. The W-Engine and disc set pictures in **CTL** come from endgame.moe and Gachabase; like the agent portraits they are small copies of game art, belong to their owners, and are built into the exe.

**Overlay.** The **Overlay** button opens a small always-on-top window to play with: team DPS, each character's DPS (Bangboos left out), total damage, and the disc set bonuses on your team, each part with whether it is up now, its uptime and its stacks. Drag it anywhere; right-click or the × closes it. Set bonus parts are named from each set's description, and a part the meter has no name for shows the game's internal name.

**Look.** The window uses a liquid glass design: a soft blue, violet and teal backdrop glows behind translucent glass cards, buttons, switches, text fields and tab bars, each with a polished edge. On Windows 11 the window has rounded corners. The glass is drawn by LiveMeter itself (`GuiGlass.cs`), so it looks the same on every PC and needs no extra system setting.

## Overlay settings

Open **Overlay settings** below **Overlay V2** in the sidebar. The existing
layout, four-action history, scale, opacity and joined panels remain the defaults.
Settings are saved per Windows user, including positions after dragging, and
survive restarts and updates.

The left side lists the five modules (action history, skill counters, anomaly
procs, disc buffs, team summary) with whether each is shown. Each module's page
only shows the settings that apply to it; changes reach open overlays at once.

- Give anomaly procs or the team summary their own window, or keep them inside
  the skill counters and disc buffs windows.
- Set each window's monitor, anchor, position, size, opacity, row limit, position
  lock and click-through mode. Anchors stay fixed as rows change. A row limit of
  zero uses all available rows; one shows only the latest action in action history.
- Drag any window anywhere. Its rows snap flush against monitor edges and corners
  (the window's transparent margin may hang off-screen; the rows never do).
- Choose the action-history duration, reserve a fixed window height for OBS,
  hide portraits/counts, filter proc types, or show only active buffs. Buffs can
  use one or two columns.
- In **Skill counters**, pick an agent and **Add** a specific skill beyond the
  damage-ranked recommendations. Click a row's checkbox to hide it; click its name
  to select it, then type a name and press **Rename** (**Reset** restores the
  catalog label). Names affect the overlay only.
- **Reset** restores the open module's settings. Locked or click-through windows
  ignore the mouse; close them with the sidebar switch or change them here. The ×
  or a right-click on an overlay closes it, as before.

Hughie and Cecilia's current recommendations use matching 3.5.1 run breakdowns
from ZZZ Analytics, with the existing 5% team-damage threshold and up to three
sources per agent per composition. Hughie's EX variants remain one combined
counter. A support's skills may not qualify for automatic display; they can be
added manually. Current game localization still uses generic English skill
names. Unknown skill IDs are not assigned invented names.

## What you need

To **run** it:

- Windows 10 or 11.
- A matching CNBetaWin3.4.2, CNBetaWin3.4.3, CNBetaWin3.4.4, CNBetaWin3.4.5, CNBetaWin3.5.0 or CNBetaWin3.5.1 client, patch, server and logger that writes the live feed. Check each branch's documented client version before using it:
  - [kaysanrooms, branch `kaysanroomswithparse`](https://gitlab.com/na-group9403544/kaysanrooms/-/tree/kaysanroomswithparse): the server, the client patch and the logger together. This is the easy route: run `Build.cmd`, then `Play.cmd`.
  - The historical standalone logger branch `kaysanpatchlog` is deprecated and supports only 3.4.2. Use the server branch above for its documented matching logger and companion setup.
- [Node.js](https://nodejs.org/) (LTS). The logger uses it to write each battle's `combat-log.json` once the server settles the battle. The live tabs and raw-capture reports work without it; full settled reports use that generated file.

To **build** it:

- The [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0). That is all; there are no other dependencies.

The published `LiveMeter.exe` is self-contained (about 49 MB), so the machine that only runs it does not need .NET installed.

## Build

```bat
git clone https://github.com/kaysanna/livemeter.git
cd livelog
build.cmd
```

You can also double-click `build.cmd`. It builds from its own folder, checks for `dotnet`, and keeps the window open so you can read the result. Use `build.cmd --no-pause` in automation.

The result is `publish\LiveMeter.exe`, with license notices embedded and accessible from About / Licenses. `dotnet build -c Release` also works if you only want to check that it compiles.

## Use

1. Build and install the logger from one of the branches above, and play a battle with it.
2. Run `LiveMeter.exe`. The first time, click **Logs folder…** and choose the `Combat Logs` folder that appears next to `kaysan.exe` in your game folder. The choice is saved in `livemeter-folder.txt` next to the exe.
3. Start a battle. The footer dot turns green while hits are arriving, and the numbers appear within about a tenth of a second.
4. When the server settles a battle it appears in **Battles**. Click it to open its report, or select **Report** to open the latest available capture when no battle is selected. Use **Back to live** to return to the fight in progress.

**Pin on top** keeps the window above other windows, and **Reset** clears the live numbers.

**Overlay V2** is a separate toggle alongside **Overlay**. It opens two compact, translucent HUD panels: character portraits, input labels and official game input icons on the left; major-move and anomaly-proc counts on the right. Rows slide/fade in and out and changed counters briefly pulse. Counters remain hidden until positive. Hover to reveal the drag/reset/close strip; press `/` or numpad Divide while V2 is open to restore both panel positions (the header reset button also works); right-click either panel to close V2. V2 always follows live combat, even while the main window browses an older report. Closing the app closes both overlays.

V2 reads `events.tsv` animator entries, `hits.tsv` skill identities, and the hit feed. One important move counts once per activation that produces a recorded skill result, including zero/absorbed damage; multiple hits or targets do not multiply its count. Recognized named action-start events can show input rows before the first damage result; skill metadata refines Hold, and later hit confirmations merge into the same row. This can show an attempted action that misses, while move/proc counts remain evidence-backed. Animation ticks target roughly 60 FPS; actual frame rate depends on the Windows UI loop. Input symbols describe the kit-defined command for the recorded skill, not a physical keyboard/mouse recording. Hold-required moves carry a Hold tag. Optional tap/hold moves and conditional alternatives cannot reveal which physical input was used from a shared skill ID alone, so the app does not label those as always held. Automatic damage components do not produce new input rows. `/` is polled only for overlay position reset. Input metadata is audited against all 65 GachaBase beta kits, including official move-list input diagrams and reviewed aliases; reproducible tooling and per-ID evidence are in `tools/build-overlay-inputs.py`, `tools/overlay-input-overrides.json` and `tools/overlay-input-audit.json`. The bundled counter profiles cover all 65 wiki agents: major sources ranked from wiki Source DPS event totals divided by total team damage. Selection is built offline from up to three highest-scoring nonarchived runs per matching team: at least 5% of total team damage per source, up to three sources per agent, with the explicitly requested Remielle Entry Skill and Miyabi EBA counters retained. Unknown teams use bundled agent defaults calculated with the same team denominator; no unsupported EX/Ultimate fallback. The app detects the team and counts events, but never ranks sources from the current fight's damage distribution. Anomaly proc counters remain separate.

Anomaly damage tags identify Vortex, Abloom and other reactions. Native anomaly attachments corroborate DoT applications, so repeating Burn/Shock/Corruption/Windswept ticks do not count as new procs. Disorder badges fit two official element icons separated by `/` in the usual circle. Both reaction directions share one counter and
a stable icon order (for example Electric/Ether and Ether/Electric add to the same row). A second element requires a distinct native anomaly proc on the same target within the reaction window; ordinary nearby damage is not evidence. Disorder rows are hidden if either element is unknown or Wind (Wind does not form an ordinary Disorder pair). Native Polarity Disorder
(`Actor_DisorderByAttackProperty = 1`) uses a circular **P** badge for every character, including Yanagi,
Nangong Yu and Kafka; it never infers a second element. Other unclassified forced modes are hidden rather than
misrepresented as ordinary Disorder. Vortex replaces its corresponding base proc; independent Abloom/Disorder events remain separate. Uncorroborated DoT ticks are omitted rather than guessed. New/missing capture data still needs validation; a wiki profile does not itself prove the logger records every activation. A newer capture, including a header-only attempt or transition, hides the previous HUD before its first hit; the main app can still retain the previous battle stats. Counters reset between captures or with Reset, and callout lifetimes use recorded game time so pausing does not age them.

## How it works

- **Live view:** LiveMeter follows `damage-live-*.tsv`, or the supplied 3.4.2/3.4.3/3.4.4/3.4.5/3.5.0 loggers' schema-5 `damage-result-*.tsv`, together with `state.tsv` for buff events. When both hit formats exist in one folder, it uses only the compact live feed. The result reader checks the client/schema before decoding; other versions need their own layout.
- **Settled battles:** each battle's folder holds `combat-log.json`, `endbattle_N.pb` (which carries the score) and `endbattle_N_loadout.json` (the team's equipment). Battles and Report are built from those.
- **Unsettled battles:** raw hit captures can open a partial report without `combat-log.json`. Unrecorded loadout, score and settlement details stay unavailable. Sunbringer, CampusLead and Lindverne share one character identity in live statistics and reports.
- **Fight time:** with recorded clock samples, live DPS counts game time from the first damaging hit, including gaps between attacks. Hits keep their original capture timestamps so delayed clock writes cannot permanently inflate DPS. Older captures without a clock retain the 5-second idle-gap fallback.
- **Pauses:** when `timescale.tsv` is available, live damage, rolling DPS and buff timestamps use its recorded simulation clock, including slow motion. Between clock samples, captured game events advance time using the last recorded speed and pause state. Paused world-clock integration is excluded. The meter does not advance time merely because the PC clock advances. Older captures without that file advance only when captured events arrive.
- **Anomaly damage** is credited to the character that owns it, not to the team as a whole.
- **Names:** agent, W-Engine and disc-set names come from `names.json`. An ID that is not in it is shown as its ID.

## Notes

- Report loading accepts the 3.5.0, 3.4.5, 3.4.4, 3.4.3 and 3.4.2 settlement layouts and the older 3.4.1 score wrapper. Unknown client versions are not decoded as a known score format.
- If a capture explicitly marks detailed buff effects as unavailable, its recorded buff lifetimes still appear with **Effect not recorded**. Missing effects are not treated as measured zeroes.
- Older battles made before the live feed existed still open: their report only needs `combat-log.json`.
- `codenames.json` maps the game's internal character names to display names. It is the same table the logger's summaries use.

## Licence

Licensed under the **GNU Affero General Public License, version 3** (see [LICENSE](LICENSE)), the same licence as the logger it works with.

### Regression checks

Run `dotnet run --project tests/LoadoutChecks/LoadoutChecks.csproj` to check loadout parsing, team cards, automatic inventory checks and Apply with a simulated server.

Run `dotnet run --project tests/CtlAgentChecks/CtlAgentChecks.csproj` for Potential target limits, agent/UID validation, reset handling and the exact CTL command arguments.

Run `dotnet run --project tests/LiveMeterChecks/LiveMeterChecks.csproj` to verify delayed clock writes, live/replay DPS agreement, pause/resume, rolling DPS, older captures and visibility of the latest completed battle.

Run `powershell -NoProfile -ExecutionPolicy Bypass -File tests/InputLanguageChecks/Run.ps1` to reproduce the old keyboard-language-switch failure and verify that the actual text-box message now succeeds while app number formatting stays invariant. LiveMeter supports Windows keyboard-language changes such as Alt+Shift; switching input language does not change the app's English number format.

Consecutive left-side actions with the same character, input label and Hold state reuse one row without displaying a repeat count, including alternate combo-stage skill IDs. Each activation refreshes the three-game-second fade; a different input or character starts another row. Damage hits do not multiply the input count.

Live ingestion uses a coalesced 2 ms UI pulse, with V2 frames requested every 8 ms. Busy UI work drops redundant scheduled ticks instead of queuing stale frames. These are scheduling targets, not guaranteed FPS or game-to-screen latency; logger availability, rendering and display refresh remain part of the delay. Windows timer resolution is requested only while these pulses run and released on stop.

The `kaysan_live_inputs.dll` companion writes `input-live.tsv` in the current capture folder using immediate Win32 writes. LiveMeter consumes it before buffered `state.tsv` and deduplicates the original switch record. Without the companion, switches still use the supplied logger's state file and can arrive late.

Ultimate input rows use the companion's immediate ExQTE tag-add record before the cinematic, rather than waiting for the named ExQTE animator event. Later named Ultimate records do not create or refresh a second input row.

**Overlay V2.** Use its separate toolbar toggle for the input history and major-move/anomaly counters. Drag the headers to move the panels; `/` (or numpad Divide) resets both positions. Counters are selected from bundled wiki team-damage rankings, not the current fight's damage share. Zero and unknown-element Disorder rows are hidden. The game input and element images in `hud-icons/` are embedded game assets and belong to their owners.
The custom Polarity P badge was designed in [Figma](https://www.figma.com/design/32nnEi4pTzMiD3DteTa0NM).

The input catalogue covers 65 agents and 1,431 skill IDs, with actual button/required-hold rules from their kit instructions. Client-derived naming aliases cover the full roster. Both named entry and frame-start events are accepted; resolved direct skill configurations also reach the overlay immediately through the companion, including a first action without a named animator event. Automatic effects do not create input rows. Configuration-only fallback rows do not invent major-move activation counts. Alternate input routes retain their kit classifications; this is a game-event display, not a physical keyboard recorder.

The current Overlay V2 uses explicit live skill IDs and native action starts. The old 3.3.4 attack-property name fallback is retired: a missing current ID is left unknown rather than assigned a stale skill. Retained GachaBase snapshots can be checked independently with `python tools/check-overlay-source-coverage.py <snapshot-directory>`; the input metadata generator uses explicit stat-ID links, never move-list section numbers.

Input history follows actual control transfers. Chain entry produces only a Chain Attack row; automatic
CoAttack switch callbacks and off-field animator/config/hit events cannot create player-input rows.
The companion supplies native `switchtype` and flags immediately; late follow-up damage still contributes
to damage and anomaly statistics. `Yuzuha_ChainAttack` is her automatic follow-up, not her selectable QTE.

The newest input row stays at full opacity; older input rows use 65% opacity. Existing entry, exit and
three-second lifetime timings are unchanged. Counter-panel opacity is unchanged.

Disorder badges use the approved Figma shared frame, a subtle divider and element-colored rim accents;
the original official element artwork stays unchanged. Pair counting and canonical element order are unchanged.

Overlay input labels and reaction counters use the client’s Impact face with uppercase labels, a combat-style slant and dark outline.
Impact is bundled with the client and visually matches its combat callouts; the exact callout font binding remains unverified.
The font is embedded in the app; no Windows font installation is required.

Counter labels match their existing element/accent colors; input labels remain white and Hold stays yellow.
## Automatic updates

Published single-file builds open normally and make one silent background update check per launch. There is no startup updater window and no periodic polling. Downloads run while you use LiveMeter. A verified update installs after you close the app; the next launch uses the new version. Closing during an incomplete download cancels that attempt. Offline updates leave the app usable. Developer/headless runs skip checks; `LiveMeter.exe --skip-update` also bypasses them.

The sidebar update button shows download progress and verification, then becomes **Restart To Apply**. Click it to install the downloaded update and reopen LiveMeter. Failed checks leave the button available to try again.

Only the executable is replaced, using a validated same-folder temporary file and an atomic rename. No retained backup is created. Failed validation or replacement leaves the existing executable intact. Settings, credentials and combat logs are preserved. Existing backup/license files from older versions are left untouched. Temporary downloads/helpers are cleaned up. Errors are recorded in `%LOCALAPPDATA%\LiveMeter\update-error.txt`.

Click the sidebar portrait or LiveMeter name, or press **F1**, for **About / Licenses**. Full app and component notices are embedded and readable/copyable inside the EXE. New packages need no external license files.

### Publishing a release

Releases are on GitHub: <https://github.com/kaysanna/livemeter/releases>. Bump `<Version>` in `LiveMeter.csproj`, commit, push to the `github` remote, then run:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/publish-github.ps1
```

It builds `LiveMeter.exe`, creates the release with that one file, checks GitHub's size and SHA-256 against the build, makes it the latest release, and downloads it back through the public link to confirm. Installed copies read GitHub's latest release on start, download the exe, verify its size and SHA-256 and install it when the app closes. There is no ZIP or manifest, and no token is embedded in LiveMeter. Old releases stay published. HTTPS and the GitHub repository are the trust boundary, not code signing.

**Moving from GitLab.** Versions up to 1.1.22 update from the old GitLab project (`na-group9403544/livelog`). Version 1.2.0 was published on GitLab too, as the bridge: those copies update to it the usual way and switch to GitHub from then on. Keep that GitLab release and its files online until old copies have had time to update; `scripts/package-release.ps1` is only needed to rebuild that GitLab-format package.

## Clone a live inventory

Open **Clone Live Inv** above CTL. Download [ZZZ Packet Capture](https://github.com/pingwinekZ/zzz_packet_capture_0delay), extract it, and run `zzzgui.exe` as administrator. Enable Agents, Discs and W-engines, start capture, then launch the live game and log in. Once the inventory appears, click **Copy ZOD JSON**, then **Paste ZOD JSON** in this app. You can also choose or drag in a `.json` export.

Choose where to save `USD_666.bin`. Close **both the game and server**, back up your existing save, then place the generated file at `runtime/Persistent/LocalStorage/USD_666.bin` in the supported 3.4.3 server folder.

The converter includes only characters present in your live export and preserves their exported progression, disc stats and equipment assignments. Characters absent from the export are not added or unlocked. Equipment assigned to a character missing from the export is rejected so you can capture the complete inventory again. It uses the server's starter account for data that ZOD does not export, rather than cloning live story/account progress. Current limits: S-rank discs, at most 3,000 discs and 2,000 W-Engines; lock/trash flags and nonzero Potential overrides are not imported. Unsupported or ambiguous data is rejected rather than silently discarded. Conversion is local; the app does not upload the inventory or install the save automatically.
