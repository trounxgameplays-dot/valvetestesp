# Project B — CS2 GSI overlay (five-command delivery)

This is the standalone Windows HUD workstream. It reuses the Project B repository and release pipeline but does not require the previous server-observer API or CounterStrikeSharp plugin for its first local GSI test.

1. **Command 1 — GSI data contract:** authenticated CS2 JSON parser, delta-state accumulator, local player/map/round/weapon/stat projection and automated tests. Implemented in `ProjectB.Contracts/GsiHudState.cs`.
2. **Command 2 — overlay window:** standalone transparent, always-on-top, click-through WPF HUD; local player HP/armor/money, K/A/D, MVP/score, active weapon/ammo, map/round/score; global hotkeys. Implemented in `ProjectB.Overlay`.
3. **Command 3 — local receiver and auto setup:** loopback-only HTTP receiver at port 5105, random GSI auth token, automatic unique config file in the provided CS2 install path, elevation only for the protected-folder file copy. Logitech's existing port 5000 configuration remains untouched.
4. **Command 4 — packaging:** self-contained win-x64 EXE, default overlay-only Inno Setup type, desktop shortcut, automatic first launch and release ZIP. Implemented in the Windows workflow and `installer/ProjectB.iss`.
5. **Command 5 — validation and user test:** parser/delta/auth smoke tests, release CI, quick-start/troubleshooting docs and the final real-PC CS2 acceptance. Automated portion is complete when the associated CI run succeeds; the live game/display-mode check is performed by the user opening the overlay and CS2.

The GSI config intentionally requests only the player/currently observed player fields, not `allplayers_*`, spectator-wide enemy positions or grenade positions. The overlay never injects into CS2, reads client process memory or creates an in-game module. Use borderless/windowed CS2 mode; ordinary topmost desktop windows may not appear over exclusive fullscreen.
