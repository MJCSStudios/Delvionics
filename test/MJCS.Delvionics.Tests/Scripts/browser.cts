'use strict';
// Runs only against the ephemeral in-process HTTPS test fixture, never the real game.
import { chromium, type Page, type Request as BrowserRequest } from 'playwright-core';
import assert = require('node:assert/strict');

// Manifest, shell cache, offline behaviour and the keep-awake preference on a paired phone-sized page.
async function installable(page: Page) {
    // Live updates use one held-open /events response, not repeated /state polling.
    const hits: string[] = [];
    const count = (request: BrowserRequest) => hits.push(new URL(request.url()).pathname);
    page.on('request', count);
    await page.waitForTimeout(2000);
    page.off('request', count);
    assert.equal(hits.filter((p) => p === '/state').length, 0, hits.join());
    assert.ok(hits.filter((p) => p === '/events').length <= 1, hits.join());

    assert.equal(await page.getAttribute('link[rel=manifest]', 'href'), '/manifest.webmanifest');
    const registered = await page.evaluate(() =>
        Promise.race([
            navigator.serviceWorker?.ready.then(() => true),
            new Promise((r) => setTimeout(() => r(false), 8000)),
        ]),
    );
    if (registered) {
        await page.reload();
        await page.waitForSelector('[data-action="v_lights"]:enabled');
        const cached = await page.evaluate(async () => {
            const paths = [];
            for (const name of await caches.keys())
                for (const request of await (await caches.open(name)).keys()) paths.push(new URL(request.url).pathname);
            return paths;
        });
        assert.ok(cached.includes('/deck.css') && cached.includes('/mfd.css') && cached.includes('/'), cached.join());
        for (const secret of ['/state', '/layout', '/action', '/pair', '/remember', '/forget'])
            assert.ok(!cached.includes(secret), `${secret} must never be cached`);
        // Offline: the shell loads from cache, the header says so and every action stays disabled.
        await page.context().setOffline(true);
        await page.reload();
        await page.waitForFunction(() => document.querySelector('header .tag')?.textContent === 'No network');
        assert.equal(await page.isDisabled('[data-action="v_lights"]'), true);
        await page.context().setOffline(false);
        await page.waitForSelector('[data-action="v_lights"]:enabled', { timeout: 10000 });
    } else {
        // Browsers refuse workers for certificates they do not trust. Set DELVIONICS_REQUIRE_SW=1 to make this fatal.
        if (process.env.DELVIONICS_REQUIRE_SW === '1') throw new Error('Service worker did not register.');
        console.warn('Service worker did not register in this browser. Skipping offline checks.');
    }

    await page.click('#settings');
    await page.check('#keepAwake');
    await page.waitForFunction(
        () =>
            (document.getElementById('wakeStatus')?.textContent?.length || 0) > 0 &&
            window.delvionicsApp.wakeState !== 'off',
    );
    assert.equal(await page.evaluate(() => localStorage.getItem('delvionics.keepAwake')), '1');
    const state = await page.evaluate(() => window.delvionicsApp.wakeState);
    assert.ok(['active', 'denied', 'error', 'unsupported'].includes(state), state);
    await page.keyboard.press('Escape');
    await page.reload();
    await page.waitForSelector('[data-action="v_lights"]:enabled');
    await page.click('#settings');
    assert.equal(await page.isChecked('#keepAwake'), true);
    await page.uncheck('#keepAwake');
    assert.equal(await page.evaluate(() => localStorage.getItem('delvionics.keepAwake')), '0');
    assert.ok((await page.textContent('#installStatus'))!.length > 0);
    await page.keyboard.press('Escape');
    await customTab(page);
}

// An accepted action shows no message. Wait for the request to finish, then check the status line stayed empty.
async function pressSilently(page: Page, selector: string) {
    // Let any earlier notice (such as "Button added") clear first.
    await page.waitForFunction(() => !document.querySelector('output')!.textContent, null, { timeout: 5000 });
    const done = page.waitForResponse((response) => new URL(response.url()).pathname === '/action');
    await page.click(selector);
    const response = await done;
    assert.equal((await response.json()).success, true);
    await page.waitForTimeout(100);
    assert.equal((await page.textContent('output'))!, '', 'accepted actions must not show a message');
}

