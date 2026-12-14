# Project B — implementation roadmap (10 main commands + execution tutorial)

1. Foundation: solution, contracts, authenticated API, WPF operator shell, build workflow, smoke tests.
2. Visual refinement: desktop map/roster, filters, selected-player focus and diagnostics.
3. Server adapter: CounterStrikeSharp CS2 server plugin, server identity binding, remote HTTPS enforcement, server-side pseudonymous player IDs and measured map calibration input.
4. Live transport: SignalR push, server-scoped subscriptions, heartbeat, automatic reconnect and HTTP fallback.
5. Measured map calibration: local real map images, admin-only landmark capture from the CS2 dedicated server, affine fitting and residual quality gates.
6. Event timeline: real server round, damage, death and C4 events correlated with server ticks.
7. Detection workspace: explainable event-sequence candidates with evidence, manual review, false-positive and reopen states. Not automatic cheating verdicts.
8. Persistence: SQLite history, audit records, CSV/JSON exports, retention and desktop storage view.
9. Hardening: separate reader/operator/server credentials, HMAC-signed adapter ingestion, timestamp validation and persistent nonce replay protection.
10. **Release candidate 0.10.0-rc1 (implemented):** reproducible Windows x64 self-contained API and desktop EXEs, CounterStrikeSharp adapter package, Inno Setup installer EXE, release ZIP, configuration scripts, deployment checklist and CI verification.
11. **Execution tutorial (implemented):** Portuguese step-by-step installation, server/API/desktop setup, credential configuration, calibration, live event verification, troubleshooting, backup and shutdown. See `docs/COMMAND-11.md`.

Each command must produce a reviewable source change and passing build/tests. Server-side integration requires a dedicated CS2 server that the user owns or is authorized to administer. Keep secrets in the server's local config, never in the repository or chat.
