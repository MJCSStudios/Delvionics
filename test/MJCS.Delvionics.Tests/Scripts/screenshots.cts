'use strict';
// Documentation mockups: only the isolated in-process test server and synthetic game data.
import { chromium, type Page, type Request as BrowserRequest } from 'playwright-core';
import path = require('node:path');
(async () => {
    const browser = await chromium.launch({ channel: 'msedge', headless: true, args: ['--ignore-certificate-errors'] });
    try {
        for (const [name, width, height] of [
            ['phone', 390, 844],
            ['tablet', 1280, 800],
        ] satisfies [string, number, number][]) {
            const page = await browser.newPage({ viewport: { width, height }, ignoreHTTPSErrors: true });
            await page.goto(process.env.TEST_URL!);
            await page.waitForSelector('[data-action="v_lights"]:enabled');
            await page.evaluate(() => {
                const label = document.createElement('div');
                label.textContent = 'DOCUMENTATION MOCKUP · SIMULATED DATA';
                Object.assign(label.style, {
                    position: 'fixed',
                    bottom: '0',
                    left: '0',
                    right: '0',
                    zIndex: '9999',
                    background: '#10202d',
                    color: '#edF7fa',
                    textAlign: 'center',
                    font: '11px Segoe UI',
                    padding: '5px',
                });
                document.body.append(label);
            });
            await page.screenshot({
                path: path.join(process.env.DELVIONICS_SCREENSHOTS!, name + '.png'),
                fullPage: true,
            });
            await page.close();
        }
    } finally {
        await browser.close();
    }
})().catch((error) => {
    console.error(error.message);
    process.exitCode = 1;
});