const { test } = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const vm = require('node:vm');
const path = require('node:path');

function setup() {
  const storage = new Map();
  function element() {
    return {
      dataset: {}, children: [], replacements: 0,
      append(...children) { this.children.push(...children); },
      replaceChildren() { this.children = []; this.replacements++; },
      setAttribute() {},
    };
  }
  const context = vm.createContext({
    localStorage: {
      getItem: (key) => storage.get(key) ?? null,
      setItem: (key, value) => storage.set(key, String(value)),
      removeItem: (key) => storage.delete(key),
    },
    document: { querySelector: element, createElement: element },
    window: { location: {} }, console, URLSearchParams,
    location: { origin: 'http://localhost:5173' },
    crypto: require('node:crypto').webcrypto,
  });
  const source = fs.readFileSync(path.join(__dirname, '..', 'app.js'), 'utf8');
  vm.runInContext(source.replace('bindEvents();\nboot();', '').replace('bindEvents();\r\nboot();', ''), context);
  return (code) => vm.runInContext(code, context);
}

test('health display matches the viewer profile and never carries over old balances', () => {
  const run = setup();
  run(`state.accountProfiles.push({id:'second',name:'Extra'});
    window.chrome = {webview:{postMessage: m => window.sent = m}};
    postViewerChannels([{login:'demo',profile_id:'second'}]);
    const entry = healthRows.get('demo');
    const sample = {type:'viewer-health',login:'demo',profileId:'second',state:'playing',auth:'in',points:'1,200',reloads:0};
    handleHostMessage({data:sample});`);
  assert.equal(run("entry.status.textContent"),"播放中");
  assert.match(run("entry.detail.textContent"),/1,200/);
  run("handleHostMessage({data:{...sample,state:'error',action:'rebuild',reloads:3,rebuilds:1}})");
  assert.equal(run("entry.status.textContent"),"重建中");
  assert.match(run("entry.detail.textContent"),/重載 2 次 · 重建 1 次/);
  run("handleHostMessage({data:{...sample,state:'paused',action:'queued'}})");
  assert.equal(run("entry.status.textContent"),"等待修復");
  run("entry.row.children[4].onclick()");
  assert.equal(run("window.sent.type"),"reload-viewer");
  assert.equal(run("window.sent.profileId"),"second");
  run("handleHostMessage({data:{...sample,auth:'out'}})");
  assert.doesNotMatch(run("entry.detail.textContent"),/1,200/);
  assert.equal(run("entry.signIn.hidden"),false);
  run("postViewerChannels([{login:'demo'}]);handleHostMessage({data:sample})");
  assert.equal(run("healthRows.get('demo').status.textContent"),"連線中");
  run("postViewerChannels([])");
  assert.equal(run("healthRows.size"),0);
});

test('7TV action preserves a legacy account profile', () => {
  const run = setup();
  run(`state.accountProfiles.push({id:'second',name:'Second account'});
    window.chrome = {webview:{postMessage: m => window.sent = m}};
    postAccountProfileAction('7tv', 'second');`);
  assert.equal(run('window.sent.action'), '7tv');
  assert.equal(run('window.sent.profileId'), 'second');
  assert.equal(run('window.sent.profileName'), 'Second account');
});

test('profile management is removed but website login remains available', () => {
  const html = fs.readFileSync(path.join(__dirname, '..', 'index.html'), 'utf8');
  const source = fs.readFileSync(path.join(__dirname, '..', 'app.js'), 'utf8');
  assert.doesNotMatch(html, /profiles-title|activeProfileSelect|profileForm|profileStatusList/);
  assert.match(html, /id="openTwitchLoginButton"/);
  assert.doesNotMatch(source, /data-profile-select|profileSelect|renderAccountProfiles|requestAllProfileStatuses/);
  const run = setup();
  run(`state.accountProfiles.push({id:'legacy',name:'Existing account'});
    state.activeProfileId = 'legacy';
    state.trackedChannels = [{login:'sample',profile_id:'legacy'}];
    state.twitchToken = 'keep-token';
    saveAccountProfiles(); saveTrackedChannels();
    ensureValidActiveProfile(); renderTrackedList();
    window.chrome = {webview:{postMessage: m => window.sent = m}};
    postAccountProfileAction('login', state.activeProfileId);`);
  assert.equal(run('window.sent.action'), 'login');
  assert.equal(run('window.sent.profileId'), 'legacy');
  assert.equal(run('getChannelProfileId(state.trackedChannels[0])'), 'legacy');
  assert.equal(run('state.twitchToken'), 'keep-token');
  assert.equal(run('JSON.parse(localStorage.getItem(STORAGE.trackedChannels))[0].profile_id'), 'legacy');
  const exported = JSON.parse(run('JSON.stringify(buildSettingsExport())'));
  assert.equal(exported.activeProfileId, 'legacy');
  assert.equal(exported.trackedChannels[0].profile_id, 'legacy');
  assert.equal(exported.accountProfiles[1].id, 'legacy');
});

