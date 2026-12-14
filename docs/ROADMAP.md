# Project B — 10-command roadmap

1. Foundation: solution, contracts, authenticated API, WPF operator shell, build workflow, smoke tests.
2. Visual refinement: four-metric dashboard, roster search/team filters, selected-player focus, direction markers, alive/dead state, freshness diagnostics and expanded smoke tests.
3. Server adapter: CounterStrikeSharp CS2 server plugin, server identity binding, remote HTTPS enforcement, server-side pseudonymous player IDs and real map-calibration input.
4. Live transport: SignalR/WebSocket push, server-scoped subscriptions, 10-second heartbeat, automatic reconnect, capped manual retry loop and HTTP fallback.
5. Measured map calibration: local real map images, admin-only landmark capture from the CS2 dedicated server, multi-point affine least-squares fitting, residual quality gates, and persisted reference-pair audit trail.
6. Event timeline (implemented): real CounterStrikeSharp round-start, player-damage, player-death, C4 plant, defuse and explosion callbacks; HMAC-pseudonymous player references; server-tick correlation; authenticated batch ingestion; SignalR + HTTP fallback; desktop filters and recent event list. The API ring buffer is in-memory and bounded until Command 8 adds SQLite persistence.
7. Detection workspace: explainable signals, evidence links, thresholds and false-positive review.
8. Persistence: SQLite, audit history, CSV/JSON exports and retention controls.
9. Hardening: roles, signed adapter messages, installer upgrades and CI tests.
10. Release candidate: reproducible Windows x64 publish, installer, deployment guide and operator acceptance checklist.

Each command must produce a reviewable source change and passing build/tests. Server-side integration requires a dedicated CS2 server that the user owns or is authorized to administer. Keep secrets in the server's local config, never in the repository or chat.
