# Command 6 — Real match event timeline

Command 6 adds a real event stream from CounterStrikeSharp on the authorized CS2 dedicated server.

## Events captured

- Round start, including the round number, objective and time limit.
- Player damage, including attacker, target, health damage, armor damage, remaining health, weapon and hitgroup.
- Player death, including attacker, victim, weapon, damage values and headshot flag.
- C4 planted, C4 defused and C4 exploded, including the server-reported bombsite index mapped to A/B when known.

The plugin copies event values while the CounterStrikeSharp callback is running, correlates them with the current server tick and UTC time, then queues bounded batches. CounterStrikeSharp event objects are not retained for asynchronous work. Player references use the same server-scoped HMAC pseudonym as snapshot telemetry; raw Steam identifiers are not transmitted.

## Transport

The adapter submits batches of up to 50 records to:

`POST /api/v1/events/batch`

Headers are the same authenticated headers as snapshot telemetry:

- `Authorization: Bearer <PROJECTB_API_TOKEN>`
- `X-ProjectB-ServerId: <serverId>`

The API validates every event, checks both server identity bindings, de-duplicates event IDs and emits accepted batches to the server-scoped SignalR group as `events`. The desktop also polls:

`GET /api/v1/events?matchId=<matchId>&limit=150`

This gives the timeline an HTTP fallback when SignalR is reconnecting.

## Desktop

Open the `EVENT TIMELINE` tab in the right-side panel. Filter the recent event list by all events, rounds, combat or objectives. Each item shows local time, event type, description and server tick. The desktop view is limited to 200 events.

## Retention boundary

The API retains the latest 2,500 events in memory and de-duplicates IDs while they remain in that buffer. Restarting the API clears this history. Command 8 adds SQLite persistence, audit history, exports and retention controls.

Live event export is available only when `allowLiveMatchTelemetry` is enabled in the dedicated server's local configuration, the authorized server is connected, and the API token/server ID match. The plugin does not fabricate events. CI validates contracts only; live capture still requires a real authorized CS2 server and match.
