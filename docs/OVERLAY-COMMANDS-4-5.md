# Overlay commands 4–5 — packaging and acceptance

## Command 4 — Windows packaging

- Added a self-contained win-x64 publish of `ProjectB.Overlay.exe`.
- Added the overlay component to the Inno Setup installer, a desktop shortcut, and Start menu shortcuts. The default setup type is overlay-only.
- The full release ZIP contains the overlay binary alongside the API, Observer, server adapter, scripts and documentation.
- The installer launches only the overlay after setup when the overlay component is selected; it does not launch the older Observer automatically.
- The overlay runs as the original (non-elevated) Windows user. It requests UAC only when it must copy its unique GSI config into the protected CS2 install folder.

## Command 5 — first-run acceptance

- The current Windows workflow builds and checks the overlay EXE as part of release packaging.
- Smoke tests cover GSI token validation, malformed JSON handling, initial payload projection and delta merge behavior.
- The user test is deliberately small: install, open the overlay, approve the one-time file copy prompt if shown, launch CS2, and report whether the HUD changes to GSI connected.
- Hotkeys: Ctrl+Shift+O toggles visibility; Ctrl+Shift+Q exits.
- Do not expect the topmost desktop window to overlay exclusive fullscreen. Use borderless or windowed CS2 mode if necessary.
- A passing CI build is not represented as a successful live game test. The actual user's CS2 build and Windows display mode must be tested on the target PC.
