# Star Citizen telemetry adapter

[PC setup](Companion.md) covers where the telemetry passphrase comes from and how pairing works.

This PC-only adapter targets the local Star Citizen game client. It does not install hooks, scan processes, or generate keystrokes. The phone needs only the companion's pairing information. Never enter an RSI account password in either application.

## Preparing the game

1. Use a build that exposes the Star Citizen game telemetry service. Under **Options → Comms, FOIP, VR & Head Tracking**, set **Game Telemetry** to **Yes**, **Game Telemetry Actions** to **Yes** for controls, and optionally **Game Telemetry Debug Info** to **Yes** for FPS. Keep **Local Services Access** at **Local Only** where available. Obtain **Game Telemetry Passphrase** in the same tab. See [RSI’s official options guide](https://developers.robertsspaceindustries.com/resources/streamdeck/options/). The default listener must be available at 127.0.0.1 on port 2942.
2. Give the telemetry passphrase only to the PC companion. The trimmed value must contain 1–128 printable ASCII characters. A regenerated passphrase invalidates the existing stream. Restart the companion with the new passphrase.
3. Enter the game, sit in a vehicle and compare the readings with the cockpit. A missing ship while on foot is expected. Frame rate depends on the optional debug telemetry field. Upstream calls its switch `server.game.telemetry.debug.displayinfo`.

No firewall rule is needed for the game endpoint. The adapter only uses local HTTP/2, without a proxy or redirects. Bearer metadata authenticates requests to the game. It does not authenticate the process listening on the port. Use the adapter only on a trusted PC. The separate PC-to-device connection uses its own credentials. Neither the passphrase nor raw gRPC errors belong in a telemetry sample.

## Protocol and lifecycle

The [protocol folder](../src/MJCS.Delvionics.Game/Protocol) contains the unmodified upstream v1 schemas, original licence, copyright notice and source revision. The project builds C# request and response classes with Grpc.Tools. No Rust runtime or Stream Deck installation is required. Only the PC project depends on gRPC.

The service name is `sc.game.telemetry.v1.GameTelemetryService`. Each request carries the metadata header `authorization` with a case-sensitive `Bearer ` prefix and the telemetry passphrase.

| Method | Request | Result |
|---|---|---|
| ListTriggerableActions | Empty | Unique action names for this connection, matched exactly with ordinal comparison. |
| TelemetryStream | Empty | A stream of game samples, normally around 20 per second. |
| TriggerGameAction | One catalog action_name, no hold_ms | Acknowledgement or a failure. Actual toggle state always comes from telemetry. |

The adapter opens one stream per client. It fetches a new catalog every time and enables actions only after the first complete sample. Ending the stream clears the allowlist. Connection setup and unary calls each have five-second limits. The companion can impose tighter limits. Received gRPC messages are limited to one MiB. The adapter never schedules commands, automatically retries a button press, or sends a command based on telemetry.

## Field mapping

Each projection starts from a fresh sample. Missing strings are empty. Missing numbers and booleans are null. Readings of zero remain valid. Non-finite numbers are unavailable. Ratios are clamped to 0–1 and converted to percentages.

| Display | v1 fields | Notes |
|---|---|---|
| Game | game.state, game.debug.fps | A valid header and game block are required. |
| Ship | vehicle.state.name, class_name | Use class_name when the localized name is empty. |
| Instruments | vehicle.state.flight.instruments | Heading in degrees, speed and vertical speed in m/s, altitude and radar altitude in m, atmospheric density in kg/m³. |
| Reserves | instruments.hydrogen_fuel, quantum_fuel, boost.reserves | Optional quantum fuel remains absent when a ship has no tank. |
| Boost | instruments.boost.engaged, output | Output is available while engaged. Reserve is independent. |
| Ship condition | vehicle.state.health, shields.level | Overall percentages. Individual shield faces are omitted. |
| Controls | flight.state.gear, vtol, lights_enabled, doors.open_state | Moving gear or VTOL reports neither endpoint until motion finishes. |
| Lamps | vehicle.state.annunciators.hit, prox, misl | Minor and major warnings, flashing or steady, are active. Nominal and off are inactive. |
| Modes | vehicle.state.master_mode.mode, actor.state.operator_mode, vehicle.state.quantum_travel.state | Current observed states. Selecting quantum mode does not confirm travel. |
| Pilot and navigation | actor.state.player_name, crime_stat, location.hierarchy | Localized hierarchy from outermost to innermost with record IDs as fallback. |
| Power | vehicle.state.power.*, annunciators.pwr, wpn, thr, shld, cool, qdrv, radr | On or off per system group, null without a power block. Lamps map to ok, off, minor or major. No power level or distribution exists in v1. |
| Player situation | actor.state.uec_balance, locomotion, crew_role, seat_name, location.jurisdiction, location.armistice_zone | The balance is shown only when a player state block is present. Role and seat are empty unless seated. |
| Vitals | actor.vitals.health, oxygen, hunger, thirst, body_temperature, heart_rate, intoxication_level | Gauges become current ÷ max as a percentage and need a positive max. Hunger and thirst are fill levels, so low is bad. A heart rate of 0 and intoxication outside 0–3 are treated as missing. |
| Surroundings | actor.vitals.gravity, pressure, actor.environment.external_temperature, ambient_radiation_rate, breathable_atmosphere | Zero gravity and zero pressure are valid. Negative gravity, pressure or radiation rates are treated as missing. |
| Mission | actor.state.tracked_contract.details | Title, completed and total visible objectives. Remaining seconds are rounded up using header.game_time_unix_ms and floored at zero. Untimed contracts have no countdown. |

Contract details may arrive only once per revision. The mapper retains them in memory until the revision changes, tracking stops, the actor disappears or the connection ends. A pending revision leaves the mission blank until the new details arrive.

## Verification

Run `dotnet test test/MJCS.Delvionics.Tests --filter FullyQualifiedName~GameTests` from the project root. Tests exercise the generated client through a synthetic HTTP handler that reads and writes actual gRPC-framed protobuf bytes. They require neither the game nor real credentials.

For a live smoke test, compare instruments while landed, toggle lights once and check the returning telemetry, then leave the pilot seat and verify ship readings clear. Disconnect the game and check that no actions remain available. Local tests cannot verify the installed game's settings, build compatibility, or the state of its input maps.