// Custom tab: choose from the game's own list, keep labels as text, tap once, persist, then remove.
async function customTab(page: Page) {
    await page.locator('nav button').nth(5).click();
    assert.ok((await page.textContent('#customHint'))!.includes('No custom buttons'));
    await page.click('#customAdd');
    await page.fill('#customFilter', 'lights');
    assert.equal(await page.inputValue('#customAction'), 'v_lights');
    assert.equal(await page.inputValue('#customName'), 'Lights');
    await page.fill('#customName', '<img src=x onerror=alert(1)>');
    await page.selectOption('#customIcon', 'helmet');
    await page.click('#customSave');
    const tile = 'main .custom [data-action="v_lights"]';
    await page.waitForSelector(tile + ':enabled');
    assert.equal(await page.locator('main img').count(), 0, 'labels must never become markup');
    assert.ok((await page.textContent(tile))!.includes('<img src=x'));
    assert.equal(await page.evaluate(() => document.body.scrollWidth <= innerWidth), true);
    await pressSilently(page, tile);

    await page.reload();
    await page.waitForSelector('[data-action="v_lights"]:enabled');
    await page.locator('nav button').nth(5).click();
    await page.waitForSelector(tile + ':enabled');
    await page.click('#customEdit');
    assert.equal((await page.textContent('main .custom-list .custom-action'))!, 'v_lights');
    assert.equal(await page.locator('main .custom-list [data-action]').count(), 0, 'edit mode never sends actions');
    await page.click('main .custom-list [data-remove]');
    await page.click('#customDone');
    assert.equal(await page.locator('main .custom [data-action]').count(), 0);
    assert.equal(await page.evaluate(() => localStorage.getItem('delvionics.custom')), '[]');
    await page.locator('nav button').nth(0).click();
}

// Profile application and alert preferences survive a reload without triggering any game action.
async function flightTools(page: Page) {
    await page.click('#settings');
    await page.click('#diagnostics-refresh');
    await page.waitForFunction(() =>
        document.querySelector('#connection-diagnostics')!.textContent!.includes('1 actions available'),
    );
    await page.check('#alert-fuel');
    await page.fill('#threshold-fuel', '25');
    await page.locator('#alert-form button').click();
    await page.fill('#profile-name', '<b>Pilot dashboard</b>');
    await page.click('#profile-context');
    assert.equal(await page.inputValue('#profile-ship'), 'Test vessel');
    assert.equal(await page.inputValue('#profile-role'), 'Pilot');
    await page.locator('#profile-form button[type="submit"], #profile-form button:not([type])').click();
    assert.equal(await page.locator('#profile-list b').count(), 0);
    await page.click('#done');
    await page.waitForFunction(() =>
        document.querySelector('#telemetry-alerts')!.textContent!.includes('Hydrogen fuel 21%'),
    );
    await page.locator('#profile-suggestion').getByRole('button', { name: 'Switch profile', exact: true }).click();
    await page.waitForSelector('body.saved-layout');
    await page.click('#settings');
    assert.match((await page.textContent('#profile-list'))!, /\(applied\)/);
    await page.click('#done');
    await page.click('#layout-edit');
    assert.equal(await page.locator('#profile-suggestion button').count(), 0);
    await page.click('#ed-save');
    await page.waitForFunction(() => !window.deckLayouts.editing);
    await page.click('#settings');
    assert.doesNotMatch(
        (await page.textContent('#profile-list'))!,
        /\(applied\)/,
        'editor saves invalidate the applied profile',
    );
    await page.click('#done');
    await page.reload();
    await page.waitForSelector('.dw-action[title="v_lights"]:enabled');
    assert.match((await page.textContent('#telemetry-alerts'))!, /Hydrogen fuel 21%/);
    await page.click('#settings');
    assert.match((await page.textContent('#profile-list'))!, /<b>Pilot dashboard<\/b>/);
    await page.locator('#profile-list').getByRole('button', { name: 'Delete', exact: true }).click();
    await page.uncheck('#alert-fuel');
    await page.locator('#alert-form button').click();
    await page.click('#done');
    assert.equal((await page.textContent('#telemetry-alerts'))!, '');
}

