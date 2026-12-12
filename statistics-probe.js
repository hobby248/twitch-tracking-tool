(() => {
  const video = document.querySelector('video');
  const now = performance.now();
  const previous = window.__twitchWatchSample;
  const playing = Boolean(video && !video.paused && !video.ended && video.readyState >= 3 && video.duration === Infinity);
  const current = { video, now, position: video?.currentTime || 0, playing };
  window.__twitchWatchSample = current;
  let seconds = 0;
  if (previous && previous.video === video && previous.playing && playing) {
    const elapsed = (now - previous.now) / 1000;
    const advanced = current.position - previous.position;
    if (elapsed > 0 && elapsed <= 10 && advanced > 0 && advanced <= elapsed * 1.5 + 0.5) {
      seconds = Math.min(elapsed, advanced);
    }
  }
  const cookie = document.cookie.match(/(?:^|;\s*)login=([^;]+)/);
  let account = '';
  try { account = cookie ? decodeURIComponent(cookie[1]).toLowerCase() : ''; } catch {}
  return { seconds, account };
})()
