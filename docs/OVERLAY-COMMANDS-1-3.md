# Commands 1–3 — GSI and overlay foundation

## Command 1 — GSI data contract

- Added a token-authenticated JSON parser for CS2 Game State Integration.
- Reconstructs partial/delta payloads without overwriting fields that did not change.
- Projects only the local/currently observed player block, map, round, score, health, armor, money, active weapon, ammo and match statistics.
- Does not request or project allplayers data.

## Command 2 — transparent Windows overlay

- Added the standalone `ProjectB.Overlay.exe` WPF application.
- Borderless, transparent, topmost and mouse click-through window.
- HUD shows the current player, map/phase, round/score, HP/armor, money, K/A/D, MVP/score and active weapon/ammo.
- Global shortcuts: Ctrl+Shift+O toggles visibility; Ctrl+Shift+Q exits.
- Runs outside the CS2 process and does not inject or read game memory.

## Command 3 — local GSI receiver and automatic config

- Loopback-only receiver at `http://127.0.0.1:5105/gsi`; the existing Logitech endpoint on port 5000 remains untouched.
- Random local GSI token saved under `%LOCALAPPDATA%\ProjectB\gsi-token.txt`.
- On first launch, the overlay writes `gamestate_integration_projectb.cfg` into the CS2 `game\csgo\cfg` folder. If Windows denies access, it asks for UAC approval for that copy only.
- Config requests provider, map, round, local player state, local player weapons, local match statistics. It intentionally does not request `allplayers_*`, all grenades or spectator-wide enemy positions.
- The receiver validates the GSI auth token, accepts local requests only and merges GSI delta payloads.
- The HUD marks the feed disconnected after 18 seconds without a heartbeat/update.

## First test

1. Download and double-click `ProjectB-Overlay-0.11.0.exe`.
2. Approve the one-time Windows UAC prompt if the game folder is protected. The app writes only its own GSI config and does not overwrite Logitech's file.
3. Start or restart CS2 so it loads the new GSI config. No separate terminal, API or installer is required.
4. The HUD should change from waiting to connected when CS2 posts GSI.
5. Ctrl+Shift+O hides/shows the HUD; Ctrl+Shift+Q exits.

The overlay may require CS2 to run in borderless/windowed mode. A desktop topmost window is not guaranteed to appear over exclusive full-screen rendering. GSI updates depend on CS2 state changes and heartbeat, and some fields are available only while playing or spectating.

## Known test boundary

Automated parser tests and the Windows build do not replace a live local CS2 launch. The user's first test confirms the actual installed CS2 build, Windows permissions, GSI payload and display mode.


## ESP Lab — cenário sintético offline

- Atalho global: Ctrl+Shift+E abre/oculta a janela ESP Lab.
- Dentro da janela, o botão **ATIVAR ESP** ou F1 revela dois alvos fictícios atrás de obstáculos, com caixas 2D e linhas de referência.
- R reposiciona a cena; Esc fecha a janela de laboratório.
- A cena usa posições sintéticas locais e não altera a integração GSI nem recebe dados de entidades do jogo.