test('retired sidebar and account styles are removed without deleting shared tracking styles', () => {
  const source = fs.readFileSync(path.join(__dirname, '..', 'app.js'), 'utf8');
  const css = fs.readFileSync(path.join(__dirname, '..', 'styles.css'), 'utf8');
  assert.doesNotMatch(source, /sidebarHidden|SidebarVisibility|setSidebarHidden|hideSidebarButton|showSidebarButton/);
  assert.doesNotMatch(css, /sidebar-hidden|sidebar-toggle|sidebar-restore|profile-status|user-box|text-button/);
  assert.match(css, /\.tracked-row img\s*\{\s*border-radius: 50%/);
  assert.match(css, /\.tracked-row strong,\s*\.tracked-row span\s*\{/);
});

test('status badges keep their labels and colors without retired overlay fields', () => {
  const run = setup();
  for (const [status, label, badge] of [
    ['online', '直播中', 'badge-online'], ['offline', '離線', 'badge-offline'],
    ['missing', '查無', 'badge-error'], ['error', '錯誤', 'badge-error'],
    ['unknown', '原站', 'badge-muted'], ['unexpected', '原站', 'badge-muted']
  ]) {
    run(`state.channelStates.set('sample', '${status}');`);
    assert.deepEqual(JSON.parse(run(`JSON.stringify(getStatusInfo('sample'))`)), {shortLabel: label, badgeClass: badge});
  }
});

test('old sidebar settings are ignored while profile, token and history remain intact', () => {
  const run = setup();
  run(`render = () => {}; refreshChannelInfo = () => {}; toast = () => {};
    localStorage.setItem('twitchPin.sidebarHidden', 'true');
    state.twitchToken = 'keep-token';
    state.watchStatistics = [{profileId:'legacy',channel:'sample',totalSeconds:123}];
    applyImportedSettings({sidebarHidden:true, activeProfileId:'legacy',
      accountProfiles:[{id:'legacy',name:'Existing account'}],
      trackedChannels:[{login:'sample',profile_id:'legacy'}]});`);
  assert.equal(run('state.activeProfileId'), 'legacy');
  assert.equal(run('getChannelProfileId(state.trackedChannels[0])'), 'legacy');
  assert.equal(run('state.twitchToken'), 'keep-token');
  assert.equal(run('state.watchStatistics[0].totalSeconds'), 123);
  assert.equal(run("localStorage.getItem('twitchPin.sidebarHidden')"), 'true');
  assert.equal(run("Object.hasOwn(buildSettingsExport(), 'sidebarHidden')"), false);
  assert.equal(run('buildSettingsExport().trackedChannels[0].profile_id'), 'legacy');
});

test('close preference follows native settings and falls back to asking', () => {
  const run = setup();
  for (const value of ['tray', 'exit', 'ask']) {
    run(`handleHostMessage({data: {type: 'close-behavior', value: '${value}'}});`);
    assert.equal(run('refs.closeBehaviorSelect.value'), value);
  }
  run(`handleHostMessage({data: {type: 'close-behavior', value: 'invalid'}});`);
  assert.equal(run('refs.closeBehaviorSelect.value'), 'ask');
});

test('normal mode retains more than nine channels; resource mode respects priority and offline status', () => {
  const run = setup();
  run(`state.trackedChannels = Array.from({length: 12}, (_, i) => ({login: 'channel' + i}));`);
  run(`state.twitchToken = 'test'; state.metadataReady = true;
    state.trackedChannels.forEach(c => state.channelStates.set(c.login, 'online'));`);
  assert.equal(run('getVisibleChannels().length'), 12);
  run(`state.lowPerformanceMode = true; state.maxActiveViewers = 2; state.twitchToken = 'test';
    state.channelStates.set('channel0', 'offline');`);
  assert.equal(run('getVisibleChannels().map(c => c.login).join()'), 'channel1,channel2');
  run(`state.channelStates.set('channel0', 'online');`);
  assert.equal(run('getVisibleChannels().map(c => c.login).join()'), 'channel0,channel1');
  run('state.trackedChannels.reverse();');
  assert.equal(run('getVisibleChannels().map(c => c.login).join()'), 'channel11,channel10');
  run('state.lowPerformanceMode = false;');
  assert.equal(run('getVisibleChannels().length'), 12);
});

test('login uses the built-in client ID even when an older ID is saved locally', () => {
  const run = setup();
  run(`localStorage.setItem('twitchPin.twitchClientId', 'older-client-id');
    state.twitchToken = 'existing-token'; startTwitchOAuth();`);
  const target = new URL(run('window.location.href'));
  assert.equal(target.origin, 'https://id.twitch.tv');
  assert.equal(target.pathname, '/oauth2/authorize');
  assert.equal(target.searchParams.get('client_id'), 'bnv9sqppxtdnxul1zucqvmaa5mlk1v');
  assert.equal(target.searchParams.get('redirect_uri'), 'http://localhost:5173/auth-callback');
  assert.equal(target.searchParams.get('response_type'), 'token');
  assert.equal(target.searchParams.get('state'), run('localStorage.getItem(STORAGE.oauthState)'));
  assert.match(target.searchParams.get('state'), /^[a-f0-9]{32}$/);
  assert.equal(run('state.twitchToken'), 'existing-token');
});

test('OAuth accepts only matching state and reports denied authorization', () => {
  const run = setup();
  run(`toast = () => {}; cleanOAuthUrl = () => {}; state.twitchToken = 'original';
    location.hash = '#access_token=unexpected&state=unknown'; handleOAuthRedirect();`);
  assert.equal(run('state.twitchToken'), 'original');
  run(`localStorage.setItem(STORAGE.oauthState,'expected');
    location.hash = '#access_token=unexpected&state=wrong'; handleOAuthRedirect();`);
  assert.equal(run('state.twitchToken'), 'original');
  run(`location.hash = '#access_token=accepted&state=expected'; handleOAuthRedirect();`);
  assert.equal(run('state.twitchToken'), 'accepted');
  assert.equal(run('localStorage.getItem(STORAGE.oauthState)'), null);
  run(`location.hash = '#error=access_denied&error_description=Denied'; handleOAuthRedirect();`);
  assert.equal(run('state.lastMetadataError'), 'Denied');
});

test('notifications obey global and individual switches and only fire on a live transition', () => {
  const run = setup();
  run(`state.trackedChannels = [{login:'sample'}];
    globalThis.sent = []; postLiveNotification = c => sent.push(c.login);
    globalThis.live = {users:{data:[{login:'sample'}]},streams:{data:[{user_login:'sample'}]}};
    globalThis.offline = {users:{data:[{login:'sample'}]},streams:{data:[]}};
    applyTwitchChannelInfo(live);`);
  assert.equal(run('sent.length'), 0);
  run(`state.liveNotificationPrimed = true; applyTwitchChannelInfo(offline); applyTwitchChannelInfo(live); applyTwitchChannelInfo(live);`);
  assert.equal(run('sent.length'), 1);
  run(`state.liveNotificationsEnabled = false; applyTwitchChannelInfo(offline); applyTwitchChannelInfo(live);`);
  assert.equal(run('sent.length'), 1);
  run(`state.liveNotificationsEnabled = true; state.trackedChannels[0].live_notify = false;
    applyTwitchChannelInfo(offline); applyTwitchChannelInfo(live);`);
  assert.equal(run('sent.length'), 1);
});

test('idle cache cleanup uses days and does not run repeatedly within the same period', () => {
  const run = setup();
  run(`globalThis.clears = 0; postCacheAction = () => clears++;
    state.idleCacheCleanupEnabled = true; state.idleCacheCleanupDays = 2;
    state.lastUserActivityAt = Date.now() - 86400000; runIdleCacheCleanupCheck();`);
  assert.equal(run('clears'), 0);
  run(`state.lastUserActivityAt = Date.now() - 3 * 86400000;
    runIdleCacheCleanupCheck(); runIdleCacheCleanupCheck();`);
  assert.equal(run('clears'), 1);
});

test('profile fallback, channel input normalization and partial settings import', () => {
  const run = setup();
  assert.equal(run(`getChannelProfileId({profile_id:'missing'})`), 'default');
  assert.equal(run(`parseChannelInput('https://www.twitch.tv/Example, example sample').join(',')`), 'example,sample');
  run(`render = () => {}; postAudioSettings = () => {}; postNavigationLockSettings = () => {};
    refreshChannelInfo = () => {}; toast = () => {}; state.liveNotificationsEnabled = false;
    applyImportedSettings({layoutColumns:2});`);
  assert.equal(run('state.liveNotificationsEnabled'), false);
  assert.throws(() => run('applyImportedSettings([])'), /設定檔/);
});

test('startup waits for fresh metadata and never trusts cached streams', () => {
  const run = setup();
  run(`state.twitchToken = 'test'; state.trackedChannels = [{login:'sample', stream:{id:'old'}}];
    ensureInitialChannelStates();`);
  assert.equal(run('getVisibleChannels().length'), 0);
  run(`state.metadataReady = true;`);
  assert.equal(run('getVisibleChannels().length'), 0);
  run(`state.channelStates.set('sample','online');`);
  assert.equal(run('getVisibleChannels().length'), 1);
  run(`state.twitchToken = '';`);
  assert.equal(run('getVisibleChannels().length'), 0);
});

test('metadata batches do not mark channels in other batches missing', () => {
  const run = setup();
  run(`state.trackedChannels = [{login:'first'}, {login:'second'}];
    applyTwitchChannelInfo({users:{data:[{login:'first'}]}, streams:{data:[{user_login:'first'}]}}, ['first']);
    applyTwitchChannelInfo({users:{data:[{login:'second'}]}, streams:{data:[]}}, ['second']);`);
  assert.equal(run("state.channelStates.get('first')"), 'online');
  assert.equal(run("state.channelStates.get('second')"), 'offline');
});

test('invalid viewer limits have bounded defaults', () => {
  const run = setup();
  for (const value of ['null', 'undefined', 'NaN', 'Infinity', '-1', '0', "'bad'"]) {
    assert.equal(run(`normalizeViewerLimit(${value})`), 4);
  }
  assert.equal(run('normalizeViewerLimit(99)'), 32);
  assert.equal(run('normalizeViewerLimit(2.9)'), 2);
});

test('layout selection is bounded and included in settings import and export', () => {
  const run = setup();
  assert.equal(run('normalizeLayoutColumns(8)'), 0);
  assert.equal(run('normalizeLayoutColumns(2.5)'), 0);
  assert.equal(run("normalizeLayoutColumns('4')"), 4);
  run(`render = () => {}; postAudioSettings = () => {}; postNavigationLockSettings = () => {};
    refreshChannelInfo = () => {}; toast = () => {};
    applyImportedSettings({layoutColumns:4});`);
  assert.equal(run('state.layoutColumns'), 4);
  assert.equal(run('localStorage.getItem(STORAGE.layoutColumns)'), '4');
  assert.equal(run('buildSettingsExport().layoutColumns'), 4);
  run('applyImportedSettings({});');
  assert.equal(run('state.layoutColumns'), 4);
});

test('watch statistics defaults enabled and persists without clearing records', () => {
  const run = setup();
  assert.equal(run('state.watchTimeEnabled'), true);
  run(`state.watchStatistics = [{channel:'sample', totalSeconds:55}];
    state.watchTimeEnabled = false; saveStatisticsSettings();`);
  assert.equal(run('localStorage.getItem(STORAGE.watchTimeEnabled)'), 'false');
  assert.equal(run("'pointsStatisticsEnabled' in buildSettingsExport()"), false);
  assert.equal(run('state.watchStatistics[0].totalSeconds'), 55);
  assert.equal(run('buildSettingsExport().watchTimeEnabled'), false);
  assert.equal(run('formatWatchDuration(360000)'), '100:00:00');
});

test('automatic updates default off, send explicit preference and are not imported', () => {
  const run = setup();
  assert.equal(run('state.autoUpdateEnabled'), false);
  run(`globalThis.messages=[]; window.chrome={webview:{postMessage:message=>messages.push(message)}};
    postUpdateSettings();`);
  assert.equal(run('messages[0].enabled'), 'false');
  run(`state.autoUpdateEnabled=true; postUpdateSettings(); postUpdateAction('check');`);
  assert.equal(run('messages[1].enabled'), 'true');
  assert.equal(run('messages[2].action'), 'check');
  assert.equal(run("'autoUpdateEnabled' in buildSettingsExport()"), false);
  run(`handleHostMessage({data:{type:'update-status',message:'ready',available:true,busy:false,version:'v2.0.0',notes:'notes'}});`);
  assert.equal(run('refs.installUpdateButton.disabled'), false);
  assert.equal(run('refs.updateNotes.textContent'), 'notes');
});

test('tracking export round trips order and notifications without credentials or live state', () => {
  const run = setup();
  run(`render = () => {}; refreshChannelInfo = () => {};
    state.twitchToken = 'private-token';
    state.trackedChannels = [{login:'first',display_name:'First',live_notify:false,stream:{id:'cached'}},{login:'second'}];
    globalThis.exported = buildTrackedExport();`);
  assert.equal(run('JSON.stringify(exported).includes("private-token")'), false);
  assert.equal(run('JSON.stringify(exported).includes("cached")'), false);
  run(`state.trackedChannels = []; applyTrackedImport(exported);`);
  assert.equal(run('state.trackedChannels.map(c=>c.login).join()'), 'first,second');
  assert.equal(run('state.trackedChannels[0].live_notify'), false);
  assert.equal(run('state.channelStates.get("first")'), 'unknown');
  assert.equal(run('state.twitchToken'), 'private-token');
});

test('tracking import merges duplicates, maps missing profiles and ignores unrelated settings', () => {
  const run = setup();
  run(`render = () => {}; refreshChannelInfo = () => {};
    state.trackedChannels = [{login:'existing',live_notify:false}];
    state.viewerVolume = 0.25;
    globalThis.result = applyTrackedImport({viewerVolume:1, twitchToken:'other',
      trackedChannels:[{login:'existing',live_notify:true},{login:'New',profile_id:'missing'},'new','third']});`);
  assert.equal(run('state.trackedChannels.map(c=>c.login).join()'), 'existing,new,third');
  assert.equal(run('state.trackedChannels[0].live_notify'), false);
  assert.equal(run('state.viewerVolume'), 0.25);
  assert.equal(run('result.added'), 2);
  assert.equal(run('result.skipped'), 2);
  assert.equal(run('result.fallback'), 1);
  assert.throws(() => run('applyTrackedImport({wrong:[]})'), /追蹤清單/);
  assert.throws(() => run('applyTrackedImport(["not valid!"])'), /有效/);
  assert.equal(run('state.trackedChannels.length'), 3);
});

test('viewer count changes preserve tracking controls; status and profile changes update them', () => {
  const run = setup();
  run(`state.trackedChannels = [{login:'sample', profile_image_url:'https://example.test/avatar'}];
    renderTrackedList(); renderTrackedList();`);
  assert.equal(run('refs.trackedList.replacements'), 1);
  run('state.trackedChannels[0].stream = {viewer_count: 999}; renderTrackedList();');
  assert.equal(run('refs.trackedList.replacements'), 1);
  run("state.channelStates.set('sample', 'online'); renderTrackedList();");
  assert.equal(run('refs.trackedList.replacements'), 2);
  run("state.accountProfiles[0].name = 'Renamed'; renderTrackedList();");
  assert.equal(run('refs.trackedList.replacements'), 3);
});

test('performance settings persist and export without credentials', () => {
  const run = setup();
  run(`state.lowPerformanceMode = true; state.maxActiveViewers = 3;
    state.twitchToken = 'private-token'; state.twitchClientId = 'private-id'; savePerformanceSettings();`);
  assert.equal(run('localStorage.getItem(STORAGE.maxActiveViewers)'), '3');
  const exported = JSON.parse(run('JSON.stringify(buildSettingsExport())'));
  assert.equal(exported.lowPerformanceMode, true);
  assert.equal(exported.maxActiveViewers, 3);
  assert.equal(JSON.stringify(exported).includes('private-'), false);
  run(`render = () => {}; postAudioSettings = () => {}; postNavigationLockSettings = () => {};
    refreshChannelInfo = () => {}; toast = () => {};
    applyImportedSettings({lowPerformanceMode:false, maxActiveViewers:7});`);
  assert.equal(run('state.lowPerformanceMode'), false);
  assert.equal(run('state.maxActiveViewers'), 7);
  assert.equal(run('state.twitchToken'), 'private-token');
  run('applyImportedSettings({});');
  assert.equal(run('state.maxActiveViewers'), 7);
});

test('hidden settings keep viewer updates, tracking and cleanup; idle only without work',()=>{
  const run=setup();
  run("state.twitchToken='test';state.trackedChannels=[{login:'sample'}];window.sent=0; postViewerChannels=()=>window.sent++;");
  assert.equal(run('setSettingsIdle(true)'),false);
  run('render()');
  assert.equal(run('window.sent'),1);
  assert.equal(run("state.twitchToken='';state.idleCacheCleanupEnabled=true;setSettingsIdle(true)"),false);
  assert.equal(run('state.idleCacheCleanupEnabled=false;setSettingsIdle(true)'),true);
});
