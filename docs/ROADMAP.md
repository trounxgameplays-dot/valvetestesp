# Project B — implementation roadmap (10 main commands + execution tutorial)

1. Foundation: solution, contracts, authenticated API, WPF operator shell, build workflow, smoke tests.
2. Visual refinement: four-metric dashboard, roster search/team filters, selected-player focus, direction markers, alive/dead state, freshness diagnostics and expanded smoke tests.
3. Server adapter: CounterStrikeSharp CS2 server plugin, server identity binding, remote HTTPS enforcement, server-side pseudonymous player IDs and real map-calibration input.
4. Live transport: SignalR/WebSocket push, server-scoped subscriptions, 10-second heartbeat, automatic reconnect, capped manual retry loop and HTTP fallback.
5. Measured map calibration: local real map images, admin-only landmark capture from the CS2 dedicated server, multi-point affine least-squares fitting, residual quality gates, and persisted reference-pair audit trail.
6. Event timeline (implemented): real CounterStrikeSharp round-start, player-damage, player-death, C4 plant, defuse and explosion callbacks; HMAC-pseudonymous player references; server-tick correlation; authenticated batch ingestion; SignalR + HTTP fallback; desktop filters and recent event list. Command 8 migrated the event history from its initial bounded buffer to durable SQLite storage.
7. Detection workspace (implemented): API-side event sequence rules for rapid elimination clusters, concentrated damage cadence and headshot concentration; environment-configurable thresholds; tick-linked event evidence; SignalR and HTTP delivery; evidence navigation to the event timeline; operator review, false-positive and reopen states. These are review candidates, not automatic cheating verdicts. Command 8 migrated signals and review states to SQLite so they survive API restarts.
8. Persistence (implemented): SQLite history for snapshots, match events, detection signals and review state; append-only audit records; CSV/JSON exports; configurable age/count retention; detection warm-up reconstructed from persisted events; and desktop storage/audit view.
9. Hardening (implemented): separate reader/operator/server credentials, HMAC-signed adapter ingestion, timestamp validation, persistent nonce replay protection, credential separation checks and CI security tests.
10. Release candidate: reproducible Windows x64 publish, single-file desktop EXE, installer, deployment guide and operator acceptance checklist.
11. Execution tutorial: step-by-step installation, server/API/desktop setup, credential configuration, calibration, event verification, troubleshooting and shutdown.

Each command must produce a reviewable source change and passing build/tests. Server-side integration requires a dedicated CS2 server that the user owns or is authorized to administer. Keep secrets in the server's local config, never in the repository or chat.