// All changes remain in the draft until Save, including file imports.
async function layoutEditor(page: Page, width: number) {
    const post: string[] = [];
    page.on('request', (r) => {
        if (r.method() === 'POST') post.push(new URL(r.url()).pathname);
    });
    const shot = async (name: string) => {
        if (process.env.DELVIONICS_SHOTS)
            await page.screenshot({
                path: require('node:path').join(process.env.DELVIONICS_SHOTS, name + '-' + width + '.png'),
            });
    };
    await page.locator('nav button').first().click();
    await page.click('#layout-edit');
    await page.waitForSelector('.ed-grid [data-pos="0"]');
    await shot('layout-editor');
    assert.ok(await page.evaluate(() => document.body.scrollWidth <= innerWidth));
    const tile = (i: number) => page.locator('.ed-grid [data-pos="' + i + '"]');
    assert.match((await tile(0).textContent())!, /Speed/);
    await tile(0).dragTo(tile(2));
    assert.match((await tile(2).textContent())!, /Speed/);
    await page.click('#ed-undo');
    assert.match((await tile(0).textContent())!, /Speed/);
    await page.click('#ed-screens');
    await page.getByText('+ New screen', { exact: true }).click();
    await page.selectOption('dialog select', { label: 'Starter · Landing' });
    await page.fill('dialog input', 'Approach');
    await page.getByText('Create screen', { exact: true }).click();
    await page.click('#ed-add');
    await page.fill('#ed-search', 'v_lights');
    await page.locator('.ed-items button').first().click();
    await page.fill('#ed-label', 'Taxi lights');
    await page.getByText('2 wide', { exact: true }).click();
    assert.equal(await page.getByText('2 wide', { exact: true }).getAttribute('aria-pressed'), 'true');
    assert.equal(await page.getByText('2 wide', { exact: true }).evaluate((el) => el === document.activeElement), true);
    const fullHeight = await page.locator('.ed-picked').evaluate((el) => el.getBoundingClientRect().height);
    assert.ok(fullHeight >= 98 && fullHeight <= 140, 'full tile must retain its original height: ' + fullHeight);
    await page.getByRole('button', { name: 'Half', exact: true }).click();
    assert.equal(await page.getByRole('button', { name: 'Half', exact: true }).getAttribute('aria-pressed'), 'true');
    const halfHeight = await page.locator('.ed-picked').evaluate((el) => el.getBoundingClientRect().height);
    assert.ok(halfHeight <= fullHeight / 2 && halfHeight >= 44 && halfHeight <= 70);
    const swatches = page.locator('.ed-panel button[aria-label="Teal"]');
    assert.equal(await swatches.getAttribute('aria-pressed'), 'true');
    const icon = page.locator('.ed-picker button').first();
    assert.ok(
        await icon.evaluate((el) => el.getBoundingClientRect().width >= 44 && el.getBoundingClientRect().height >= 44),
    );
    if (width === 390) {
        assert.equal(await page.locator('.ed-panel').getAttribute('role'), 'dialog');
        assert.equal(await page.locator('header').evaluate((el) => (el as HTMLElement).inert), true);
        await page.locator('.ed-panel button').last().focus();
        await page.keyboard.press('Tab');
        assert.equal(
            await page
                .locator('.ed-panel button')
                .first()
                .evaluate((el) => el === document.activeElement),
            true,
        );
    }
    if (width === 390) await page.locator('.ed-mobile button').click();
    await page.click('#ed-screens');
    const download = page.waitForEvent('download');
    await page.click('#ed-export');
    const bytes = require('node:fs').readFileSync(await (await download).path());
    const layout = JSON.parse(bytes);
    assert.deepEqual(Object.keys(layout).sort(), ['pages', 'version']);
    assert.equal(layout.pages.at(-1).tiles.at(-1).label, 'Taxi lights');
    assert.equal(layout.pages.at(-1).tiles.at(-1).width, 2);
    assert.equal(layout.pages.at(-1).tiles.at(-1).height, 0.5);
    assert.equal(bytes.includes('PrivatePilot'), false);
    const load = (obj: unknown) =>
        page.setInputFiles('#ed-import', {
            name: 'test.json',
            mimeType: 'application/json',
            buffer: Buffer.from(JSON.stringify(obj)),
        });
    await load({ version: 1, pages: [] });
    await page.waitForFunction(() => (document.querySelector('dialog .ed-note')?.textContent?.length || 0) > 0);
    await load({ version: 1, pages: [{ name: 'Malformed', icon: 'star', tiles: [null] }] });
    await page.waitForFunction(() =>
        document.querySelector('dialog .ed-note')?.textContent?.includes('Unexpected fields in screen 1, tile 1.'),
    );
    assert.match((await page.locator('dialog .ed-note').textContent())!, /Choose a Delvionics layout file\./);
    layout.pages.at(-1).name = 'Docking';
    await load(layout);
    await page.locator('dialog button.primary').click();
    assert.equal(await page.locator('nav button').nth(6).textContent(), 'Docking');
    assert.deepEqual(post, []);
    await page.click('#ed-save');
    await page.waitForSelector('.dw-grid');
    await page.reload();
    await page.waitForSelector('.dw-grid');
    await page.locator('nav button').nth(6).click();
    await page.waitForSelector('.dw-grid .dw-action:enabled');
    const activeAction = page.locator('.dw-grid .dw-action.dw-on').first();
    assert.equal(
        await activeAction.evaluate((el) => getComputedStyle(el).getPropertyValue('--mfd-edge').trim()),
        await activeAction.evaluate((el) => getComputedStyle(el).getPropertyValue('--accent').trim()),
        'active saved-layout chamfers must use the selected tile accent',
    );
    assert.match((await page.locator('.dw-grid').textContent())!, /Taxi lights/);
    assert.equal(await page.locator('.dw-grid .dw-half').count(), 1);
    const savedHalfHeight = await page.locator('.dw-grid .dw-half').evaluate((el) => el.getBoundingClientRect().height);
    assert.ok(savedHalfHeight >= 44 && savedHalfHeight <= 70, 'saved half tile height: ' + savedHalfHeight);
    const savedFullHeight = await page
        .locator('.dw-grid .dw-tile:not(.dw-half):not(.dw-stats)')
        .first()
        .evaluate((el) => el.getBoundingClientRect().height);
    assert.ok(savedFullHeight >= 98 && savedFullHeight <= 140, 'saved full tile height: ' + savedFullHeight);
    await shot('layout-saved');
    // Simulate a phone home-indicator inset at both responsive widths.
    await page.evaluate(() => document.body.style.setProperty('--safe-bottom', '34px'));
    const bottomPadding = await page.locator('main').evaluate((el) => parseFloat(getComputedStyle(el).paddingBottom));
    assert.equal(bottomPadding, (width <= 740 ? 70 : 85) + 34);
    assert.equal(await page.locator('nav').evaluate((el) => parseFloat(getComputedStyle(el).paddingBottom)), 34);
    await page.evaluate(() => window.scrollTo(0, document.documentElement.scrollHeight));
    assert.ok(
        await page.evaluate(() => {
            const tiles = [...document.querySelectorAll('.dw-grid > *')];
            return (
                Math.max(...tiles.map((tile) => tile.getBoundingClientRect().bottom)) <=
                document.querySelector('nav')!.getBoundingClientRect().top
            );
        }),
        'last saved-layout tile must scroll clear of navigation with a safe-area inset',
    );
    await page.evaluate(() => document.body.style.removeProperty('--safe-bottom'));
    await page.click('#layout-edit');
    await page.click('#ed-cancel');
    assert.deepEqual(post, ['/layout']);
    assert.equal((await page.textContent('main h1'))!, 'Docking');
}

