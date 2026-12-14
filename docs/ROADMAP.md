# Project B — 10-command roadmap

1. Foundation: solution, contracts, authenticated API, WPF operator shell, build workflow, smoke tests.
2. Visual refinement: four-metric dashboard, roster search/team filters, selected-player focus, direction markers, alive/dead state, freshness diagnostics and expanded smoke tests.
3. Server adapter: align the contract and authentication to the real authorized server interface.
4. Live transport: SignalR/WebSocket push, reconnect/backoff and heartbeat.
5. Map calibration: map-specific transforms from authorized map metadata.
6. Event timeline: round start, player death, damage and objective events correlated to server ticks.
7. Detection workspace: explainable signals, evidence links, thresholds and false-positive review.
8. Persistence: SQLite, audit history, CSV/JSON exports and retention controls.
9. Hardening: roles, signed adapter messages, installer upgrades and CI tests.
10. Release candidate: reproducible Windows x64 publish, installer, deployment guide and operator acceptance checklist.

Each command must produce a reviewable source change and passing build/tests. The actual server adapter depends on server API documentation and credentials managed locally by its authorized operator; do not paste secrets into chat.
