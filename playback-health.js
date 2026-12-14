(() => {
  const video = document.querySelector('[data-a-target="video-player"] video, .video-player video, video');
  const previous = window.__tpHealth;
  const position = video?.currentTime;
  const playing = Boolean(video && !video.paused && !video.ended && video.readyState >= 3 &&
    previous?.video === video && position > previous.position);
  const health = window.__tpHealth ??= {};
  if (!health.listening && document.addEventListener) {
    health.listening = true;
    const input = event => {
      if (!event.isTrusted || event.target?.closest?.('input, textarea, [contenteditable=true]')) return;
      if (event.type === 'keydown' ? ['Space','KeyK','MediaPlayPause'].includes(event.code)
          : event.target?.closest?.('video, [data-a-target="player-play-pause-button"], [data-a-target="player-overlay-click-handler"]')) {
        health.inputAt = performance.now();
      }
    };
    document.addEventListener('pointerdown', input, true);
    document.addEventListener('keydown', input, true);
    document.addEventListener('pause', event => {
      if (event.target === health.video && performance.now() - health.inputAt < 1200) health.manual = true;
    }, true);
    document.addEventListener('play', event => {
      if (event.target === health.video) health.manual = false;
    }, true);
  }
  if (video !== health.video || !video?.paused) health.manual = false;
  health.video = video;
  health.position = position;
  const has = selector => Boolean(document.querySelector(selector));
  const loggedOut = has('[data-a-target="login-button"]');
  const signedIn = !loggedOut && has('[data-a-target="user-menu-toggle"]');
  const balance = signedIn && document.querySelector(
    '[data-test-selector="balance-string"], [data-test-selector="community-points-summary"] .tw-animated-number'
  );
  const text = balance?.textContent?.trim() || '';
  const retry = document.querySelector('[data-a-target="player-overlay-content-retry-button"]');
  const offline = navigator.onLine === false;
  const blocked = has('[data-a-target="content-classification-gate-overlay"], [data-a-target="player-overlay-mature-accept"]');
  let state = 'waiting';
  if (offline) state = 'offline';
  else if (blocked) state = 'blocked';
  else if (has('[data-a-target="player-overlay-offline-channel"]')) state = 'ended';
  else if (has('[data-a-target="video-ad-label"], [data-a-target="ad-countdown"]')) state = 'ad';
  else if (health.manual) state = 'manual';
  else if (playing) state = 'playing';
  else if (retry) state = 'error';
  else if (video?.paused) state = 'paused';
  else if (video && video.readyState < 3) state = 'buffering';
  return {
    state, auth: loggedOut ? 'out' : signedIn ? 'in' : 'unknown',
    points: /^[0-9][0-9.,\s]*(?:[kKmMbB萬億千])?$/.test(text) && text.length <= 20 ? text : ''
  };
})()
