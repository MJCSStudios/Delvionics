'use strict';
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');

module.exports = (test, web) => {
  function harness(saved = {}, blocked = false) {
    const elements = new Map();
    class Element {
      constructor() { this.textContent = ''; this.children = []; this.dataset = {}; this.hidden = false; this.selectors = new Map(); }
      replaceChildren(...children) { this.children = children; }
      append(...children) { this.children.push(...children); }
      add(child) { this.children.push(child); }
      querySelector(selector) {
        if (!this.selectors.has(selector)) this.selectors.set(selector, new Element());
        return this.selectors.get(selector);
      }
    }
    for (const id of ['telemetry-alerts', 'profile-suggestion', 'flight-notices']) elements.set(id, new Element());
    const applied = [], events = {}, messages = [];
    const window = {addEventListener() {}, toast: message => messages.push(message),
      deckLayouts: {editing: false, applyProfile: async layout => applied.push(layout)}};
    const context = vm.createContext({window, console, Date, Option: class {},
      navigator: {onLine: true}, localStorage: {
        getItem() { if (blocked) throw Error('blocked'); return JSON.stringify(saved); },
        setItem() { if (blocked) throw Error('blocked'); }
      }, document: {hidden: false, getElementById: id => elements.get(id),
        createElement: () => new Element(), addEventListener: (key, fn) => { events[key] = fn; }}
    });
    vm.runInContext(fs.readFileSync(path.join(web, 'flight-tools.js'), 'utf8'), context);
    return {tools: window.deckFlightTools, elements, applied, window, events, messages, container: new Element()};
  }

  test('alerts honor thresholds, hysteresis, missing telemetry and disconnect', () => {
    const h = harness({rules: {fuel: {enabled: true, threshold: 20}, oxygen: {enabled: false, threshold: 50}}});
    const banner = h.elements.get('telemetry-alerts');
    h.tools.update({connected: true, fuel: 20, oxygen: 1});
    assert.match(banner.textContent, /Hydrogen fuel 20%/);
    assert.doesNotMatch(banner.textContent, /Oxygen/);
    h.tools.update({connected: true, fuel: 22});
    assert.match(banner.textContent, /22%/, 'small recovery does not chatter');
    h.tools.update({connected: true, fuel: 24});
    assert.equal(banner.textContent, '');
    h.tools.update({connected: true, fuel: 0});
    assert.match(banner.textContent, /0%/, 'zero is a real reading');
    h.tools.update({connected: true, fuel: null});
    assert.equal(banner.textContent, '');
    h.tools.update({connected: true, fuel: 10});
    h.tools.update({connected: false, fuel: 10});
    assert.equal(banner.textContent, '');
    assert.equal(h.elements.get('flight-notices').hidden, true);
  });

  test('invalid preferences and unavailable browser storage never prevent live updates', () => {
    for (const saved of [null, {rules: {fuel: {enabled: true, threshold: -10}}}]) {
      const h = harness(saved);
      h.tools.update({connected: true, fuel: 0});
      assert.equal(h.elements.get('telemetry-alerts').textContent, '');
    }
    const h = harness({}, true);
    h.tools.update({connected: true, fuel: 0});
    assert.equal(h.elements.get('telemetry-alerts').textContent, '');
  });

  test('ship and role matching suggests the most specific profile and requires an explicit switch', async () => {
    const layout = {version: 1, pages: []};
    const h = harness({profiles: [
      {id: 'pilot', name: 'Any pilot', ship: '', role: 'Pilot', layout},
      {id: 'ship', name: '<b>My ship</b>', ship: 'Test vessel', role: 'Pilot', layout}
    ]});
    h.tools.update({connected: true, ship: 'TEST VESSEL', crewRole: 'Pilot', locomotion: 'Seated'});
    const host = h.elements.get('profile-suggestion');
    assert.equal(host.dataset.profile, 'ship');
    assert.match(host.children[0].textContent, /<b>My ship<\/b>/, 'labels remain text');
    assert.equal(h.applied.length, 0, 'telemetry never switches a layout automatically');
    await host.children[1].onclick();
    assert.equal(h.applied.length, 1);
    assert.equal(host.dataset.profile, '');
  });

  test('dismissals last for the current context and on-foot rules use locomotion', () => {
    const h = harness({profiles: [{id: 'foot', name: 'Walking', ship: '', role: 'On foot', layout: {}}]});
    const host = h.elements.get('profile-suggestion');
    h.tools.update({connected: true, locomotion: 'On foot'});
    assert.equal(host.dataset.profile, 'foot');
    host.children[2].onclick();
    h.tools.update({connected: true, locomotion: 'On foot'});
    assert.equal(host.dataset.profile, '');
    h.tools.update({connected: true, locomotion: 'EVA'});
    h.tools.update({connected: true, locomotion: 'On foot'});
    assert.equal(host.dataset.profile, 'foot');
    h.tools.update({connected: false});
    assert.equal(host.dataset.profile, '');
  });

  test('failed and concurrent profile switches keep the suggestion available', async () => {
    const h = harness({profiles: [{id: 'p', name: 'Pilot', ship: '', role: 'Pilot', layout: {}}]});
    let fail;
    h.window.deckLayouts.applyProfile = () => new Promise((resolve, reject) => { fail = reject; });
    h.tools.update({connected: true, crewRole: 'Pilot'});
    const host = h.elements.get('profile-suggestion');
    const pending = host.children[1].onclick();
    await host.children[1].onclick();
    fail(Error('Another tab changed the layout'));
    await pending;
    assert.equal(host.dataset.profile, 'p');
    assert.match(h.messages[0], /Another tab/);
  });

  test('external layout changes clear the applied profile and restore its suggestion', async () => {
    const h = harness({profiles: [{id: 'p', name: 'Pilot', ship: '', role: 'Pilot', layout: {}}]});
    h.tools.update({connected: true, crewRole: 'Pilot'});
    const host = h.elements.get('profile-suggestion');
    await host.children[1].onclick();
    assert.equal(host.dataset.profile, '');
    h.tools.layoutChanged();
    assert.equal(host.dataset.profile, 'p');
    h.window.deckLayouts.editing = true;
    h.tools.refresh();
    assert.equal(host.dataset.profile, '');
    h.window.deckLayouts.editing = false;
    h.tools.refresh();
    assert.equal(host.dataset.profile, 'p');
  });

  test('session mute suppresses the optional sound preview without changing the preference', async () => {
    const h = harness();
    let beeps = 0;
    h.window.AudioContext = class {
      state = 'running'; currentTime = 0;
      async resume() {}
      createOscillator() { beeps++; return {frequency: {}, connect: () => ({connect() {}}), start() {}, stop() {}}; }
      createGain() { return {gain: {setValueAtTime() {}, exponentialRampToValueAtTime() {}}}; }
    };
    h.tools.settings(h.container);
    const mute = h.container.querySelector('#alert-mute');
    mute.checked = true;
    mute.onchange();
    const sound = h.container.querySelector('#alert-sound');
    sound.checked = true;
    await sound.onchange();
    assert.equal(beeps, 0, 'enabling optional sound must respect session mute');
    assert.equal(sound.checked, true, 'sound preference stays enabled');
    mute.checked = false;
    mute.onchange();
    await sound.onchange();
    assert.equal(beeps, 1, 'unmuted preview still works');
  });

  test('late diagnostics cannot restore status invalidated by telemetry or transport changes', async () => {
    for (const change of ['telemetry', 'transport']) {
      const h = harness();
      let complete;
      h.window.deckConnection = {diagnostics: () => new Promise(resolve => { complete = resolve; })};
      h.tools.update({connected: true});
      h.tools.connection('live');
      h.tools.settings(h.container);
      if (change === 'telemetry') h.tools.update({connected: false});
      else { h.tools.connection('reconnecting'); h.tools.connection('live'); }
      complete({telemetry: 'connected', availableActions: 99});
      await new Promise(resolve => setImmediate(resolve));
      const text = h.container.querySelector('#connection-diagnostics').textContent;
      assert.doesNotMatch(text, /99 actions/, 'discard the old action count');
      if (change === 'telemetry') assert.doesNotMatch(text, /Game telemetry connected\./);
      // A fresh check from the current epoch is still allowed.
      h.window.deckConnection.diagnostics = async () => ({telemetry: 'waiting', availableActions: 0});
      await h.container.querySelector('#diagnostics-refresh').onclick();
      assert.match(h.container.querySelector('#connection-diagnostics').textContent, /Waiting for game telemetry/);
    }
  });
};
