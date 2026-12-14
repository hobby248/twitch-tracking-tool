(() => {
  const video = document.querySelector('[data-a-target="video-player"] video, .video-player video, video');
  const previous = window.__tpHealth;
  const position = video?.currentTime;
  const playing = Boolean(video && !video.paused && !video.ended && video.readyState >= 3 &&
    previous?.video === video && position > previous.position);
  window.__tpHealth = { video, position };
  const has = selector => Boolean(document.querySelector(selector));
  const loggedOut = has('[data-a-target="login-button"]');
  const signedIn = !loggedOut && has('[data-a-target="user-menu-toggle"]');
  const balance = signedIn && document.querySelector(
    '[data-test-selector="balance-string"], [data-test-selector="community-points-summary"] .tw-animated-number'
  );
  const text = balance?.textContent?.trim() || '';
  const retry = document.querySelector('[data-a-target="player-overlay-content-retry-button"]');
  const offline = navigator.onLine === false;
  const blocked = has('[data-a-target="content-classification-gate-overlay"], [data-a-target="player-overlay-mature-accept"], [data-a-target="player-overlay-offline-channel"]');
  let state = 'waiting';
  if (offline) state = 'offline';
  else if (blocked) state = 'blocked';
  else if (playing) state = 'playing';
  else if (retry) state = 'error';
  else if (video?.paused) state = 'paused';
  return {
    state, auth: loggedOut ? 'out' : signedIn ? 'in' : 'unknown',
    points: /^[0-9][0-9.,\s]*(?:[kKmMbB萬億千])?$/.test(text) && text.length <= 20 ? text : ''
  };
})()
