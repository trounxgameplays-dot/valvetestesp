# Command 7 — Detection workspace and evidence review

Command 7 adds API-side event analysis and a dedicated operator workspace. It processes only authenticated, real game events already captured by the CounterStrikeSharp dedicated-server adapter.

## Explainable rules

1. **Rapid elimination cluster** — the same pseudonymous attacker records the configured number of kills in one round inside a server-tick window. Default: 3 kills / 160 ticks.
2. **Concentrated damage cadence** — the same pseudonymous attacker records the configured number of damage events in one round inside a server-tick window. Default: 8 events / 64 ticks.
3. **Headshot concentration** — a recent elimination sample for one attacker reaches the configured headshot ratio. Default: at least 8 kills and 87.5% headshots.

All six limits can be configured on the API host. The API clamps supplied values to safe ranges and `GET /api/v1/detection-rules` reports the resulting rules, triggers, thresholds and limitations.

Environment variables:

- `PROJECTB_DETECTION_KILL_MINIMUM`
- `PROJECTB_DETECTION_KILL_WINDOW_TICKS`
- `PROJECTB_DETECTION_DAMAGE_MINIMUM`
- `PROJECTB_DETECTION_DAMAGE_WINDOW_TICKS`
- `PROJECTB_DETECTION_HEADSHOT_SAMPLE`
- `PROJECTB_DETECTION_HEADSHOT_RATIO`

## Evidence and review

Every signal contains a stable signal ID, rule ID, explanation, threshold, match/map, server round, first/last server tick, pseudonymous actor identity and references to the exact source events. The same authenticated server API delivers new signals over SignalR and exposes HTTP fallback:

- `GET /api/v1/detections?matchId=<matchId>&limit=150`
- `POST /api/v1/detections/<signalId>/review`

Review states are `pending`, `reviewed` and `false_positive`. A review note is optional and limited to 500 characters. The API checks the configured server identity on review writes. The desktop Analysis tab lets the operator inspect a signal, see its evidence and navigate directly to the corresponding event in the event timeline.

## Interpretation and boundaries

A signal is a review candidate, not a cheating verdict. Fast kills, damage cadence and headshot ratio can be caused by legitimate skill, weapon spray, map/round context, tickrate and latency. The tool does not automatically ban, sanction or label a player a cheater. Review the server demo, player POV and full context before drawing conclusions.

At the time Command 7 was first delivered, detection signals and source events were held in bounded memory. Command 8 migrated them to SQLite, preserving review state across API restarts and adding audit history, exports and retention controls. The test fixtures validate deterministic rule behavior; they are not represented as live match data.
