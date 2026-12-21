# Phone and tablet dashboard

[Remembering and managing devices](Devices.md) · [PC setup](Companion.md)

MJCS Delvionics runs in your browser. The PC companion serves the MVC page, CSS and plain JavaScript. There is no app store and no cloud account. Where the device trusts the certificate, the same page can be installed as a standalone app. The console is dark in both portrait and landscape.

## Pair a tab

1. Start Delvionics on the PC as described in the [project README](../README.md). Use your own PC and device on a trusted local network.
2. Open the LAN address shown in the Delvionics window, tap **Pair PC** and enter the six-digit code from the window. Alternatively, select **Show QR code** on the PC and scan it. Keep the game passphrase on the PC.
3. Wait for **Live**. A paired tab can show **Offline** while Star Citizen has no connection to the companion. **No network** means this device cannot reach any network. The sliders button opens connection details, device settings and the action picker.
4. Use **Forget this device** to revoke the saved browser or **Disconnect** to end a temporary pairing.

The link fragment is removed from the address bar on load. Temporary tabs use an in-memory bearer. Saved devices use an HttpOnly cookie. No telemetry history is written to browser storage. Live values arrive over one long-lived `GET /events` response instead of repeated polling. The PC pushes a sample only when it changes, at most ten times per second, and sends a heartbeat every 15 seconds while nothing changes. The page reconnects after one second, backing off to 15 seconds, and closes the connection while the tab is hidden or the device is offline. It reconnects as soon as you return. If nothing arrives for 25 seconds, it reconnects.

## Keep screen awake

Open the sliders menu and check **Keep screen awake** under **This device**. The status line below it explains what is happening.

| Status | Meaning |
| --- | --- |
| Screen stays on while Delvionics is visible | A screen wake lock is held. |
| Resumes when Delvionics is visible again | Switching apps or locking the phone released the lock. It is requested again when the page becomes visible. |
| The device released the screen lock… | The system ended it, for example in battery saver. The next tap tries once more. |
| This browser cannot keep the screen awake | The Screen Wake Lock API is missing. Change the display timeout in the device settings instead. |
| The browser refused… | Permission, battery saver or an untrusted page blocked the request. Delvionics does not retry on its own. Toggle the box to try again. |

The choice is stored in this browser's local storage as `stardeck.keepAwake` and restored on the next visit. If storage is blocked, the setting lasts until the page closes. The lock never keeps the PC or the game awake.

## Install as an app

The page links a web app manifest with standalone display, the Delvionics name, dark theme colors and original icons (192 px, 512 px, a maskable 512 px icon and a 180 px Apple touch icon). The sliders menu shows the right step under **Install app**.

- **Chrome, Edge and Samsung Internet**: an **Install Delvionics** button appears when the browser offers installation. Otherwise use the browser menu, then **Install app** or **Add to Home screen**.
- **Safari on iPhone and iPad**: tap **Share**, then **Add to Home Screen**. A Home Screen app keeps its own storage, so pair it once inside the app.
- **Installed**: the menu reads "Running as an installed app". The layout reserves space for notches and home indicators.

### Offline behaviour

The service worker (`/sw.js`) caches only the public app shell: the page, deck.css, app.js, custom.js, render.js, connection.js, the manifest and the icons. It fetches these from the network first and uses the cache only when the PC cannot be reached, so updates arrive immediately. It never handles or stores `/state` or `/events` telemetry, `/action` requests, `/pair` responses, `/remember` or `/forget`, any request with an Authorization header, query strings or other paths. The shell contains no telemetry, tokens or credentials. Offline, the page opens from the cache, shows **No network**, and disables every action button and the action picker. Pairing waits until the PC can be reached.

## Trusted HTTPS on LAN devices

Browsers allow service workers, and therefore offline mode and the install prompt in Chrome and Edge, only on HTTPS pages whose certificate the device trusts. Delvionics uses a self-signed certificate created on your PC. After you verify the fingerprint and continue past the warning, the dashboard works normally in a browser tab. The browser still treats the certificate as untrusted, so:

- Chromium-based browsers refuse to register the service worker. Offline mode is unavailable and the menu explains that installation needs a trusted certificate. This was confirmed with Edge during testing.
- A Home Screen shortcut may still be possible, for example in Safari. It opens the same online page, needs the same certificate warning accepted, and does not work offline.
- The wake lock may also be refused on an untrusted page. The menu then says so.

