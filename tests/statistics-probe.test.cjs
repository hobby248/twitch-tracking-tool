const { test } = require('node:test');
const assert = require('node:assert/strict');
const vm = require('node:vm');
const fs = require('node:fs');
const path = require('node:path');
const script = fs.readFileSync(path.join(__dirname, '..', 'statistics-probe.js'), 'utf8');
function fixture() {
  const video = { paused: false, ended: false, readyState: 4, duration: Infinity, currentTime: 0 };
  const balance = { textContent: '1,234' };
  const clock = { now: 0 };
  const window = {};
  const ctx = vm.createContext({ window, performance: { now: () => clock.now },
    document: { cookie: 'login=viewer', querySelector: selector => selector === 'video' ? video : balance } });
  return { video, balance, clock, window, read: () => vm.runInContext(script, ctx) };
}
test('live advancing video counts sampled time; first sample and paused video do not', () => {
  const f = fixture();
  assert.equal(f.read().seconds, 0);
  f.clock.now = 5000; f.video.currentTime = 5;
  assert.equal(f.read().seconds, 5);
  f.video.paused = true; f.clock.now = 10000; f.video.currentTime = 6;
  assert.equal(f.read().seconds, 0);
});
test('stalls, seeking, sleep and VOD do not count', () => {
  const f = fixture(); f.read();
  f.clock.now = 5000;
  assert.equal(f.read().seconds, 0);
  f.clock.now = 10000; f.video.currentTime = 80;
  assert.equal(f.read().seconds, 0);
  f.clock.now = 100000; f.video.currentTime = 170;
  assert.equal(f.read().seconds, 0);
  f.video.duration = 3600; f.clock.now += 5000; f.video.currentTime += 5;
  assert.equal(f.read().seconds, 0);
});
test('probe identifies account but no longer reports points', () => {
  const f = fixture();
  assert.equal(f.read().account, 'viewer');
  assert.equal('balance' in f.read(), false);
});
