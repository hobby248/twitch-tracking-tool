const test = require('node:test');
const assert = require('node:assert/strict');
const vm = require('node:vm');
const fs = require('node:fs');
const probe = fs.readFileSync(require.resolve('../playback-health.js'), 'utf8');
const stats = fs.readFileSync(require.resolve('../statistics-probe.js'), 'utf8');

function setup() {
  const video = { currentTime: 1, duration: Infinity, readyState: 4 };
  const nodes = new Map();
  const navigator = { onLine: true };
  const document = { cookie: '', querySelector(selector) {
    if (selector.includes('video')) return video;
    for (const [key, value] of nodes) if (selector.includes(key)) return value;
    return null;
  }};
  const ctx = vm.createContext({navigator, window:{}, document, performance:{now:()=>5000}});
  return {video, nodes, navigator, read:(enabled=true) =>
    vm.runInContext('({health:' + probe + ',stats:' + (enabled ? stats : 'null') + '})', ctx)};
}
test('paused, stalled, offline, gated and advancing playback are distinct', () => {
  const {video,nodes,navigator,read} = setup();
  assert.equal(read().health.state,'waiting');
  video.currentTime++;
  assert.equal(read().health.state,'playing');
  assert.equal(read().health.state,'waiting');
  video.paused=true;
  assert.equal(read().health.state,'paused');
  nodes.set('retry-button',{});
  assert.equal(read().health.state,'error');
  nodes.set('mature-accept',{});
  assert.equal(read().health.state,'blocked');
  navigator.onLine=false;
  assert.equal(read().health.state,'offline');
});
test('health is independent of history and hides missing or untrusted point values', () => {
  const {nodes,read} = setup();
  nodes.set('balance-string',{textContent:'1,244'});
  assert.equal(read().health.points,'');
  nodes.set('user-menu-toggle',{});
  assert.equal(read(false).stats,null);
  assert.equal(read(false).health.points,'1,244');
  nodes.set('balance-string',{textContent:'<script>'});
  assert.equal(read().health.points,'');
  nodes.set('balance-string',{textContent:'0'});
  assert.equal(read().health.points,'0');
  nodes.set('login-button',{});
  assert.equal(read().health.auth,'out');
  assert.equal(read().health.points,'');
});
