import type { Page } from 'playwright-core';
('use strict');
import assert = require('node:assert/strict');

// Real DOM, keyboard and media checks against the isolated synthetic game fixture.
export = async function accessibility(page: Page) {
    const settings = page.locator('#settings');
    await settings.focus();
    await page.keyboard.press('Enter');
    await page.getByRole('dialog', { name: 'PC connection', exact: true }).waitFor();
    await page.keyboard.press('Escape');
    assert.equal(await settings.evaluate((el) => el === document.activeElement), true);

    const instruments = page.getByRole('button', { name: 'Flight instruments', exact: true });
    await instruments.focus();
    await page.keyboard.press('Enter');
    assert.ok(await page.locator('dialog').getAttribute('aria-labelledby'));
    await page.keyboard.press('Escape');
    assert.equal(await instruments.evaluate((el) => el === document.activeElement), true);

    assert.equal(await page.locator('[data-action="v_lights"]').getAttribute('aria-pressed'), 'true');
    assert.equal(await page.locator('[data-action="v_invoke_ping"]').getAttribute('aria-pressed'), null);
    await page.locator('nav button').nth(1).focus();
    await page.keyboard.press('Enter');
    assert.equal(
        await page
            .locator('nav button')
            .nth(1)
            .evaluate((el) => el === document.activeElement),
        true,
    );
    await page.locator('nav button').first().focus();
    await page.keyboard.press('Enter');

    await page.waitForTimeout(250);
    const before = await page.locator('#accessibility-status').textContent();
    await page.waitForTimeout(500);
    assert.equal(
        await page.locator('#accessibility-status').textContent(),
        before,
        'steady telemetry must not repeat announcements',
    );
    await page.evaluate(() => window.deckAccessibility.connection('No network'));
    await page.waitForFunction(() =>
        document.getElementById('accessibility-status')!.textContent!.includes('No network'),
    );
    await page.evaluate(() => window.deckAccessibility.connection('Live'));

    await page.emulateMedia({ forcedColors: 'active', reducedMotion: 'reduce' });
    assert.equal(await settings.evaluate((el) => getComputedStyle(el).transitionDuration), '0s');
    await settings.focus();
    assert.ok(await settings.evaluate((el) => getComputedStyle(el).outlineStyle !== 'none'));
    const activeLegend = page.locator('nav .active span');
    assert.notEqual(
        await activeLegend.evaluate((el) => getComputedStyle(el).color),
        await activeLegend.evaluate((el) => getComputedStyle(el).backgroundColor),
        'active MFD page legends must remain readable in forced colors',
    );
    await page.emulateMedia({ forcedColors: 'none', reducedMotion: 'no-preference' });
    const original = page.viewportSize()!;
    await page.setViewportSize({ width: 320, height: 844 });
    await page.evaluate(() => {
        document.documentElement.style.fontSize = '200%';
    });
    assert.ok(
        await page.evaluate(() => document.body.scrollWidth <= innerWidth),
        'large text must not introduce horizontal page scrolling',
    );
    await page.evaluate(() => {
        document.documentElement.style.fontSize = '';
    });
    await page.setViewportSize(original);
};
