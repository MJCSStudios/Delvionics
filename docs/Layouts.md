# Screen layouts

Pair and remember the browser. Select **Edit** (pencil) to start from your saved screens or from the presets and local Custom buttons. Game commands are disabled while editing.

- Use **Screens** to organize pages. Start from a template or an empty screen. You can keep up to 10 screens with 48 tiles each.
- Use **Add** for a telemetry widget or game action. A game button can only fire when the game offers that action. Check your seat and game mode if it is unavailable.
- Drag a dotted handle onto another tile to change order. Alternatively select the tile and use Earlier or Later. Adjust its width, label and appearance. Choose **Tile height → Half** for a compact tile or **Full** for its original height. Height is saved and included in JSON exports; older layouts default to Full. The grid wraps to fit the display.
- **Undo** steps back through draft changes. **Cancel** discards them. **Save** writes the full layout to the PC for this remembered browser. Other paired browsers keep their own screens.

## Backup and transfer

Choose **Edit → Screens → Export JSON** to download the whole draft, including unsaved changes. The file contains screen names, tile settings and action identifiers. It excludes pairing credentials, game secrets and live readings. Labels may contain personal information.

On another paired browser choose **Edit → Screens → Import JSON**. Pick the file, confirm replacement of the draft, review the actions and choose **Save**. Import replaces all screens together. Cancel to keep the previous layout. Restore default screens also changes the draft only.

Export before clearing cookies, forgetting the device or revoking it on the PC. A fresh pairing has a new identity. Revoking or removing the old record also removes its layout. A companion restart preserves saved layouts.

## Implementation

The browser uses widgets.js for tile definitions and rendering, editor.js for draft interactions and layouts.js for file validation and synchronization. The service worker caches public assets only.

GET /layout returns the current revision and layout for the authenticated remembered browser. POST /layout accepts the same envelope with the previously read revision and a version 1 layout containing ordered pages and tiles. Both use the companion request header and browser cookie. The server derives identity from the cookie. Requests are limited to 256 KiB. LayoutEndpoints.cs validates the document and DeviceStore.cs writes it with the paired device record.

If another tab saves first, the server returns HTTP 409. Export your draft before reloading. Review the latest version before importing your copy to avoid overwriting changes.