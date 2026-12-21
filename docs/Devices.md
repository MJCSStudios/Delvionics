# Remember and manage browsers

[PC setup](Companion.md) · [Phone and tablet dashboard](App.md)

## Pairing

Open the LAN HTTPS address shown in the Delvionics window on your phone or tablet. Verify the certificate fingerprint against the window. Enter the six digits under **Pairing code** and select **Pair this device**. Select **Generate new code** for another device or to replace a code. One successful exchange, five failed guesses or five minutes invalidate the code. The window then shows dashes and explains why. A new code leaves existing tabs paired. Quitting Delvionics invalidates temporary links. Saved devices persist.

To pair by camera, select **Show QR code** and scan it with the device on the same trusted LAN. Open it in your browser and verify the fingerprint before trusting it. The link pairs and remembers that browser automatically. The QR code contains a private browser token. It stays hidden until requested, is hidden again when the window hides, and is offered only for LAN addresses. A loopback-only configuration shows the address without a QR code. The PIN still works.

## Remembering

Leave **Remember this device** checked and give the browser a recognizable name. QR pairing remembers it automatically. For shared devices, use the PIN with the box unchecked to pair only the current tab. In the sliders menu, select **Remember this device** to save a temporary session or **Forget this device** to revoke a saved one.

Bookmark the base HTTPS address without the private fragment, or install the dashboard as an app. Reopen it in the same browser profile on the same host. The cookie lasts up to 365 days. A different IP address, another browser profile, clearing site data, blocking cookies, or closing a private browser session can require re-pairing. On some phones an installed app has its own storage and needs pairing once inside the app. A DHCP reservation can keep the PC address stable. A phone camera may open a different browser from your usual one.

## Managing from the PC

The **Paired devices** tab in the Delvionics window shows each name, a short public ID and the last activity. Hold the pointer over a name for the pairing and expiry dates in local time. The short ID tells apart browsers with the same name. Neither a secret nor a token digest is shown.

| Button | Effect |
| --- | --- |
| Rename | Change the label. Up to 40 letters, numbers, spaces or ._()- |
| Revoke | Remove that browser after confirmation |
| Revoke all devices | Remove every remembered browser after confirmation |

The list refreshes every few seconds while the window is open.

Revoked credentials stop working on the next request. Temporary tabs and the current private QR link remain valid until Delvionics quits. If a link leaks, quit and restart Delvionics to invalidate it, then select **Revoke all devices**. Device management is available only in this local window. No network endpoint can list, rename or revoke devices.

## Stored data

Windows saves device labels, timestamps, random identifiers token hashes, layout revisions and optional [screen layouts](Layouts.md) in %LOCALAPPDATA%\MJCS.Delvionics\devices.json. Last activity is checkpointed about every ten minutes. Expired records cannot authenticate and are removed on the next registry update. The browser stores its own random credential in a Secure, HttpOnly, SameSite=Strict cookie. The game passphrase and telemetry are excluded from these files. The PC protects its HTTPS identity in tls.dpapi using the current Windows account. The self-signed certificate is reused until the listener addresses change or it approaches expiry. Verify a changed fingerprint against the Delvionics window. The only other browser storage is the keep-screen-awake preference, the Custom tab layout and the service worker's public shell cache. When the optional Delvionics certificate authority is used, its key is in ca.dpapi, protected the same way as tls.dpapi.