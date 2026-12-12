((limit, reduceQuality, animate = true) => {
  if (location.hostname !== "www.twitch.tv" && location.hostname !== "twitch.tv") return;
  const root = document.documentElement;
  const animationKey = "data-twitchpin-static-emotes";
  if ((root.getAttribute(animationKey) === "1") !== !animate) {
    if (animate) root.removeAttribute(animationKey);
    else root.setAttribute(animationKey, "1");
    document.dispatchEvent(new Event("twitchpin-emote-mode"));
  }
  const key = "data-twitchpin-chat-limit";
  if (root.getAttribute(key) !== (limit ? String(limit) : null)) {
    if (limit) root.setAttribute(key, String(limit));
    else root.removeAttribute(key);
    document.dispatchEvent(new Event("twitchpin-chat-limit"));
  }

  // Twitch may replace the video or its React owner during playback.
  const video = document.querySelector(".video-player video, [data-a-target='video-player'] video, video");
  if (!video) return;
  let node, player;
  for (let el = video; el && !node; el = el.parentElement) {
    const fiber = Object.keys(el).find(k => k.startsWith("__reactFiber$"));
    if (fiber) node = el[fiber];
  }
  for (let depth = 0; node && depth < 80; depth++, node = node.return) {
    const candidate = node.memoizedProps?.mediaPlayerInstance ?? node.stateNode?.props?.mediaPlayerInstance ?? node.stateNode?.mediaPlayerInstance ?? node.stateNode?.player?.mediaPlayerInstance;
    if (typeof candidate?.getQualities === "function" && typeof candidate.setQuality === "function") {
      player = candidate;
      break;
    }
  }
  if (!player || !player.getQuality || !player.isAutoQualityMode || !player.setAutoQualityMode) return;
  const saved = window.__twitchPinQuality ??= new WeakMap();
  const previous = saved.get(player);
  const qualities = player.getQualities();
  if (!Array.isArray(qualities) || !qualities.length) return;
  if (!reduceQuality) {
    if (!previous) return;
    const original = qualities.find(q => q.group === previous.group);
    if (previous.auto || !original) player.setAutoQualityMode(true);
    else player.setQuality(original);
    saved.delete(player);
    return;
  }
  const current = player.getQuality();
  const auto = player.isAutoQualityMode();
  if (!current?.group || typeof auto !== "boolean") return;
  const height = q => Number(q.height) || Number(/^(\d+)p/.exec(q.group)?.[1]);
  const target = qualities.filter(q => height(q) > 0 && height(q) <= 160)
    .sort((a,b) => height(b) - height(a))[0];
  if (!target || (!auto && height(current) <= height(target))) return;
  if (!previous) saved.set(player, {auto, group: current.group});
  player.setQuality(target);
})
