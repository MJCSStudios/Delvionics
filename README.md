# MJCS Delvionics

[![Build and test](https://github.com/MJCSStudios/Delvionics/actions/workflows/ci.yml/badge.svg)](https://github.com/MJCSStudios/Delvionics/actions/workflows/ci.yml) [![Latest release](https://img.shields.io/github/v/release/MJCSStudios/Delvionics?label=latest%20release)](https://github.com/MJCSStudios/Delvionics/releases/latest#assets) [![License: MIT](https://img.shields.io/badge/license-MIT-blue)](https://github.com/MJCSStudios/Delvionics/blob/HEAD/LICENSE)

An ASP.NET Core MVC dashboard for Star Citizen. One tray app runs on your gaming PC. A browser on the PC, phone or tablet displays telemetry and sends individual actions. The dashboard can be installed as an app on devices that trust its certificate. The native Android client is deferred.

Independent, unofficial project. Neither endorsed nor supported by RSI or Cloud Imperium Games. Review the [developer terms](src/MJCS.Delvionics.Game/Protocol/LICENSE), [notice](src/MJCS.Delvionics.Game/Protocol/NOTICE) and [origin](src/MJCS.Delvionics.Game/Protocol/ORIGIN.txt) before use. Free non-commercial use only. No game assets are included. The app icons are original artwork based on the Delvionics chevron.

### Screenshots

These documentation mockups are rendered from the application with simulated data. They contain no real telemetry, pairing credentials or personal network addresses.

<p align="center"><img src="docs/images/phone.png" alt="Delvionics phone dashboard mockup" width="280"> <img src="docs/images/tray.png" alt="Delvionics Windows tray mockup" width="320"></p>

![Delvionics tablet dashboard mockup](docs/images/tablet.png)

## Support

[![Leave an optional tip on Ko-fi](https://img.shields.io/badge/Ko--fi-Leave%20an%20optional%20tip-FF5E5B?style=for-the-badge)](https://ko-fi.com/mskurnik)

If you'd like to support my work, you can leave an optional tip on [Ko-fi](https://ko-fi.com/mskurnik). Thank you for your support!

## Reporting security vulnerabilities

See [SECURITY.md](SECURITY.md) for instructions on reporting vulnerabilities privately through GitHub. Please do not disclose vulnerability details in public issues.

## Download

Download the portable Windows x64 EXE or documentation ZIP from [GitHub Releases](https://github.com/MJCSStudios/Delvionics/releases). Published releases will appear there after maintainer review. The portable build includes .NET; no Stream Deck or phone app-store installation is required. Until a release is published, build from source using the commands below.

## Enable Star Citizen telemetry

1. Start a Star Citizen build that supports the telemetry service. Open **Options → Comms, FOIP, VR & Head Tracking**.
2. Set **Game Telemetry** to **Yes** to enable readings. Set **Game Telemetry Actions** to **Yes** if you want Delvionics buttons to send game actions. Enable **Game Telemetry Debug Info** if you want FPS and performance readings.
3. Keep **Local Services Access** at **Local Only**, where that option is available. The game endpoint stays on your PC at <code>127.0.0.1:2942</code>; do not expose that port to your LAN or the internet.
4. Delvionics normally reads the saved telemetry passphrase locally. If needed, select **Game Telemetry Passphrase** in the same options tab, then paste it only into the PC tray's **Settings → Telemetry passphrase** dialog. Never use your RSI account password or share the passphrase with a phone.
5. Enter the game and sit in a vehicle to see ship data. If you regenerate the passphrase, enter the new one in the tray or select **Read game profile again**.

Menu labels and availability depend on game version. See [RSI's telemetry documentation](https://developers.robertsspaceindustries.com/sc/sdk/5.0.0/telemetry/) and [official options guide](https://developers.robertsspaceindustries.com/resources/streamdeck/options/). Delvionics is independent of the official StarDeck plugin.

## Quick start on Windows

1. In Star Citizen, enable telemetry under **Options → Comms, FOIP, VR & Head Tracking**. Never use your account password.
2. Launch **MJCS.Delvionics.Companion.exe** from the release download (or **artifacts/pc** for a local build). No console window opens. The Delvionics window appears and an icon is added to the notification area. A fresh checkout starts in PC-only mode. Choose a trusted network under **Settings → Network** to connect your phone. A sanitized [LAN configuration example](src/MJCS.Delvionics.Companion/lan.example.json) is included. See [PC setup](docs/Companion.md#lan-settings).
3. Delvionics reads the telemetry passphrase from the game profile. If none is found, the dashboard runs without game data until you add one with **Passphrase…**. The game uses loopback port 2942. The dashboard uses TCP 7443.
4. On the phone, open the **Browser address** shown in the window. The certificate is self-signed. Compare its SHA-256 fingerprint with **Settings → HTTPS certificates** before trusting this session. If it cannot be verified, stop. Enter the six-digit **pairing code**, or select **Show QR code** and scan it.
5. Enter a ship. Check speed and shields against the cockpit. When safe, test one light toggle. The next telemetry sample confirms the actual state.

Closing the window keeps Delvionics running in the tray. Use **Quit Delvionics** in the tray menu to stop the server and end temporary links. To start Delvionics at every Windows sign-in, turn on **Start with Windows** under **Settings**. It starts hidden in the tray. Turn it off to remove the entry. Launching Delvionics again while it runs only brings the existing window forward.

The framework-dependent Windows build requires the ASP.NET Core 10 and Windows Desktop 10 runtimes. Keep its folder together. If the executable is missing, publish it using the commands below.

## Pairing and remembered browsers

Pair a browser with the six-digit code or the QR code in the Delvionics window. One successful exchange, five failed guesses or five minutes invalidate a code. **Generate new code** replaces it and leaves paired tabs alone. The QR code contains a private link that pairs and remembers the browser on scan. It is hidden until you select **Show QR code**, and it disappears when the window hides. Keep it out of screenshots and streams.

Leave **Remember this device** checked in the browser to save it for up to 365 days. Manage saved browsers under **Paired devices** in the window: **Rename**, **Revoke** one, or **Revoke all devices**. Each revocation asks for confirmation and takes effect on the browser's next request. Administration is only available in the local window. No network endpoint can list, rename or revoke devices. Details are in [Remembering and managing devices](docs/Devices.md).

The PC first checks DELVIONICS_PASSPHRASE, then the running game channel or the LIVE, PTU and EPTU channels under the installation in game-path.txt. The file holds only the installation path. Without it the standard Program Files location is used. The newest valid USER/Client/*/Profiles/default/attributes.xml telemetry entry in the selected channel is read locally. The browser never needs the game passphrase.

## Phone app, offline and screen awake

- **Install**: the dashboard has a web app manifest, original icons and a service worker, so it can run standalone without browser bars. Open the sliders menu and look under **Install app** for the right steps on your device. Installing needs a certificate the device trusts. Delvionics can create its own certificate authority for that, restricted to your PC's addresses. You then install its certificate on the phone. See [trusted HTTPS on LAN devices](docs/App.md#trusted-https-on-lan-devices).
- **Offline**: the service worker caches only the public page, styles, scripts, manifest and icons. Telemetry, actions, pairing responses, tokens and credentials are never cached. Without a network the page still opens, shows **No network**, and disables every action.
- **Keep screen awake**: check it in the sliders menu. The browser remembers the choice. The lock is released when the page is hidden and requested again when you return. Unsupported browsers and refusals are reported in the menu, and the screen then sleeps normally.

## Custom buttons

**Customize your dashboard** with the pencil. Drag widgets, add game buttons and manage screens. Save to this remembered browser on the PC or transfer a draft with JSON. See [Screen layouts](docs/Layouts.md).

Before your first save, the **Custom** tab lets each phone or tablet keep its own buttons for any action the game offers, such as emotes or your helmet. Select **Add a button**, filter by name, and choose a label and icon. Each tap sends one action. See [Custom tab](docs/App.md#custom-tab).

## Before using the dashboard

Use only your own PC and connected local devices. Anyone with the browser code and network access can issue commands. Do not share a private link or publish this server online. The game credential stays in the PC process. The dashboard keeps recent gauge values in memory. Saved browser credentials use cookies. The PC retains current session state in memory. Telemetry stays local; no analytics or cloud telemetry service is used. Optional update checks contact GitHub as described below. Clear copied links from clipboard and history. If a code is exposed, quit and restart Delvionics, then revoke saved devices.

The display depends on game version, seat, telemetry availability and network delay. It is supplemental. No automated actions or hold macros are included. Live game compatibility needs verification against your installation. For support, contact the MJCSStudios maintainers through [GitHub Issues](https://github.com/MJCSStudios/Delvionics/issues). For sensitive security or privacy reports, follow [SECURITY.md](SECURITY.md). Do not post passphrases, pairing links or personal data in public issues.

## Build and verify

Use the .NET 10 SDK and Node.js 24 with npm on Windows. The initial build restores locked npm dependencies, transpiles TypeScript, restores NuGet packages and generates the gRPC client from the bundled schemas. Published applications need no Node.js or TypeScript installation.

~~~powershell
dotnet build MJCS.Delvionics.slnx -c Release
dotnet test MJCS.Delvionics.slnx -c Release
dotnet publish src/MJCS.Delvionics.Companion -c Release -o artifacts/pc
dotnet run --project src/MJCS.Delvionics.Companion -c Release
~~~

To build a copy for another PC, run `pwsh tools/publish-single.ps1`. It writes one self-contained **artifacts/single/MJCS.Delvionics.Companion.exe** for 64-bit Windows. Recipients do not need .NET or any other files. Your lan.json and game-path.txt are left out, so it starts in PC-only mode. To pair phones, the recipient chooses their network under **Connect a phone or tablet** and selects **Apply**. If Star Citizen is not in the standard folder, they can also add game-path.txt or paste the passphrase when asked. Licence texts are under **Licences and notices…** in the tray menu. The exe is not code-signed, so Windows SmartScreen may warn on first launch.

To update the copy in artifacts/pc, run `pwsh tools/publish-pc.ps1`. It asks a running Delvionics to quit with `--quit` (stopping it after 15 seconds if it does not), publishes, keeps your lan.json and game-path.txt, copies the docs and starts Delvionics again hidden in the tray. Add `-Show` to open the window or `-NoStart` to only publish. A plain `dotnet publish` over a running copy fails because Windows locks its files, and it overwrites lan.json and game-path.txt with the copies in src/MJCS.Delvionics.Companion.

Browser source lives in [Client](src/MJCS.Delvionics.Companion/Client) and test utilities in [Scripts](test/MJCS.Delvionics.Tests/Scripts). Build and publish automatically compile them into `wwwroot/*.js` and `test/MJCS.Delvionics.Tests/*.cjs` before embedding or copying assets. Generated JavaScript and declaration files are ignored; edit the TypeScript sources. Run `npm ci` followed by `npm run build` to compile scripts separately, `npm run typecheck` to check all scripts, or `npm run watch` while editing dashboard code. The worker has its own WebWorker configuration, and tests use CommonJS output from `.cts` files. Browser API contracts are generated into `obj/typescript/contracts` for test type checking. Static markup selectors use explicit DOM types; isolated VM mocks use small test interfaces and assertions at the browser boundary.

The regular test run also executes the compiled [PWA tests](test/MJCS.Delvionics.Tests/Scripts/pwa.test.cts), including service worker, wake-lock and flight-tool checks against browser mocks. For the optional browser check install Edge, then run the following in PowerShell. Playwright is a locked development dependency. The test starts a temporary loopback HTTPS service with synthetic telemetry. Its test-only browser ignores certificate errors for that isolated fixture, so it can also check the service worker and offline mode. It never contacts the game. Set DELVIONICS_REQUIRE_SW=1 as well to fail when the worker does not register.

~~~powershell
$env:DELVIONICS_BROWSER_TEST = '1'
dotnet test MJCS.Delvionics.slnx -c Release
Remove-Item Env:DELVIONICS_BROWSER_TEST
~~~

To redraw the icons after changing the design, run `dotnet run tools/GenerateIcons.cs`. The PNG and ICO output is committed, so regular builds do not need it.

## Project guide

| Path | Responsibility |
| --- | --- |
| [src/MJCS.Delvionics.Core](src/MJCS.Delvionics.Core) | Shared C# records and game interface. Null means no reading. |
| [src/MJCS.Delvionics.Game](src/MJCS.Delvionics.Game) | Generated protobuf client, session authentication, game state projection and action allowlist. [Field mapping](docs/Game.md) |
| [src/MJCS.Delvionics.Companion](src/MJCS.Delvionics.Companion) | Kestrel HTTPS, pairing, reconnect loop, MVC routes and the runtime that starts and restarts them. [PC setup](docs/Companion.md) |
| [src/MJCS.Delvionics.Companion/Tray](src/MJCS.Delvionics.Companion/Tray) | Notification-area icon, status window, passphrase prompt and device manager (WinForms). |
| [Views](src/MJCS.Delvionics.Companion/Views/Deck) and [wwwroot](src/MJCS.Delvionics.Companion/wwwroot) | Razor shell, responsive controls, live update stream, manifest, service worker and wake lock. [Browser guide](docs/App.md) |
| [test/MJCS.Delvionics.Tests](test/MJCS.Delvionics.Tests) | xUnit, simulated HTTP/2 game peer, TLS and runtime integration tests, WinForms window tests, Node PWA tests and optional Edge checks. |
| [tools](tools) | Icon generator and the publish script. Not part of the build. |

The browser receives changed samples on one streaming GET /events response (Server-Sent Events format, no client library) and sends POST /action with a JSON name and either temporary or saved authorization. The game adapter checks that name against ListTriggerableActions, then sends one TriggerGameAction request. TelemetryStream updates the latest shared snapshot independently. GET /state returns a single snapshot. A future native client can use these same endpoints. XML documentation is generated alongside the assemblies.

## License

Original Delvionics code and documentation are licensed under the [MIT License](LICENSE), copyright (c) 2026 Delvionics contributors.

CIG protocol definitions and code generated from them remain subject to the [Star Citizen Developer Terms and Licence](src/MJCS.Delvionics.Game/Protocol/LICENSE). Other dependencies retain their respective licenses. The bundled Star Citizen integration is subject to CIG's free, non-commercial use requirements; MIT does not override those terms. See [Third-party notices](THIRD_PARTY_NOTICES.md) for attribution, scope and included license texts.

## Local configuration and publishing source

Machine-specific `lan.json` and `game-path.txt` files, remembered devices, certificates, private identities, environment files, local assistant settings, logs and build output are excluded by `.gitignore`. Keep your local copies private. To customize a checkout, copy [lan.example.json](src/MJCS.Delvionics.Companion/lan.example.json) to `src/MJCS.Delvionics.Companion/lan.json` or [game-path.example.txt](src/MJCS.Delvionics.Companion/game-path.example.txt) to `src/MJCS.Delvionics.Companion/game-path.txt`, then edit the local copy. Both files are optional: without them the app defaults to PC-only access and the standard game installation path. The tray's saved network choice takes priority.

Publish source from the repository, and distribute portable builds separately through GitHub Releases. Review screenshots and release attachments for pairing codes, private links, addresses and personal information. Git ignore rules do not remove files already committed or staged; inspect Git status before pushing and remove sensitive files from tracking if necessary.

## Updates and release builds

The current application version appears under **Settings → About & updates**. Select **Check for updates**, or use the tray menu. Optional daily checks are off by default. Checking contacts GitHub with your public IP address and app version; no game data or pairing credentials are sent. A newer stable version offers **View release**.

<img src="docs/images/tray-updates.png" alt="Tray version and optional update checks mockup" width="320">

Offline errors leave the dashboard working. See [security and privacy details](SECURITY.md).

To upgrade, download the release, quit Delvionics from the tray, and replace the EXE in the same folder. Per-user settings and saved pairing identities remain in place. Keep the previous EXE for rollback. Updates are not installed automatically. Builds are unsigned; checksums establish file integrity, not publisher identity.

[Build and release instructions](docs/Releasing.md) describe Windows CI, locked dependencies, automatic patch version bumps and releases for every PR merged into `main`, manual version tags, packaging and signing prerequisites. Releases publish only after successful tests and asset uploads. Version bumps are stored in release tag commits; `main` keeps its development baseline version. Public ZIPs include documentation and license notices. The bare EXE embeds the license texts in **Settings → Licences and notices**.

## Accessibility

Keyboard navigation, named dialogs, focus restoration, selected-state information, important-status announcements, larger editor touch targets, reduced motion, and system contrast preferences are supported. The tray also follows Windows text size. See [Accessibility](docs/Accessibility.md) for controls, automated coverage and the manual assistive-technology release checks.