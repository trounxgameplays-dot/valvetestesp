# Command 5 — Guided, measured map calibration

## Delivered

- Replaced the assumption that every CS2 radar is axis-aligned with a 2D affine calibration fitted from measured server-world/map-image landmark pairs.
- Added a local map-image picker to the WPF desktop. The operator places the exact map image in the desktop's `maps` folder; no bundled or invented map image is used.
- Added a calibration click mode. Clicking a landmark copies a ready-to-run `css_projectb_calibrate_mark <mapX> <mapY>` command, with normalized coordinates measured against the displayed image after its aspect-ratio-preserving fit.
- Added administrator-only CounterStrikeSharp commands:
  - `css_projectb_calibrate_start`
  - `css_projectb_calibrate_mark <mapX> <mapY>`
  - `css_projectb_calibrate_status`
  - `css_projectb_calibrate_finish`
  - `css_projectb_calibrate_cancel`
- The server records the invoking administrator's actual pawn world position for each clicked map landmark. It does not read the CS2 client process or estimate player coordinates from the desktop.
- Requires at least four measured, well-spread reference points. The least-squares fit rejects collinear/degenerate points and records RMS error, maximum error, fit version, and all measured reference pairs in the server-local JSON config.
- Saving is blocked when RMS residual exceeds 1.5% of the normalized map extent or the maximum residual exceeds 4%.
- The saved affine transform maps world X/Y into normalized image coordinates and transforms the player's actual server-side view direction using the same calibrated matrix.
- Existing axis-aligned `minWorldX/maxWorldX/minWorldY/maxWorldY` calibration remains supported for backward compatibility.
- A calibration session is discarded if the map changes or if it remains unsaved for 30 minutes. Cancel never modifies the previously saved map transform.

## Desktop map image

By default, create a `maps` folder beside `ProjectB.Observer.exe`. Place a real top-down radar/map image in it and name it exactly after the CS2 map:

```text
ProjectB.Observer.exe
maps/
  de_mirage.png
  de_ancient.png
  de_anubis.png
```

PNG, JPG and JPEG are supported. Use the same complete image for all clicks and do not crop, resize or replace it partway through a calibration session. The application does not download, fabricate or bundle proprietary game map images. If the map name is not yet arriving from live telemetry, set `PROJECTB_MAP_NAME` to the exact current map name before starting the desktop. To use a different folder, set `PROJECTB_MAPS_DIR`.

## Administrator permission

Add a dedicated permission to the authorized administrator in the server's `game/csgo/addons/counterstrikesharp/configs/admins.json`:

```json
{
  "Project B calibration admin": {
    "identity": "YOUR_STEAMID64",
    "flags": ["@projectb/calibrate"]
  }
}
```

Replace the identity with the administrator's own SteamID64. This is a server-local admin configuration; do not add it to the Project B repository.

## Calibration procedure

1. Use a private CS2 server you own or are authorized to administer. Install the Command 5 adapter and load the exact map you intend to calibrate.
2. Start Project B desktop. Set `PROJECTB_MAP_NAME` if no telemetry snapshot exists yet. Confirm that the correct local map image is visible.
3. Enable `PICK MAP POINT`. Click a recognizable landmark on the image. Project B copies a command such as `css_projectb_calibrate_mark 0.235000 0.710000`.
4. In CS2, move the authorized calibration administrator to the exact same physical landmark and run the copied command in the in-game console or chat (chat form: `!projectb_calibrate_mark 0.235000 0.710000`).
5. Repeat for at least four non-collinear landmarks distributed around the map. Six to ten landmarks are recommended; include points near different outer areas, not four points clustered together.
6. Run `!projectb_calibrate_status` to check the point count.
7. Run `!projectb_calibrate_finish`. The plugin calculates the affine transform, checks residual error and writes the result atomically to `ProjectBObserver.json`.
8. On a successful save, the adapter uses the new transform for subsequent real server snapshots. No guessed bounds or synthetic player data are introduced.

Use `!projectb_calibrate_cancel` to discard an unfinished session. Existing saved calibration remains unchanged.

## Coordinate definition and quality checks

- `mapX=0` is the left edge of the image; `mapX=1` is the right edge.
- `mapY=0` is the top edge; `mapY=1` is the bottom edge.
- The operator selects image positions; the plugin records the administrator's actual CS2 dedicated-server world position at that same landmark.
- The fitted transform is:
  - `mapX = A*worldX + B*worldY + C`
  - `mapY = D*worldX + E*worldY + F`
- A position transformed outside the normalized image is rejected. Positions are never clamped.
- The fitter normalizes source coordinates before least-squares solving to reduce numerical-conditioning problems.
- At least four points are required so the residual offers a quality check instead of the zero-residual three-point minimum.
- The final RMS and maximum errors are retained in the JSON file together with the measured reference points for auditing and recalibration.

## Important verification boundary

CI validates the affine mathematics with deterministic geometry tests, validates the existing legacy transform, compiles the administrator commands and packages the updated API/desktop/plugin. It does not claim that any CS2 map has been calibrated. The operator must perform the landmark walk-through on the real authorized server using the exact local map image. No sample players, client-memory readers, injected modules or fabricated map transforms are part of this workflow.