For a fully installable, offline-capable app, the phone must trust the certificate that Delvionics presents. Delvionics can do this with its own certificate authority (CA), created on request:

1. Give the PC a fixed LAN address, for example with a DHCP reservation. The CA covers only the addresses it was created for.
2. In the Delvionics window, open **Settings → HTTPS certificates**, select **Create trusted certificate…** and confirm. The CA is restricted by critical X.509 name constraints to this PC's listener addresses and the reserved name `stardeck.invalid`, so it cannot vouch for any other website. Its key is stored encrypted for your Windows account in `%LOCALAPPDATA%\MJCS.StarDeck\ca.dpapi`. Delvionics issues its own server certificate from it, valid for 397 days, and renews it 30 days before expiry. New connections use it immediately, without a restart.
3. Select **Save CA certificate…** and copy the `.crt` file to the phone, for example over USB. It contains only the public certificate. Never copy `ca.dpapi`.
4. On Android open **Settings → Security & privacy → More security settings → Encryption & credentials → Install a certificate → CA certificate** and choose the file. Menu names vary by maker. Android requires a screen lock and shows a "network may be monitored" notice for user-installed CAs. Compare the SHA-256 fingerprint under **Trusted credentials → User** with the one in the Delvionics window.
5. Open the LAN address again. Chrome, Edge and Samsung Internet now trust it. The service worker registers and **Install Delvionics** appears. Firefox needs its hidden "Use third party CA certificates" setting.

If the PC address changes to one the CA does not cover, Delvionics uses the built-in certificate and the window says why. Phones then show a warning until you create a new CA and install it. **Use built-in certificate** deletes the CA. Remove it from each phone under **Trusted credentials → User**. Delvionics never installs certificates or changes trust settings on the PC or phone, and does not weaken TLS. Windows certificate validation was used in testing to confirm that the CA's certificates for other addresses and host names are rejected. Check enforcement on your phone before relying on it, as browser behaviour can differ.

Without the CA, use the dashboard in a browser tab. Bookmark the base address and remember the device.

## Flight deck

The five tabs change the local page only. They never send gameplay actions. Widths up to 740 CSS pixels stack flight instruments above ship status and arrange the six tiles in two rows. Larger windows place the panels side by side and show all six tiles across.

- The flight panel shows speed, heading and altitude above radar altitude, vertical speed and atmospheric density. Tap the panel to open the detailed readings.
- Tap a gauge to switch between **Number**, **Bar**, **Ring**, **Graph** and **Tape**. The graph uses up to 64 samples from the current gauge. It starts fresh when opened, when changing ship or boost metric, or after a gap in telemetry. It is a sample sequence with no fixed time scale.
- Ship percentages display **LOW** at or below 30% and **CRIT** at or below 15%. These thresholds are dashboard choices. A dash means the game has not supplied a value. A question mark beside a warning means the warning state is unknown.
- **Boost** displays thrust output during spool-up and reserves at full output or idle. Tap to inspect both values when available. This tile only displays telemetry.
- Use the gear, light, VTOL and door tiles to toggle a system. Radar ping sends one pulse request. Master and operator mode cycle forward. Quantum drive requests quantum mode. It does not select a destination or start a jump.

Each action needs a deliberate tap and must appear in the current action list. Grey controls indicate unavailable actions, including while offline. For other actions, open the sliders button, filter by name, select a command and press **Send once**. Accepted actions show no message. The tile state or the next telemetry sample shows the result. Only failures appear at the bottom of the screen, such as an action the game refused, no confirmation within two seconds, or no network. A game acknowledgement and the resulting telemetry can arrive separately. If you see no confirmation, check the game before trying again.

## Power card

The **Power** card on the Systems tab shows whether each system group is switched on: power plant, engines, weapons, coolers, life support, gravity generators, sensors, shield generators and shield emitters. A dash means the ship or seat reports no power state. Below it, the PWR, WPN, THR, SHLD, COOL, QDRV and RADR lamps show the game's warning panel: teal for normal, grey for powered off, amber for a minor fault and red for a major fault. A question mark means the state is unknown. Faults are summarised underneath.

