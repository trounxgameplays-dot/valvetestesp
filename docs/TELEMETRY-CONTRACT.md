# Telemetry contract v1

The server adapter sends complete snapshots to `POST /api/v1/snapshot` with `Authorization: Bearer <PROJECTB_API_TOKEN>`.

The JSON contract is documented in the Project B source ZIP. Coordinates are normalized (0..1) and supplied by the authorized server-side adapter. Use server-scoped pseudonymous player IDs. Invalid fields, duplicate IDs, oversized snapshots, and old ticks are rejected.

The desktop UI is a separate operator console. It does not attach to or modify the game process. Keep the API on a private network behind TLS and firewall rules when remote access is enabled.
