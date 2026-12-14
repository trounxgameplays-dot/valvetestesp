# Overlay commands 4–5 — packaging and acceptance

## Command 4 — Windows packaging

- Publishes `ProjectB.Overlay.exe` as a self-contained win-x64 executable that can be opened directly.
- The release artifact contains the standalone EXE and a small ZIP with the same EXE plus setup/troubleshooting documentation.
- The application starts its own loopback GSI receiver and installs its unique GSI config on first launch.
- The application runs as the normal Windows user. It requests UAC only when it must copy its unique GSI config into the protected CS2 install folder.

## Command 5 — first-run acceptance

- The current Windows workflow builds and checks the overlay EXE as part of release packaging; no separate setup wizard or API install is required.
- Smoke tests cover GSI token validation, malformed JSON handling, initial payload projection and delta merge behavior.
- The user test is deliberately small: install, open the overlay, approve the one-time file copy prompt if shown, launch CS2, and report whether the HUD changes to GSI connected.
- Hotkeys: Ctrl+Shift+O toggles visibility; Ctrl+Shift+Q exits.
- Do not expect the topmost desktop window to overlay exclusive fullscreen. Use borderless or windowed CS2 mode if necessary.
- A passing CI build is not represented as a successful live game test. The actual user's CS2 build and Windows display mode must be tested on the target PC.