(async () => {
    // Test-only: the throwaway fixture certificate is untrusted. Chromium registers service workers only when certificate
    // errors are ignored at the browser level. Never use this flag for a real browser profile.
    const browser = await chromium.launch({ channel: 'msedge', args: ['--ignore-certificate-errors'] });
    try {
        for (const [width, height] of [
            [390, 844],
            [1280, 800],
        ]) {
            const page = await browser.newPage({ viewport: { width, height }, ignoreHTTPSErrors: true });
            const errors: string[] = [];
            page.setDefaultTimeout(4000);
            page.on('pageerror', (error) => errors.push(error.message));
            if (width === 390) {
                await page.goto(new URL(process.env.TEST_URL!).origin);
                await page.fill('#pair', process.env.TEST_PIN!);
                await page.uncheck('#remember');
                await page.click('dialog form button');
            } else {
                await page.goto(process.env.TEST_URL!);
            }
            await page.waitForSelector('[data-action="v_lights"]:enabled');
            if (width === 390) {
                // Temporary pairing includes a device-name input before the action search field.
                await page.click('#settings');
                assert.ok(await page.locator('#device input').inputValue());
                assert.ok((await page.locator('#actions option').count()) > 0);
                await page.fill('input[type=search]', 'not-an-action');
                assert.equal(await page.locator('#actions option').count(), 0);
                await page.fill('input[type=search]', 'lights');
                assert.equal(await page.inputValue('#actions'), 'v_lights');
                await page.locator('#device button').click();
                await page.waitForSelector('dialog', { state: 'hidden' });
            }
            const cookie = (await page.context().cookies()).find((c) => c.name === '__Host-MJCS.Delvionics');
            assert.ok(
                cookie &&
                    cookie.httpOnly &&
                    cookie.secure &&
                    cookie.sameSite === 'Strict' &&
                    cookie.expires > Date.now() / 1000,
            );
            await page.reload();
            await page.waitForSelector('[data-action="v_lights"]:enabled');
            assert.equal(new URL(page.url()).hash, '');
            await require('./accessibility.cjs')(page);
            assert.equal(await page.locator('header').getByRole('img', { name: 'Delvionics', exact: true }).count(), 1);
            assert.equal(await page.locator('.hud .strip').count(), 2);
            assert.equal(await page.locator('.hud canvas, .hud svg').count(), 0);
            assert.deepEqual(await page.locator('.hud small').allTextContents(), [
                'Speed',
                'Heading',
                'Altitude',
                'Radar alt',
                'Vertical spd',
                'Atmosphere',
            ]);
            assert.equal((await page.textContent('#speed'))!, '248 m/s');
            assert.equal((await page.textContent('#heading'))!, '330°');
            assert.equal((await page.textContent('#altitude'))!, (8014).toLocaleString() + ' m');
            await page.click('.hud');
            await page.waitForSelector('dialog[open] #detail-heading');
            await page.keyboard.press('Escape');
            assert.equal(await page.isDisabled('[data-action="v_vtol_toggle"]'), true);
            assert.ok(await page.evaluate(() => document.body.scrollWidth <= innerWidth));
            if (width === 390) await installable(page);
            await pressSilently(page, '[data-action="v_lights"]');
            await page.click('.meter');
            for (let i = 0; i < 5; i++) await page.locator('dialog select').selectOption({ index: i });
            await page.keyboard.press('Escape');
            for (let i = 1; i < 5; i++) {
                await page.locator('nav button').nth(i).click();
                assert.equal(await page.locator('main img').count(), 0);
            }
            assert.equal((await page.textContent('#pilot'))!, 'PrivatePilot');
            // Player tab: wallet, vitals with thresholds and surroundings, all as plain text.
            assert.equal((await page.textContent('nav button:nth-child(5)'))!.trim(), 'Player');
            assert.ok((await page.textContent('#uec'))!.replace(/[^0-9]/g, '') === '1234567');
            assert.equal((await page.textContent('#situation'))!, 'Seated • Pilot seat');
            assert.equal((await page.textContent('#jurisdiction'))!, '<b>Hurston</b>');
            assert.equal((await page.textContent('.meter[data-vital="0"] b'))!, 'LOW 22%');
            assert.equal((await page.textContent('.meter[data-vital="3"] b'))!, 'CRIT 10%');
            assert.equal((await page.textContent('#breathable'))!, 'Helmet needed');
            assert.ok(await page.locator('#breathable.alert').count());
            assert.equal((await page.textContent('#pressure'))!, '0 atm');
            assert.equal((await page.textContent('#intoxication'))!, 'Sober');
            assert.equal(await page.locator('main b b').count(), 0, 'game text must not become markup');
            // Systems tab power card: on/off per group, subsystem lamps and the fault summary.
            await page.locator('nav button').nth(1).click();
            assert.equal((await page.textContent('#powerEngines b'))!, 'On');
            assert.equal((await page.textContent('#powerWeapons b'))!, 'Off');
            assert.equal((await page.textContent('#powerSensors b'))!, '—');
            assert.ok(await page.locator('#powerEngines.on').count());
            assert.ok(await page.locator('#shieldsLamp.major').count());
            assert.ok(await page.locator('#weaponsLamp.off').count());
            assert.equal((await page.textContent('#radarLamp'))!, 'RADR ?');
            assert.equal((await page.textContent('#powerHint'))!, 'Faults: SHLD major');
            assert.ok(await page.evaluate(() => document.body.scrollWidth <= innerWidth));
            await page.click('#settings');
            await page.fill('input[type=search]', 'lights');
            assert.equal(await page.inputValue('#actions'), 'v_lights');
            await page.click('#done');
            await flightTools(page);
            await layoutEditor(page, width);
            await page.click('#settings');
            await page.click('#forget');
            await page.waitForSelector('dialog', { state: 'hidden' });
            await page.reload();
            await page.waitForSelector('#pair');
            assert.ok(!(await page.textContent('main'))!.includes('PrivatePilot'));
            assert.deepEqual(errors, []);
            await page.close();
        }
    } finally {
        await browser.close();
    }
})().catch((error) => {
    console.error(error);
    process.exitCode = 1;
});