The game reports only on or off, not power levels or distribution, so the card shows no power bars. To change power, add the game's power actions to the Custom tab if it offers them for your seat. Filter for `power`, `shield`, `weapon`, `engine` or `cooler`.

## Player tab

| Card | Readings |
| --- | --- |
| Player | Player name and CrimeStat in the current jurisdiction |
| Wallet | United Earth Credits balance |
| Situation | On foot, EVA or seated, the seat name and crew role (pilot, gunner or crew) |
| Jurisdiction | The law jurisdiction you are in, and whether you are inside an armistice zone |
| Vitals | Health, blood oxygen, food and hydration as gauges, plus heart rate, body temperature and intoxication |
| Surroundings | Breathable air or **Helmet needed**, local gravity, atmospheric pressure, outside temperature and radiation rate |
| Game | Game state and frame rate |

Vitals use the same thresholds as ship gauges: **LOW** at or below 30% and **CRIT** at or below 15%. Food and hydration drop over time and recover by eating and drinking, so a low value is a warning. **Helmet needed** and intoxicated or overdosed readings appear in red. Zero gravity and zero pressure are real readings in space. A dash means the game has not sent the value. Vitals and the wallet are only sent while your character exists in the game, and the radiation rate uses the game's own units.

The wallet balance is visible on every paired device, like your name and CrimeStat. Keep that in mind when you share or stream a phone screen.

## Screen editor

See [Screen layouts](Layouts.md) for per-device editing, backup and transfer. The following Custom tab instructions apply to the original dashboard before the first layout save.

## Custom tab

The **Custom** tab holds buttons you choose, for example emotes or your helmet. Select **Add a button**, type part of a name in **Find an action** (such as `emote` or `helmet`), pick one, and give it a label and icon. The list contains exactly the actions the game currently offers for your seat and mode. Delvionics cannot add actions the game does not advertise. Use **Edit buttons** to reorder (▲ ▼), rename or remove buttons, then **Done**. Edit mode never sends actions.

Each tap sends one action once. Holds and macros are not supported. Grey buttons are not offered by the game right now, and the hint below the grid says how many. The layout, up to 48 buttons, is saved in this browser's local storage as `stardeck.custom`. Each phone or tablet keeps its own layout. Labels are shown as plain text.

## Other pages

| Tab | Readings |
| --- | --- |
| Systems | Hit, proximity and missile warnings, gauges, the action picker and the **Power** card |
| Navigation | Location hierarchy, quantum state and quantum fuel |
| Mission | Tracked contract, completed and total objectives, remaining hours, minutes and seconds |
| Player | Your character: name, CrimeStat, UEC wallet, situation and vitals, described below |
| Custom | Your own action buttons, described above |

## Implementation and checks

The MVC view in [Index.cshtml](../src/MJCS.Delvionics.Companion/Views/Deck/Index.cshtml) provides the shell, manifest link and icons. [deck.css](../src/MJCS.Delvionics.Companion/wwwroot/deck.css) handles responsive styling. [connection.js](../src/MJCS.Delvionics.Companion/wwwroot/connection.js) owns pairing, the live update stream and action requests. [render.js](../src/MJCS.Delvionics.Companion/wwwroot/render.js) builds each page once per navigation and updates text, percentages and disabled states in place. [custom.js](../src/MJCS.Delvionics.Companion/wwwroot/custom.js) stores and validates the Custom tab layout. [app.js](../src/MJCS.Delvionics.Companion/wwwroot/app.js) registers the service worker and owns install guidance, network state and the wake lock. [sw.js](../src/MJCS.Delvionics.Companion/wwwroot/sw.js) is the shell-only service worker. [manifest.webmanifest](../src/MJCS.Delvionics.Companion/wwwroot/manifest.webmanifest) describes the installed app. Game-provided text is never used as HTML.

For an end-to-end check, try both a narrow portrait viewport and a wide landscape viewport. Verify a fresh tab cannot send commands, pair it, open each page and change gauge styles. Leave a filter partly typed while new samples arrive and check its text stays intact. Toggle **Keep screen awake**, lock and unlock the phone, and check the status line. Turn on airplane mode and confirm **No network** and disabled controls. Compare a known ship reading to the cockpit. In a safe setting, tap one supported light toggle and confirm the change once in the game. Disconnect and confirm values clear and controls disable.
