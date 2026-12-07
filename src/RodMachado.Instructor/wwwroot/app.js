// FSX Learning Center - command center page. Polls the instructor (same origin) twice a second.
// Written for Coherent GT too (the MSFS toolbar panel): no replaceChildren, no ?? / ?., no native <select>, sizes in
// rem from the root font size, explicit heights for the scrolling areas (layout()).
(() => {
  'use strict';
  const params = new URLSearchParams(location.search);
  const token = params.get('t') || '';
  // the errors of this page go to the instructor's log (8/12: the users send the logs, the panel must be in them too)
  function reportError(text) {
    try { fetch('/api/clientlog?' + new URLSearchParams({ t: token, msg: (params.get('efb') === '1' ? 'efb: ' : '') + text }), { method: 'POST' }); } catch (x) { /* nothing to do */ }
  }
  window.addEventListener('error', e => reportError(`${e.message} (${(e.filename || '').split('/').pop()}:${e.lineno}:${e.colno})`));
  window.addEventListener('unhandledrejection', e => reportError('promise: ' + (e.reason && (e.reason.stack || e.reason.message) || e.reason)));
  const inPanel = params.get('panel') === '1';
  // the EFB app of MSFS 2024 (step 10): the same page in the tablet, with its own text size
  const inEfb = params.get('efb') === '1';
  const scaleKey = inEfb ? 'textScaleEfb' : 'textScale';
  const $ = id => document.getElementById(id);
  let since = 0, lastVersion = -1, lastLesson = null, lastOutcomeKey = null, docFor = null, follow = true;
  let lastTabSeq = null;
  let lastRun = null;      // runSeq: every start of a lesson, Restart included, clears the messages and the summary   // tab requests of the instructor (Documentation at the ready-to-fly click, Messages at Fly)

  // ------------------------------------------------------------------ helpers shared with analysis.js
  function clear(e) { while (e.firstChild) e.removeChild(e.firstChild); }
  /** Pixels per rem / 13: the SVG drawings scale their symbols and labels with the text. */
  function k() { return (parseFloat(getComputedStyle(document.documentElement).fontSize) || 13) / 13; }
  // ------------------------------------------------------------------ state of the page, kept by the instructor
  // (the MSFS panel starts from scratch every time it is opened: tab, text sizes, map view, documentation page...)
  const ui = {};
  let saveTimer = 0;
  function saveUi() {
    clearTimeout(saveTimer);
    saveTimer = setTimeout(() => {
      try { fetch('/api/ui?t=' + encodeURIComponent(token), { method: 'POST', body: JSON.stringify(ui) }); } catch (e) { /* next time */ }
    }, 800);
  }
  async function loadUi() {
    try { Object.assign(ui, await (await fetch('/api/ui?t=' + encodeURIComponent(token), { cache: 'no-store' })).json()); } catch (e) { /* defaults */ }
  }
  window.Rml = { clear, k, layout: () => layout(), ui, saveUi };

  // errors of the page in the instructor's console (the MSFS panel has no developer tools)
  window.addEventListener('error', e => {
    try {
      fetch('/api/clientlog?t=' + encodeURIComponent(token), {
        method: 'POST', body: `${e.message} (${(e.filename || '').split('/').pop()}:${e.lineno})`,
      });
    } catch (x) { /* nothing to do */ }
  });

  // ------------------------------------------------------------------ text size
  // MSFS draws the panel at the screen resolution without the Windows scaling a browser applies: in 4K the 13 px text
  // of a browser is tiny. Automatic size: screen height / 1080 inside the panel, 1 in a browser; A-/A+ on top.
  let userScale = 1, uiLoaded = false;
  function autoScale() {
    if (!inPanel) return 1;
    // the tablet: its screen, not the monitor's (the EFB draws the apps at the resolution of the tablet)
    if (inEfb) return Math.max(0.8, Math.min(window.innerWidth / 1000, window.innerHeight / 700));
    const h = (window.screen && window.screen.height) || 0;
    return Math.max(1, h >= 600 ? h / 1080 : window.innerHeight / 700);
  }
  function applyScale() {
    const scale = autoScale() * userScale;
    document.documentElement.style.fontSize = (13 * scale).toFixed(2) + 'px';
    $('textSize').textContent = Math.round(userScale * 100) + ' %';
    if (ui[scaleKey] !== userScale) { ui[scaleKey] = userScale; saveUi(); }
    layout();
    if (window.RmlAnalysis) window.RmlAnalysis.resize();
  }
  $('textSmaller').onclick = () => { userScale = Math.max(0.6, Math.round((userScale - 0.1) * 10) / 10); applyScale(); };
  $('textBigger').onclick = () => { userScale = Math.min(2.5, Math.round((userScale + 0.1) * 10) / 10); applyScale(); };
  $('textAuto').onclick = () => { userScale = 1; applyScale(); };

  // ------------------------------------------------------------------ layout: explicit heights (Coherent GT flex)
  function h(id) { const e = $(id); return e && !e.classList.contains('hidden') ? e.offsetHeight : 0; }
  function layout() {
    const content = $('content');
    const H = content.clientHeight, W = content.clientWidth;
    const pad = Math.round(parseFloat(getComputedStyle(document.documentElement).fontSize) * 0.62);
    document.querySelectorAll('.pane').forEach(p => { p.style.height = H + 'px'; });
    // compact view: only the newest message (or a line saying where it will appear) and Skip sentence
    $('compactwait').classList.toggle('hidden', !compactView() || !$('lastmsg').classList.contains('hidden') || !$('summary').classList.contains('hidden'));
    // messages: summary (at most 60 %), newest message, list, follow button
    const summary = $('summary');
    summary.style.maxHeight = Math.round(H * 0.6) + 'px';
    const listH = H - 2 * pad - h('summary') - h('lastmsg') - h('compactwait') - $('autoscroll').parentNode.offsetHeight - (h('summary') ? pad : 0) - (h('lastmsg') ? pad : 0);
    $('messages').style.height = Math.max(60, listH) + 'px';
    // documentation
    $('doc').style.height = Math.max(100, H - 2 * pad - $('docbar').offsetHeight) + 'px';
    // Logbook: the rows scroll between the header and the subtotals
    const lbFixed = $('lbCerts').offsetHeight + $('lbHead').offsetHeight + $('lbTotals').offsetHeight + $('tab-logbook').querySelector('.lbcaption').offsetHeight + $('tab-logbook').querySelector('.lbfoot').offsetHeight;
    $('lbBody').style.height = Math.max(60, H - 2 * pad - lbFixed - Math.round(pad / 2)) + 'px';
    // FSX Learning: the page, or the key commands and the search results, under the bar
    const lcH = Math.max(100, H - 2 * pad - $('lcbar').offsetHeight - Math.round(pad / 2)) + 'px';
    $('lcdoc').style.height = lcH;
    $('lcpanel').style.height = lcH;
    // charts: the list or the chart fill what the bar leaves
    const chartH = Math.max(100, H - 2 * pad - $('chartbar').offsetHeight - Math.round(pad / 2)) + 'px';
    $('chartindex').style.height = chartH;
    $('chartview').style.height = chartH;
    if (chartOpen) chartSize();
    // flight analysis: map and profile fill what the bars leave
    const narrow = W < 560;
    $('tab-analysis').classList.toggle('narrow', narrow);
    const profileH = Math.max(80, Math.round(H * 0.22));
    const map = $('anMap'), profile = $('anProfile');
    const info = $('aninfo');
    const fixed = $('antools').offsetHeight + $('anhead').offsetHeight + h('anExportMsg') + h('anStats') + $('anplay').offsetHeight + profileH + 3 * Math.round(pad / 2);
    const mapH = Math.max(80, H - 2 * pad - fixed - (narrow ? info.offsetHeight : 0));
    const mapW = Math.max(120, W - 2 * Math.round(pad * 1.24) - (narrow ? 0 : info.offsetWidth + pad));
    map.setAttribute('width', mapW); map.setAttribute('height', mapH);
    map.style.width = mapW + 'px'; map.style.height = mapH + 'px';
    $('anMapWrap').style.width = mapW + 'px'; $('anMapWrap').style.height = mapH + 'px';
    // the data column never pushes the profile down (big text, short panel)
    $('anbody').style.height = (narrow ? mapH + info.offsetHeight : mapH) + 'px';
    info.style.maxHeight = (narrow ? info.scrollHeight : mapH) + 'px';
    const profW = W - 2 * Math.round(pad * 1.24);
    profile.setAttribute('width', profW); profile.setAttribute('height', profileH);
    profile.style.width = profW + 'px'; profile.style.height = profileH + 'px';
  }
  window.addEventListener('resize', () => {
    if (inEfb && uiLoaded) { applyScale(); return; }   // the 2D tablet can be resized: the text follows it
    layout(); if (window.RmlAnalysis) window.RmlAnalysis.resize();
  });

  // ------------------------------------------------------------------ Mission Center / Control Center (step 3, 7/12)
  // During a lesson (its flight loaded, also after its end) the panel is the Mission Center, with every tab; otherwise the
  // Control Center: no Messages, Progression, Lesson Briefing, FSX differences, and a shorter Commands. The name follows
  // the theme: "FSX: Mission Center", "FS2004: Control Center"...
  var mission = false, modeKnown = false;   // var: layout() may run first
  const simName = { fsx: 'FSX', fs2004: 'FS2004', fs2002: 'FS2002' };
  function currentTheme() { const m = /theme-(\w+)/.exec(document.body.className); return m ? m[1] : 'fsx'; }
  function modeTitle() {
    const name = mission ? 'Mission Center' : 'Control Center';
    setText('modeName', name);
    document.title = (simName[currentTheme()] || 'FSX') + ': ' + name;
  }
  function tabVisible(name) {
    const t = document.querySelector('.tab[data-tab="' + name + '"]');
    return !!t && !t.classList.contains('hidden') && (mission || !t.classList.contains('mission'));
  }
  function defaultTab() { return mission ? 'messages' : 'analysis'; }
  function showTab(name) {
    const t = document.querySelector('.tab[data-tab="' + (tabVisible(name) ? name : defaultTab()) + '"]');
    if (t) t.onclick();
  }
  function setMode(inLesson) {
    const changed = !modeKnown || inLesson !== mission;
    const entering = modeKnown && inLesson && !mission;
    mission = inLesson;
    modeKnown = true;
    document.body.classList.toggle('ctrl', !mission);
    applyCompact();
    modeTitle();
    if (!changed) return;
    // a lesson starts: Rod's messages; it is over: the tab stays if the Control Center has it
    const on = document.querySelector('.tab.on');
    if (entering) showTab('messages');
    else if (!on || !tabVisible(on.dataset.tab)) showTab(ui.tab || defaultTab());
    else layout();
  }

  // ------------------------------------------------------------------ compact view (step 3): Rod's last message and Skip
  // sentence only, from the button in the title bar; remembered. Only in the Mission Center.
  function compactView() { return !!ui.compact && mission; }
  function applyCompact() {
    document.body.classList.toggle('compactview', compactView());
    $('compactBtn').textContent = ui.compact ? 'Full view' : 'Compact';
    $('compactBtn').title = ui.compact ? 'Back to all the tabs' : "Compact view: only Rod's last message and Skip sentence";
    layout();
  }
  $('compactBtn').onclick = () => { ui.compact = !ui.compact; saveUi(); applyCompact(); };

  // ------------------------------------------------------------------ night look of FSX and FS2004 (step 3): the pilot's
  // choice, remembered; FS2002 has one look for day and night
  function applyNight() {
    const can = currentTheme() !== 'fs2002';
    document.body.classList.toggle('night', !!ui.night && can);
    document.querySelectorAll('[data-night]').forEach(b => {
      b.classList.toggle('selected', b.dataset.night === String(!!ui.night));
      b.classList.toggle('disabled', !can);
    });
  }
  document.querySelectorAll('[data-night]').forEach(b => b.onclick = () => {
    if (b.classList.contains('disabled')) return;
    ui.night = b.dataset.night === 'true';
    saveUi();
    applyNight();
  });

  // ------------------------------------------------------------------ report a problem (8/12): the logs
  async function loadLogs() {
    try { $('logFolder').textContent = (await (await fetch('/api/logs?t=' + encodeURIComponent(token), { cache: 'no-store' })).json()).folder; } catch (e) { /* later */ }
  }
  $('logZip').onclick = async () => {
    setText('logMsg', 'Making the zip...');
    try {
      const r = await (await fetch('/api/logs/zip?t=' + encodeURIComponent(token), { method: 'POST' })).json();
      setText('logMsg', r.path ? 'Zip ready: ' + r.path : 'Not made: ' + (r.error || 'error'));
      if (r.path) $('logOpen').dataset.what = 'zips';
    } catch (e) { setText('logMsg', 'Not made: the instructor does not answer.'); }
  };
  $('logOpen').onclick = async () => {
    try {
      const r = await (await fetch('/api/logs/open?' + new URLSearchParams({ t: token, what: $('logOpen').dataset.what || 'logs' }), { method: 'POST' })).json();
      setText('logMsg', r.error ? 'Not opened: ' + r.error : 'Opened in Windows: look behind the simulator.');
    } catch (e) { setText('logMsg', 'Not opened: the instructor does not answer.'); }
  };
  loadLogs();

  // ------------------------------------------------------------------ tabs
  document.querySelectorAll('.tab').forEach(t => t.onclick = () => {
    if (ui.tab !== t.dataset.tab) { ui.tab = t.dataset.tab; saveUi(); }
    document.querySelectorAll('.tab').forEach(x => x.classList.toggle('on', x === t));
    document.querySelectorAll('.pane').forEach(p => p.classList.toggle('on', p.id === 'tab-' + t.dataset.tab));
    layout();
    if (t.dataset.tab === 'docs') loadDoc();
    if (t.dataset.tab === 'learning') loadLearning();
    if (t.dataset.tab === 'logbook') loadLogbook();
    if (t.dataset.tab === 'fsxdiff') loadFsxDiff();
    if (t.dataset.tab === 'charts') loadCharts();
    if (t.dataset.tab === 'progress') loadProgress(true);
    if (t.dataset.tab === 'analysis' && window.RmlAnalysis) window.RmlAnalysis.resize();
  });

  // ------------------------------------------------------------------ commands
  async function send(name, value) {
    const q = new URLSearchParams({ t: token, name });
    if (value != null) q.set('value', value);
    try { await fetch('/api/command?' + q, { method: 'POST' }); } catch (e) { /* the poll shows the connection state */ }
  }
  document.querySelectorAll('[data-cmd]').forEach(b => b.onclick = () => { if (!b.classList.contains('disabled')) send(b.dataset.cmd); });
  document.querySelectorAll('[data-diff]').forEach(b => b.onclick = () => send('difficulty', b.dataset.diff));
  // Commands, "Start with MSFS 2024" (exe.xml, step 2)
  function showAutoStart(on) { document.querySelectorAll('[data-autostart]').forEach(b => b.classList.toggle('selected', b.dataset.autostart === String(on))); }
  fetch('/api/autostart?t=' + encodeURIComponent(token), { cache: 'no-store' }).then(r => r.json()).then(j => showAutoStart(j.on)).catch(() => {});
  document.querySelectorAll('[data-autostart]').forEach(b => b.onclick = () => {
    showAutoStart(b.dataset.autostart === 'true');
    fetch('/api/autostart?' + new URLSearchParams({ t: token, on: b.dataset.autostart }), { method: 'POST' }).catch(() => {});
  });

  // ------------------------------------------------------------------ documentation: the lesson page of the Learning Center
  // (Rod's article; its "Fly This Lesson Now" link opens the briefing). Back, lesson page, text size of the FSX pages;
  // the page and the size are remembered.
  const doc = $('doc');
  function loadDoc(force) {
    const key = lastLesson || '';
    if (!force && docFor === key) return;
    docFor = key;
    // the page the pilot was reading, if it belongs to this lesson
    doc.src = ui.docLesson === key && ui.docUrl && ui.docUrl.indexOf('/fsweb/') === 0 ? ui.docUrl : '/doc?l=' + encodeURIComponent(key);
  }
  function docScale() { return autoScale() * (ui.docScale || 1); }
  function styleDoc() {
    let d = null;
    try { d = doc.contentDocument; } catch (e) { d = null; }
    if (!d || !d.body) return;
    // the fonts of the panel also in the FSX pages (Verdana and Arial are not in the MSFS panel: squares for the accented
    // letters, 6/12); once per page
    if (d.head && !d.getElementById('rmlFonts')) {
      const st = d.createElement('style');
      st.id = 'rmlFonts';
      st.textContent = ['', '-bold', '-italic', '-bolditalic'].map((x, i) => '@font-face { font-family: "RML Sans"; src: url(/fonts/rml-sans' + x +
        '.ttf); font-weight: ' + (i % 2 ? 'bold' : 'normal') + '; font-style: ' + (i > 1 ? 'italic' : 'normal') + '; }').join('\n') +
        '\nbody, body * { font-family: "RML Sans", Verdana, sans-serif !important; }';
      d.head.appendChild(st);
    }
    const sc = docScale();
    // zoom where the engine has it, otherwise a scale transform (Coherent GT)
    if ('zoom' in d.body.style) d.body.style.zoom = String(sc);
    else {
      d.body.style.transformOrigin = '0 0';
      d.body.style.transform = 'scale(' + sc + ')';
      d.body.style.width = (100 / sc).toFixed(3) + '%';
    }
    d.addEventListener('wheel', wheelScroll, { passive: false });
  }
  doc.addEventListener('load', () => {
    try {
      const path = doc.contentWindow.location.pathname;
      if (path.indexOf('/fsweb/') === 0) { ui.docUrl = path; ui.docLesson = lastLesson || ''; saveUi(); }
    } catch (e) { /* other origin */ }
    try { if (doc.contentDocument) hookFlyLinks(doc.contentDocument); } catch (e) { /* other origin */ }
    styleDoc();
  });
  // "Fly this lesson": the button, and the FSX link of the briefing page (fs-flight:lesson@...), which in the panel
  // starts the paused lesson instead of loading a flight
  $('docFly').onclick = () => send('fly');
  function hookFlyLinks(d) {
    d.querySelectorAll('a[href]').forEach(a => {
      if ((a.getAttribute('href') || '').toLowerCase().indexOf('fs-flight:') !== 0) return;
      a.addEventListener('click', e => { e.preventDefault(); send('fly'); });
    });
  }
  $('docBack').onclick = () => { try { doc.contentWindow.history.back(); } catch (e) { /* nothing to go back to */ } };
  $('docHome').onclick = () => { doc.src = '/doc?l=' + encodeURIComponent(lastLesson || ''); };
  function setDocSize(v) {
    ui.docScale = Math.max(0.6, Math.min(2.5, Math.round(v * 10) / 10));
    $('docSize').textContent = Math.round(ui.docScale * 100) + ' %';
    saveUi();
    styleDoc();
  }
  $('docSmaller').onclick = () => setDocSize((ui.docScale || 1) - 0.1);
  $('docBigger').onclick = () => setDocSize((ui.docScale || 1) + 0.1);

  // ------------------------------------------------------------------ FSX Learning (step 4, 7/12)
  // The whole FSX Learning Center of the local copy, as in FSX (its Key Topics, Site Map, Index and Lessons tabs, Rod's
  // articles, Ground School...), with Back and the text size; on top the FSX glossary, the key commands FSX -> MSFS and a
  // search in every page. The last page, view and size are remembered.
  const lc = $('lcdoc');
  const lcHome = '/fsweb/LearningCenter/lc_index_KeyTopicsTabs.htm';
  let lcLoaded = false, lcKeysData = null, lcHighlight = null;
  function lcView(view) {
    // page: the FSX page; keys / search: our own lists in place of it
    ui.lcView = view; saveUi();
    $('lcpanel').classList.toggle('hidden', view === 'page');
    lc.classList.toggle('hidden', view !== 'page');
    ['lcKeys', 'lcGlossary'].forEach(id => $(id).classList.remove('selected'));
    if (view === 'keys') $('lcKeys').classList.add('selected');
    layout();
  }
  function lcOpen(url) {
    lcView('page');
    lc.src = url;
  }
  function loadLearning() {
    if (lcLoaded) return;
    lcLoaded = true;
    $('lcSize').textContent = Math.round((ui.lcScale || 1) * 100) + ' %';
    if (ui.lcQuery) $('lcQuery').value = ui.lcQuery;
    if (ui.lcView === 'keys') { showKeys(); return; }
    if (ui.lcView === 'search' && ui.lcQuery) { lcSearch(ui.lcQuery); return; }
    lcOpen(ui.lcUrl && ui.lcUrl.indexOf('/fsweb/') === 0 ? ui.lcUrl : lcHome);
  }
  function lcScale() { return autoScale() * (ui.lcScale || 1); }
  // fonts of the panel, the wheel, and the links of FSX's frames: in the panel everything opens in this one frame
  function lcPrepare(d, scaled) {
    if (!d || !d.body) return;
    if (d.head && !d.getElementById('rmlFonts')) {
      const st = d.createElement('style');
      st.id = 'rmlFonts';
      st.textContent = ['', '-bold', '-italic', '-bolditalic'].map((x, i) => '@font-face { font-family: "RML Sans"; src: url(/fonts/rml-sans' + x +
        '.ttf); font-weight: ' + (i % 2 ? 'bold' : 'normal') + '; font-style: ' + (i > 1 ? 'italic' : 'normal') + '; }').join('\n') +
        '\nbody, body * { font-family: "RML Sans", Verdana, sans-serif !important; }\n.rml-hit { background: #ffe066; color: #000; }';
      d.head.appendChild(st);
    }
    if (scaled) {
      const sc = lcScale();
      if ('zoom' in d.body.style) d.body.style.zoom = String(sc);
      else { d.body.style.transformOrigin = '0 0'; d.body.style.transform = 'scale(' + sc + ')'; d.body.style.width = (100 / sc).toFixed(3) + '%'; }
    }
    if (!d.rmlHooked) {
      d.rmlHooked = true;
      d.addEventListener('wheel', wheelScroll, { passive: false });
      d.addEventListener('click', e => {
        let a = e.target;
        while (a && a.nodeType === 1 && a.tagName !== 'A') a = a.parentNode;
        if (!a || a.nodeType !== 1 || !a.getAttribute('href')) return;
        const href = a.getAttribute('href'), low = href.toLowerCase(), target = (a.getAttribute('target') || '').toLowerCase();
        if (low.indexOf('javascript:') === 0 || low.charAt(0) === '#') return;
        e.preventDefault();
        // FSX's Learning Center home (uires\lc01.htm), the lessons' "Fly This Lesson Now" (lessons start from Activities),
        // pages on the internet (not in the panel)
        if (low.indexOf('uires/lc01.htm') >= 0) { lcOpen(lcHome); return; }
        if (low.indexOf('fs-flight:') === 0) return;
        if (a.href.indexOf(location.origin + '/') !== 0) return;
        // a link of the tabs page into its own small frame keeps working there; everything else opens in the big frame
        if (target === 'content_frame' && d !== lc.contentDocument) { d.location.href = a.href; return; }
        if (target === 'content_frame') { const f = d.querySelector('iframe[name=content_frame]'); if (f) { f.src = a.href; return; } }
        lcOpen(a.href);
      });
    }
    // the small frame of the tabs pages (720 x 500 in FSX): its own fonts and links
    d.querySelectorAll('iframe').forEach(f => {
      const go = () => { try { lcPrepare(f.contentDocument, false); } catch (x) { /* other origin */ } };
      f.addEventListener('load', go);
      go();
    });
  }
  lc.addEventListener('load', () => {
    let d = null;
    try { d = lc.contentDocument; } catch (e) { d = null; }
    try {
      const path = lc.contentWindow.location.pathname;
      if (path.indexOf('/fsweb/') === 0) { ui.lcUrl = path + (lc.contentWindow.location.hash || ''); saveUi(); }
    } catch (e) { /* other origin */ }
    lcPrepare(d, true);
    if (lcHighlight && d) { lcMark(d, lcHighlight); lcHighlight = null; }
  });
  $('lcBack').onclick = () => {
    if (ui.lcView !== 'page') { lcView('page'); if (!lc.src) lcOpen(lcHome); return; }
    try { lc.contentWindow.history.back(); } catch (e) { /* nothing to go back to */ }
  };
  $('lcHome').onclick = () => lcOpen(lcHome);
  $('lcGlossary').onclick = () => lcOpen('/fsweb/LearningCenter/Glossary.htm');
  function setLcSize(v) {
    ui.lcScale = Math.max(0.6, Math.min(2.5, Math.round(v * 10) / 10));
    $('lcSize').textContent = Math.round(ui.lcScale * 100) + ' %';
    $('lcpanel').style.fontSize = ui.lcScale + 'rem';
    saveUi();
    try { lcPrepare(lc.contentDocument, true); } catch (e) { /* not loaded */ }
  }
  $('lcSmaller').onclick = () => setLcSize((ui.lcScale || 1) - 0.1);
  $('lcBigger').onclick = () => setLcSize((ui.lcScale || 1) + 0.1);

  // key commands FSX -> MSFS: an FSX grid by group; bold, the keys Rod uses in the lessons
  async function showKeys() {
    lcView('keys');
    if (!lcKeysData) {
      try { lcKeysData = await (await fetch('/api/keycommands?t=' + encodeURIComponent(token), { cache: 'no-store' })).json(); } catch (e) { return; }
    }
    const body = $('lcpanel');
    clear(body);
    body.style.fontSize = (ui.lcScale || 1) + 'rem';
    const intro = el('div', 'group');
    intro.appendChild(el('div', 'gtitle', 'Key Commands: FSX and MSFS 2024'));
    intro.appendChild(el('p', 'dfintro', 'The keys of FSX that Rod and the Learning Center talk about, and the control of MSFS 2024 that does the same, '
      + 'as it is named in Options > Controls. In MSFS every pilot has his own keys: look for the control there to see or change yours. '
      + 'In bold, the commands the lessons use.'));
    body.appendChild(intro);
    let group = null, grid = null;
    lcKeysData.forEach(k => {
      if (k.group !== group) {
        group = k.group;
        const g = el('div', 'group');
        g.appendChild(el('div', 'gtitle', group));
        grid = el('div', 'grid keys');
        const head = el('div', 'grow gh');
        head.appendChild(el('div', 'gc kf', 'Command'));
        head.appendChild(el('div', 'gc kk', 'FSX key'));
        head.appendChild(el('div', 'gc km', 'In MSFS 2024'));
        grid.appendChild(head);
        g.appendChild(grid);
        body.appendChild(g);
      }
      const row = el('div', 'grow' + (k.lessons ? ' lsn' : ''));
      row.appendChild(el('div', 'gc kf', k.function));
      row.appendChild(el('div', 'gc kk', k.fsx));
      const m = el('div', 'gc km', k.msfs.join('  /  '));
      if (k.note) m.appendChild(el('div', 'knote', k.note));
      row.appendChild(m);
      grid.appendChild(row);
    });
    body.scrollTop = 0;
  }
  $('lcKeys').onclick = () => showKeys();

  // search: every word of the query, in every page and every term of the glossary
  async function lcSearch(q) {
    q = (q || '').trim();
    if (!q) return;
    ui.lcQuery = q;
    lcView('search');
    const body = $('lcpanel');
    clear(body);
    body.style.fontSize = (ui.lcScale || 1) + 'rem';
    let data = null;
    try { data = await (await fetch('/api/lcsearch?' + new URLSearchParams({ t: token, q }), { cache: 'no-store' })).json(); } catch (e) { return; }
    const g = el('div', 'group');
    g.appendChild(el('div', 'gtitle', 'Search: ' + q));
    body.appendChild(g);
    if (!data.hits.length) { g.appendChild(el('p', 'dfintro', 'No page has all these words.')); return; }
    g.appendChild(el('p', 'dfintro', data.hits.length + (data.hits.length === 1 ? ' page' : ' pages') + ' with all the words, the best first.'));
    data.hits.forEach(h => {
      const item = el('div', 'lchit');
      const title = el('a', 'lctitle', h.title);
      title.href = '#';
      const where = el('div', 'lcwhere', h.path.split('#')[0].replace(/\.htm$/i, '').replace(/\//g, ' > '));
      item.appendChild(title);
      item.appendChild(where);
      item.appendChild(el('div', 'lcsnip', h.snippet));
      item.onclick = e => {
        e.preventDefault();
        lcHighlight = h.path.indexOf('#') < 0 ? q : null;
        lcOpen('/fsweb/' + h.path.split('#')[0].split('/').map(encodeURIComponent).join('/') + (h.path.indexOf('#') >= 0 ? '#' + h.path.split('#')[1] : ''));
      };
      g.appendChild(item);
    });
    body.scrollTop = 0;
  }
  // the first place of the first word in the page opened from the results, marked and in view
  function lcMark(d, q) {
    const word = q.split(/\s+/).filter(w => w.length >= 2)[0];
    if (!word || !d.body) return;
    const low = word.toLowerCase();
    const walk = n => {
      if (n.nodeType === 3) {
        const i = n.nodeValue.toLowerCase().indexOf(low);
        if (i < 0) return false;
        const hit = n.splitText(i);
        hit.splitText(word.length);
        const mark = d.createElement('span');
        mark.className = 'rml-hit';
        hit.parentNode.replaceChild(mark, hit);
        mark.appendChild(hit);
        try { mark.scrollIntoView(); } catch (e) { /* old engine */ }
        return true;
      }
      if (n.nodeType !== 1 || /^(SCRIPT|STYLE)$/.test(n.tagName)) return false;
      for (let c = n.firstChild; c; c = c.nextSibling) if (walk(c)) return true;
      return false;
    };
    walk(d.body);
  }
  $('lcFind').onclick = () => { lcSearch($('lcQuery').value); $('lcQuery').blur(); };
  // typing in the MSFS panel: the simulator must not take the letters as its key commands (toolbar panel, Coherent)
  function tellPanel(what) { try { if (window.parent !== window) window.parent.postMessage({ rml: what }, '*'); } catch (e) { /* not in the panel */ } }
  $('lcQuery').addEventListener('focus', () => tellPanel('focus-input'));
  $('lcQuery').addEventListener('blur', () => tellPanel('blur-input'));
  $('lcQuery').addEventListener('keydown', e => {
    e.stopPropagation();
    if (e.key === 'Enter' || e.keyCode === 13) { e.preventDefault(); $('lcFind').onclick(); }
    if (e.key === 'Escape' || e.keyCode === 27) $('lcQuery').blur();
  });

  // ------------------------------------------------------------------ Logbook (step 6, 7/12)
  // As the FSX Pilot Records > Logbook: Date, Time, Aircraft, From, To, Landings, Day, Night, Instr, Total, with our
  // columns of the flight (lesson or free flight, result, difficulty); newest first; subtotals under the columns;
  // Details opens the flight in Flight analysis while its file is kept; Delete entry asks first.
  const lbCols = [
    ['date', 'Date'], ['time', 'Time'], ['flight', 'Flight'], ['aircraft', 'Aircraft'], ['from', 'From'], ['to', 'To'],
    ['result', 'Result'], ['diff', 'Difficulty'], ['landings', 'Landings', 'n'], ['day', 'Day', 'n'], ['night', 'Night', 'n'],
    ['instr', 'Instr', 'n'], ['total', 'Total', 'n'],
  ];
  let lbRows = [], lbSel = null, lbSavedSeen = -1;
  (function lbHeader() {
    const head = $('lbHead');
    lbCols.forEach(c => head.appendChild(el('div', 'gc lb-' + c[0] + (c[2] ? ' num' : ''), c[1])));
  })();
  const lbHours = h => (Math.round(h * 10) / 10).toFixed(1);
  // the level in short, as the lesson menus of FSX: "ATP Lesson 2", "Private Lesson 1"
  const lbShort = t => t.replace('Airline Transport Pilot', 'ATP').replace('Instrument Rating', 'Instrument').replace(/ Pilot (Lesson|Checkride)/, ' $1');
  async function loadLogbook() {
    loadCertificates();
    try { lbRows = await (await fetch('/api/logbook?t=' + encodeURIComponent(token), { cache: 'no-store' })).json(); } catch (e) { return; }
    if (!lbRows.some(r => r.id === lbSel)) lbSel = lbRows.length ? lbRows[0].id : null;
    renderLogbook();
  }
  function renderLogbook() {
    const body = $('lbBody');
    clear(body);
    lbRows.forEach(r => {
      const d = new Date(r.started);
      const row = el('div', 'grow' + (r.id === lbSel ? ' sel' : ''));
      const cells = {
        date: d.toLocaleDateString([], { day: '2-digit', month: '2-digit', year: 'numeric' }),
        time: ('0' + d.getHours()).slice(-2) + ':' + ('0' + d.getMinutes()).slice(-2),
        flight: r.kind === 'free' ? 'Free flight' : lbShort(r.title), aircraft: r.aircraft, from: r.from, to: r.to,
        result: r.kind === 'free' ? '' : r.resultTitle.replace(/^Lesson (.)/, (m, c) => c.toUpperCase()), diff: r.difficulty, landings: String(r.landings),
        day: lbHours(r.dayHours), night: lbHours(r.nightHours), instr: lbHours(r.instrumentHours), total: lbHours(r.totalHours),
      };
      lbCols.forEach(c => row.appendChild(el('div', 'gc lb-' + c[0] + (c[2] ? ' num' : ''), cells[c[0]])));
      row.title = (r.kind === 'free' ? r.resultTitle : r.title + ' - ' + r.resultTitle) + (r.hasFile ? '' : '\n(the flight itself is no longer kept: lessons 12 months, free flights 3 months)')
        + (r.timed ? '' : '\n(saved before the logbook: counted as day)');
      row.onclick = () => { lbSel = r.id; renderLogbook(); };
      row.ondblclick = () => { lbSel = r.id; lbDetails(); };
      body.appendChild(row);
    });
    // Column subtotals (FSX), under their columns
    const tot = $('lbTotals');
    clear(tot);
    const sum = k => lbRows.reduce((a, r) => a + r[k], 0);
    const totals = { landings: String(sum('landings')), day: lbHours(sum('dayHours')), night: lbHours(sum('nightHours')),
      instr: lbHours(sum('instrumentHours')), total: lbHours(sum('totalHours')) };
    lbCols.forEach((c, i) => tot.appendChild(el('div', 'gc lb-' + c[0] + (c[2] ? ' num' : ''), i === 0 ? 'Column subtotals:' : (totals[c[0]] || ''))));
    const sel = lbRows.find(r => r.id === lbSel);
    $('lbDetails').classList.toggle('disabled', !sel || !sel.hasFile);
    $('lbDetails').title = sel && !sel.hasFile ? 'The flight itself is no longer kept (lessons 12 months, free flights 3 months)' : 'Open the flight in Flight analysis';
    $('lbDelete').classList.toggle('disabled', !sel);
    layout();
  }
  function lbDetails() {
    const sel = lbRows.find(r => r.id === lbSel);
    if (!sel || !sel.hasFile) return;
    showTab('analysis');
    if (window.RmlAnalysis) window.RmlAnalysis.open(sel.id);
  }
  $('lbDetails').onclick = lbDetails;
  $('lbDelete').onclick = () => {
    const sel = lbRows.find(r => r.id === lbSel);
    if (!sel) return;
    const d = new Date(sel.started);
    $('lbConfirmText').textContent = d.toLocaleString([], { day: '2-digit', month: '2-digit', year: 'numeric', hour: '2-digit', minute: '2-digit' })
      + ' - ' + (sel.kind === 'free' ? sel.resultTitle : sel.title + ' - ' + sel.resultTitle);
    $('lbConfirm').classList.remove('hidden');
  };
  $('lbConfirmNo').onclick = () => $('lbConfirm').classList.add('hidden');
  $('lbConfirmYes').onclick = async () => {
    $('lbConfirm').classList.add('hidden');
    if (!lbSel) return;
    try { await fetch('/api/logbook/delete?' + new URLSearchParams({ t: token, id: lbSel }), { method: 'POST' }); } catch (e) { /* stays */ }
    lbSel = null;
    loadLogbook();
  };

  // ------------------------------------------------------------------ certificates (step 7, 7/12)
  // Above the logbook, the FSX certificates earned (First Solo, Private, Instrument, Commercial, ATP): a click shows it
  // with the pilot's name and the date of the flight, and saves it as PNG or PDF in Documents\FSX Learning Center.
  let certKind = null, certSeq = 0;
  async function loadCertificates() {
    let data = null;
    try { data = await (await fetch('/api/certificates?t=' + encodeURIComponent(token), { cache: 'no-store' })).json(); } catch (e) { return; }
    const box = $('lbCerts');
    clear(box);
    box.appendChild(el('div', 'lbcaption', 'Certificates'));
    const strip = el('div', 'certstrip');
    box.appendChild(strip);
    if (!data.images) strip.appendChild(el('p', 'hint', 'Run the setup again: it copies the certificates of your FSX.'));
    else if (!data.earned.length) strip.appendChild(el('p', 'hint', 'None yet: complete Student lesson 7 (your first solo) or pass a checkride.'));
    data.earned.forEach(c => {
      const card = el('div', 'certcard');
      const img = document.createElement('img');
      img.src = '/certificates/' + c.kind + '.png?thumb=true&t=' + encodeURIComponent(token);
      img.alt = '';
      card.appendChild(img);
      card.appendChild(el('div', 'certname', c.title + (c.easy ? ' (Easy)' : '')));
      card.appendChild(el('div', 'certdate', new Date(c.date).toLocaleDateString([], { day: '2-digit', month: '2-digit', year: 'numeric' })));
      card.title = 'Show the certificate';
      card.onclick = () => showCertificate(c);
      strip.appendChild(card);
    });
    if (data.images && data.earned.length && !data.pilot) strip.appendChild(el('p', 'hint', 'Your name goes on them: write it in Commands > Pilot.'));
    layout();
  }
  function showCertificate(c) {
    certKind = c.kind;
    setText('certTitle', c.title + (c.easy ? ' (passed in Easy)' : ''));
    setText('certMsg', '');
    $('certImg').src = '/certificates/' + c.kind + '.png?t=' + encodeURIComponent(token) + '&n=' + (++certSeq);
    $('certView').classList.remove('hidden');
  }
  async function saveCertificate(format) {
    if (!certKind) return;
    setText('certMsg', 'Saving...');
    try {
      const r = await (await fetch('/api/certificates/save?' + new URLSearchParams({ t: token, kind: certKind, format }), { method: 'POST' })).json();
      setText('certMsg', r.path ? 'Saved: ' + r.path : 'Not saved: ' + (r.error || 'error'));
    } catch (e) { setText('certMsg', 'Not saved: the instructor does not answer.'); }
  }
  $('certPng').onclick = () => saveCertificate('png');
  $('certPdf').onclick = () => saveCertificate('pdf');
  $('certClose').onclick = () => $('certView').classList.add('hidden');

  // the pilot's name (Commands): typed in the panel, MSFS must not take the letters as its commands (as the search)
  async function loadPilot() {
    try { $('pilotInput').value = (await (await fetch('/api/pilot?t=' + encodeURIComponent(token), { cache: 'no-store' })).json()).name || ''; } catch (e) { /* later */ }
  }
  $('pilotSave').onclick = async () => {
    $('pilotInput').blur();
    try {
      const r = await (await fetch('/api/pilot?' + new URLSearchParams({ t: token, name: $('pilotInput').value }), { method: 'POST' })).json();
      $('pilotInput').value = r.name;
      setText('pilotSaved', 'Saved');
      setTimeout(() => setText('pilotSaved', ''), 2500);
    } catch (e) { setText('pilotSaved', 'Not saved'); }
  };
  $('pilotInput').addEventListener('focus', () => tellPanel('focus-input'));
  $('pilotInput').addEventListener('blur', () => tellPanel('blur-input'));
  $('pilotInput').addEventListener('keydown', e => {
    e.stopPropagation();
    if (e.key === 'Enter' || e.keyCode === 13) { e.preventDefault(); $('pilotSave').onclick(); }
    if (e.key === 'Escape' || e.keyCode === 27) $('pilotInput').blur();
  });
  loadPilot();

  // ------------------------------------------------------------------ mouse wheel
  // The wheel over the panel also zooms the MSFS camera: the page handles it itself (prevents the default and scrolls
  // the list under the mouse).
  function wheelScroll(e) {
    let n = e.target;
    while (n && n.nodeType === 1) {
      const st = n.ownerDocument.defaultView.getComputedStyle(n);
      if ((st.overflowY === 'auto' || st.overflowY === 'scroll') && n.scrollHeight > n.clientHeight) break;
      n = n.parentNode;
    }
    e.preventDefault();
    e.stopPropagation();
    const target = n && n.nodeType === 1 ? n : (e.target.ownerDocument.scrollingElement || e.target.ownerDocument.documentElement);
    if (target) target.scrollTop += e.deltaY * (e.deltaMode === 1 ? 16 : 1);
  }
  window.Rml.wheelScroll = wheelScroll;
  document.addEventListener('wheel', e => { if (!e.defaultPrevented) wheelScroll(e); }, { passive: false });

  // ------------------------------------------------------------------ messages
  const box = $('messages');
  // the instructor's own tips are not "errors" (20/11)
  const levelName = { 0: 'Rod', 1: 'Warning', 2: 'Error', 100: 'Tip' };
  function addMessage(m) {
    const div = document.createElement('div');
    div.className = 'msg ' + (m.level === -1 ? 'info' : m.level === 100 ? 'hint' : 'l' + Math.min(m.level, 2));
    const time = document.createElement('span');
    time.className = 'time';
    const d = new Date(m.time);
    time.textContent = [d.getHours(), d.getMinutes(), d.getSeconds()].map(n => String(n).padStart(2, '0')).join(':');
    div.appendChild(time);
    div.appendChild(document.createTextNode(m.text));
    box.appendChild(div);
    while (box.childElementCount > 800) box.removeChild(box.firstElementChild);
    // the newest lesson message in its box (not the instructor's information lines)
    if (m.level !== -1) {
      const last = $('lastmsg'), wasHidden = last.classList.contains('hidden');
      last.className = 'lastmsg ' + (m.level === 100 ? 'hint' : 'l' + Math.min(m.level, 2)) + (lastOutcomeKey ? ' hidden' : '');
      $('lastlvl').textContent = m.level === 100 ? levelName[100] : levelName[Math.min(m.level, 2)];
      $('lasttext').textContent = m.text;
      if (wasHidden !== last.classList.contains('hidden')) layout();
    }
  }
  $('skipSentence').onclick = () => { if (!$('skipSentence').classList.contains('disabled')) send('skip-sentence'); };
  $('autoscroll').onclick = () => {
    follow = !follow;
    $('autoscroll').classList.toggle('on', follow);
    if (follow) box.scrollTop = box.scrollHeight;
  };

  // ------------------------------------------------------------------ status
  function setText(id, text) { const e = $(id); if (e.textContent !== text) e.textContent = text; }
  function render(s) {
    setMode(!!s.inLesson);
    // a flight saved or deleted: the logbook reads again if it is open
    if (s.flightsSaved !== lbSavedSeen) { lbSavedSeen = s.flightsSaved; if ($('tab-logbook').classList.contains('on')) loadLogbook(); }
    setText('lesson', s.lessonTitle || 'Waiting for a lesson...');
    setText('state', s.lessonTitle ? (s.awaitingFly ? 'Paused: read the briefing' : s.paused ? 'Paused' : s.state || '') : '');
    $('state').classList.toggle('paused', !!s.paused || !!s.awaitingFly);
    $('docFly').classList.toggle('hidden', !s.awaitingFly);
    $('flynote').classList.toggle('hidden', !s.awaitingFly);
    if (s.tabSeq !== lastTabSeq) {
      // a panel opened later does not jump to an old request, except while the lesson waits for "Fly"
      const fresh = lastTabSeq !== null || s.awaitingFly;
      lastTabSeq = s.tabSeq;
      const tab = s.awaitingFly ? 'docs' : s.tabRequest;
      const button = tab && document.querySelector('.tab[data-tab="' + tab + '"]');
      if (fresh && button && !button.classList.contains('on')) button.click();
    }
    setText('ap', s.autopilotMode && s.autopilotMode !== 'off' ? 'Rod flying: ' + s.autopilotMode : '');
    setText('diff', s.difficulty);
    $('skipSentence').classList.toggle('disabled', !s.currentClip || !s.running);
    $('mO').classList.toggle('on', s.marker === 1);
    $('mM').classList.toggle('on', s.marker === 2);
    $('mI').classList.toggle('on', s.marker === 3);
    document.querySelectorAll('[data-diff]').forEach(b => b.classList.toggle('selected', b.dataset.diff === s.difficulty));
    if ($('tab-fsxdiff').classList.contains('on') && progStatus && (s.runSeq !== progStatus.runSeq || s.difficulty !== progStatus.difficulty)) { progStatus = s; loadFsxDiff(); }
    if (s.runSeq !== lastRun) {
      // a new run (also the same lesson restarted): the old messages go; a panel opened later keeps what it gets
      if (lastRun !== null && s.lessonId) { clear(box); $('lasttext').textContent = ''; $('lastmsg').classList.add('hidden'); layout(); }
      lastRun = s.runSeq;
    }
    if (s.lessonId !== lastLesson) {
      lastLesson = s.lessonId;
      if (s.lessonId) { clear(box); $('lastmsg').classList.add('hidden'); }
      if ($('tab-docs').classList.contains('on')) loadDoc(true); else docFor = null;
      if ($('tab-fsxdiff').classList.contains('on')) loadFsxDiff();
      if (chartData && !chartOpen) renderCharts();
    }
    progStatus = s;
    if ($('tab-progress').classList.contains('on')) loadProgress(false);
    renderOutcome(s.outcome);
  }


  // ------------------------------------------------------------------ progression
  // the phases of the lesson (groups of script states), the one it is in, the sentence Rod is saying (22/11; the
  // skip to a later phase was removed the same evening: it broke the sense of the lesson, Skip sentence is enough)
  let progData = null, progStatus = null, progKey = null, progScrolled = null;
  async function loadProgress(force) {
    const s = progStatus || {};
    const want = (s.lessonId || '') + '|' + (s.phaseCount || 0);
    if (force || !progData || progData.key !== want) {
      try { progData = await (await fetch('/api/progression?t=' + encodeURIComponent(token), { cache: 'no-store' })).json(); } catch (e) { return; }
      progData.key = want;
      progKey = null;
    }
    renderProgress();
  }
  function renderProgress() {
    const s = progStatus || {}, body = $('progressbody');
    const running = !!s.running;
    const key = progData ? [progData.key, s.phase, running, s.currentClip, s.lastInstruction].join('|') : '';
    if (key === progKey) return;
    progKey = key;
    clear(body);
    if (!progData) return;
    const g = el('div', 'group cur');
    g.appendChild(el('div', 'gtitle', 'Progression' + (s.lessonTitle ? ': ' + s.lessonTitle : '')));
    body.appendChild(g);
    if (!progData.phases.length) { g.appendChild(el('p', 'dfintro', 'No lesson with a script is running.')); return; }
    g.appendChild(el('p', 'dfintro', 'The phases of the lesson, in the order of the script, with what Rod says in each. ' +
      '"Skip sentence" stops the sentence Rod is saying (as FSX Ctrl+] while he talks): the lesson goes on, its text stays in Messages.'));
    const grid = el('div', 'grid');
    const head = el('div', 'grow gh');
    head.appendChild(el('div', 'gc pn', '#'));
    head.appendChild(el('div', 'gc pt', 'Phase'));
    head.appendChild(el('div', 'gc pr', 'Rod says'));
    head.appendChild(el('div', 'gc pa', ''));
    grid.appendChild(head);
    let current = null;
    progData.phases.forEach(p => {
      const r = el('div', 'grow' + (p.index < s.phase ? ' past' : p.index === s.phase ? ' cur' : ''));
      r.appendChild(el('div', 'gc pn', String(p.index + 1)));
      r.appendChild(el('div', 'gc pt', p.title));
      const said = el('div', 'gc pr');
      if (!p.clips.length) said.appendChild(el('div', null, '-'));
      const now = p.index === s.phase;
      const saying = now && s.currentClip ? s.currentClip.toLowerCase() : null;
      p.clips.forEach(c => {
        // the sentence Rod is saying, in the current phase
        const line = el('div', saying && c.clip.toLowerCase() === saying ? 'saying' : null);
        line.appendChild(el('span', 'clip', c.clip));
        line.appendChild(document.createTextNode(c.note || ''));
        said.appendChild(line);
      });
      // what Rod asked last (the FSX text window): when his talk is skipped, what the lesson is waiting for
      if (now && s.lastInstruction) {
        const last = el('div', 'lastinstr');
        last.appendChild(el('b', null, 'Last instruction: '));
        last.appendChild(document.createTextNode(s.lastInstruction));
        said.appendChild(last);
      }
      r.appendChild(said);
      const act = el('div', 'gc pa');
      if (now) {
        act.appendChild(el('div', null, 'Now'));
        if (s.currentClip && running) {
          const b = el('button', 'btn small', 'Skip sentence');
          b.title = 'Rod stops the sentence he is saying (FSX Ctrl+] while he talks)';
          b.onclick = () => send('skip-sentence');
          act.appendChild(b);
        }
      }
      r.appendChild(act);
      grid.appendChild(r);
      if (now) current = r;
    });
    g.appendChild(grid);
    // the current phase in view when it changes (not at every refresh: the pilot may be reading further down)
    const pane = $('tab-progress');
    if (current && progScrolled !== progData.key + '|' + s.phase) {
      progScrolled = progData.key + '|' + s.phase;
      pane.scrollTop += current.getBoundingClientRect().top - pane.getBoundingClientRect().top - pane.clientHeight / 4;
    }
  }

  // ------------------------------------------------------------------ differences with FSX
  // what each lesson asks to do differently from FSX (the same notices appear in blue during the lesson)
  let diffData = null;
  function renderFsxDiff() {
    const body = $('fsxdiffbody');
    clear(body);
    if (!diffData) return;
    const cur = lastLesson;
    // one FSX grid per lesson: what FSX says (Rod or the on-screen text) and what to do in MSFS
    const grid = (lesson, parent) => {
      const g = el('div', 'grid');
      const head = el('div', 'grow gh');
      head.appendChild(el('div', 'gc w', 'In FSX'));
      head.appendChild(el('div', 'gc n', 'In MSFS'));
      g.appendChild(head);
      if (!lesson.items.length) {
        const r = el('div', 'grow none');
        r.appendChild(el('div', 'gc n', 'Nothing different: it works as in FSX.'));
        g.appendChild(r);
      }
      lesson.items.forEach(i => {
        const r = el('div', 'grow');
        r.appendChild(el('div', 'gc w', i.when));
        r.appendChild(el('div', 'gc n', i.notice.replace(/^In MSFS:\s*/, '')));
        g.appendChild(r);
      });
      parent.appendChild(g);
    };
    const group = (title, cls) => {
      const g = el('div', 'group' + (cls ? ' ' + cls : ''));
      g.appendChild(el('div', 'gtitle', title));
      body.appendChild(g);
      return g;
    };
    const intro = group('Differences with FSX');
    intro.appendChild(el('p', 'dfintro', 'Where something has to be done differently from FSX, the lesson shows a Tip right after the FSX text or Rod\'s sentence it refers to. First what is different in every lesson, then the Tips lesson by lesson.'));
    if (diffData.general && diffData.general.length) {
      const g = el('div', 'grid');
      const head = el('div', 'grow gh');
      head.appendChild(el('div', 'gc w', 'In every lesson'));
      head.appendChild(el('div', 'gc n', 'In MSFS'));
      g.appendChild(head);
      diffData.general.forEach(i => {
        const r = el('div', 'grow');
        r.appendChild(el('div', 'gc w', i.when));
        r.appendChild(el('div', 'gc n', i.notice));
        g.appendChild(r);
      });
      intro.appendChild(g);
    }
    for (let n = 0; n < diffData.lessons.length; n++)
      if (diffData.lessons[n].id === cur) grid(diffData.lessons[n], group('This lesson: ' + diffData.lessons[n].title, 'cur'));
    let level = null, box = null;
    diffData.lessons.forEach(l => {
      if (l.level !== level) { level = l.level; box = group(level); }
      box.appendChild(el('div', 'dflesson', l.title));
      grid(l, box);
    });
  }
  // the numbers of the Tips follow the difficulty of the run: read again for a new run or another difficulty
  let diffKey = null;
  async function loadFsxDiff() {
    const key = (progStatus ? progStatus.runSeq + '|' + progStatus.difficulty : '');
    if (key !== diffKey) { diffKey = key; diffData = null; }
    if (!diffData) {
      try { diffData = await (await fetch('/api/differences?t=' + encodeURIComponent(token), { cache: 'no-store' })).json(); } catch (e) { return; }
    }
    renderFsxDiff();
  }

  // ------------------------------------------------------------------ lesson charts (fasi finali §6)
  // the FSX charts of the local copy: the tab exists only when the setup found them (FSX Steam or the Acceleration disc)
  var chartData = null, chartOpen = null, chartZoomLevel = 1, chartDrag = null;   // var: layout() may run first
  const chartSteps = [0.5, 0.75, 1, 1.5, 2, 3, 4];
  async function loadCharts() {
    try { chartData = await (await fetch('/api/charts?t=' + encodeURIComponent(token), { cache: 'no-store' })).json(); } catch (e) { return; }
    const none = !chartData.charts.length;
    $('tabCharts').classList.toggle('hidden', none);
    if (none && $('tab-charts').classList.contains('on')) showTab(defaultTab());
    if (!chartOpen) renderCharts();
  }
  function renderCharts() {
    const body = $('chartindex');
    clear(body);
    showChartView(false);
    if (!chartData) return;
    const byId = {};
    chartData.charts.forEach(c => { byId[c.id] = c; });
    const group = (title, cls) => {
      const g = el('div', 'group' + (cls ? ' ' + cls : ''));
      g.appendChild(el('div', 'gtitle', title));
      body.appendChild(g);
      return g;
    };
    // a card per chart: the picture and its name (with the airport code where the group is not shown)
    const cards = (parent, ids, withAirport) => {
      const row = el('div', 'chartcards');
      ids.forEach(id => {
        const c = byId[id];
        if (!c) return;
        const card = el('button', 'chartcard');
        const img = el('img');
        img.src = '/charts/' + encodeURIComponent(id);
        img.alt = '';
        const thumb = el('span', 'chartthumb');
        thumb.appendChild(img);
        card.appendChild(thumb);
        const code = withAirport && /\((\w+)\)$/.exec(c.group);
        card.appendChild(el('span', 'chartcap', (code ? code[1] + ' - ' : '') + c.title));
        card.onclick = () => openChart(id);
        row.appendChild(card);
      });
      parent.appendChild(row);
    };
    const intro = group('Lesson charts');
    intro.appendChild(el('p', 'dfintro', 'The charts of the FSX lessons (Jeppesen SIMCharts of 2001, for flight simulation only). The airports of MSFS 2024 '
      + 'are today\'s: runways, frequencies and procedures can differ (Bremerton\'s runway is 02/20 in MSFS, 01/19 on the chart).'));
    const lesson = chartData.lessons.find(l => l.id === lastLesson);
    if (lesson) cards(group('This lesson: ' + lesson.title, 'cur'), lesson.charts, true);
    let current = null, ids = [];
    const flush = () => { if (current) cards(group(current), ids, false); };
    chartData.charts.forEach(c => {
      if (c.group !== current) { flush(); current = c.group; ids = []; }
      ids.push(c.id);
    });
    flush();
  }
  function showChartView(on) {
    $('chartindex').classList.toggle('hidden', on);
    $('chartview').classList.toggle('hidden', !on);
    document.querySelectorAll('#chartbar .zoomonly').forEach(b => b.classList.toggle('hidden', !on));
    if (!on) { chartOpen = null; $('chartName').textContent = ''; }
  }
  function openChart(id) {
    const c = chartData && chartData.charts.find(x => x.id === id);
    if (!c) return;
    chartOpen = id;
    chartZoomLevel = 1;
    const img = $('chartimg');
    img.onload = () => chartSize();
    img.src = '/charts/' + encodeURIComponent(id);
    $('chartName').textContent = c.title + ' - ' + c.group;
    showChartView(true);
    layout();
    $('chartview').scrollTop = 0;
    $('chartview').scrollLeft = 0;
  }
  // the zoom is relative to the width of the window (1 = the whole width), the height follows the picture
  function chartSize() {
    const view = $('chartview'), img = $('chartimg');
    const cx = (view.scrollLeft + view.clientWidth / 2) / Math.max(1, view.scrollWidth), cy = (view.scrollTop + view.clientHeight / 2) / Math.max(1, view.scrollHeight);
    const w = Math.max(50, Math.round((view.clientWidth - 2) * chartZoomLevel));
    img.style.width = w + 'px';
    if (img.naturalWidth) img.style.height = Math.round(w * img.naturalHeight / img.naturalWidth) + 'px';
    $('chartZoom').textContent = chartZoomLevel === 1 ? 'Fit width' : Math.round(chartZoomLevel * 100) + ' %';
    view.scrollLeft = Math.max(0, cx * view.scrollWidth - view.clientWidth / 2);
    view.scrollTop = Math.max(0, cy * view.scrollHeight - view.clientHeight / 2);
  }
  function chartZoom(step) {
    const i = chartSteps.indexOf(chartZoomLevel);
    chartZoomLevel = chartSteps[Math.max(0, Math.min(chartSteps.length - 1, (i < 0 ? 2 : i) + step))];
    chartSize();
  }
  $('chartBack').onclick = () => renderCharts();
  $('chartSmaller').onclick = () => chartZoom(-1);
  $('chartBigger').onclick = () => chartZoom(1);
  $('chartFit').onclick = () => { chartZoomLevel = 1; chartSize(); };
  // drag the chart to move it (the wheel scrolls it)
  $('chartview').onmousedown = e => {
    const v = $('chartview');
    chartDrag = { x: e.clientX, y: e.clientY, left: v.scrollLeft, top: v.scrollTop };
    e.preventDefault();
  };
  window.addEventListener('mousemove', e => {
    if (!chartDrag) return;
    const v = $('chartview');
    v.scrollLeft = chartDrag.left - (e.clientX - chartDrag.x);
    v.scrollTop = chartDrag.top - (e.clientY - chartDrag.y);
  });
  window.addEventListener('mouseup', () => { chartDrag = null; });

  // ------------------------------------------------------------------ end-of-lesson summary (unchanged)
  function el(tag, cls, text) { const e = document.createElement(tag); if (cls) e.className = cls; if (text != null) e.textContent = text; return e; }
  function duration(sec) { const m = Math.floor(sec / 60), s = Math.round(sec % 60); return m + ' min ' + String(s).padStart(2, '0') + ' s'; }

  function renderOutcome(o) {
    const panel = $('summary');
    const key = o ? o.title + '|' + o.durationSeconds : null;
    if (key === lastOutcomeKey) return;
    lastOutcomeKey = key;
    clear(panel);
    // the newest-message box is for the flight: the summary takes its place at the end
    $('lastmsg').classList.toggle('hidden', !!o || !$('lasttext').textContent);
    if (!o) { panel.className = 'summary hidden'; layout(); return; }
    panel.className = 'summary ' + (o.result === 'completed' || o.result === 'passed' || o.result === 'solo' ? 'ok' : o.result === 'remarks' ? '' : 'bad');
    const close = el('button', 'btn close', 'Close');
    close.onclick = () => { panel.classList.add('hidden'); layout(); };
    panel.appendChild(close);
    panel.appendChild(el('h4', null, o.title));
    panel.appendChild(el('div', 'meta', duration(o.durationSeconds) + ' - ' + o.difficulty));
    panel.appendChild(el('p', null, o.detail));
    if (o.rodLines.length) {
      panel.appendChild(el('b', null, "Rod's last words"));
      o.rodLines.forEach(l => panel.appendChild(el('blockquote', null, l)));
    }
    if (o.warnings.length) {
      panel.appendChild(el('b', null, 'Most frequent remarks'));
      const ul = el('ul');
      o.warnings.forEach(w => { const li = el('li'); li.appendChild(el('span', 'count', w.count + 'x')); li.appendChild(document.createTextNode(' ' + w.text)); ul.appendChild(li); });
      panel.appendChild(ul);
    } else if (o.result === 'completed' || o.result === 'passed') {
      panel.appendChild(el('p', null, 'No warnings: well flown!'));
    }
    const row = el('div', 'row', null), open = el('button', 'btn selected', 'Flight analysis');
    open.onclick = () => $('tabAnalysis').click();
    row.appendChild(open);
    panel.appendChild(row);
    layout();
    // show it where the pilot looks (unless he is watching the flight analysis)
    if (mission && !$('tab-analysis').classList.contains('on')) showTab('messages');
  }

  // ------------------------------------------------------------------ polling
  async function poll() {
    try {
      const r = await fetch('/api/state?t=' + encodeURIComponent(token) + '&since=' + since, { cache: 'no-store' });
      if (!r.ok) throw new Error(r.status);
      const data = await r.json();
      $('conn').classList.remove('off');
      if (data.status.lastSeq < since) { since = 0; clear(box); } // instructor restarted
      if (data.status.version !== lastVersion) { lastVersion = data.status.version; render(data.status); }
      if (window.RmlAnalysis) window.RmlAnalysis.sync(data.status);
      data.messages.forEach(m => { addMessage(m); since = Math.max(since, m.seq); });
      if (follow && data.messages.length) box.scrollTop = box.scrollHeight;
    } catch (e) {
      $('conn').classList.add('off');
    }
    setTimeout(poll, 500);
  }
  // ------------------------------------------------------------------ theme (FSX, FS2004, FS2002), chosen in the setup;
  // read again from time to time, so a new choice shows without reopening the panel. ?theme= in a browser.
  let forcedTheme = params.get('theme');
  function applyTheme(t) {
    t = t === 'fs2004' || t === 'fs2002' ? t : 'fsx';
    document.querySelectorAll('[data-theme]').forEach(b => b.classList.toggle('selected', b.dataset.theme === t));
    if (!document.body.classList.contains('theme-' + t)) {
      ['fsx', 'fs2004', 'fs2002'].forEach(x => document.body.classList.toggle('theme-' + x, x === t));
      applyNight();
      if (modeKnown) modeTitle();
      layout();
    }
  }
  function theme() {
    if (forcedTheme) { applyTheme(forcedTheme); return; }
    fetch('/api/theme', { cache: 'no-store' }).then(r => r.json()).then(d => applyTheme(d.theme)).catch(() => { /* keep the current one */ });
  }
  theme();
  setInterval(theme, 15000);
  // the theme buttons of the Commands tab: the look changes at once and is saved in settings.json
  document.querySelectorAll('[data-theme]').forEach(b => b.onclick = () => {
    applyTheme(b.dataset.theme);
    if (forcedTheme) { forcedTheme = b.dataset.theme; return; }
    fetch('/api/theme?' + new URLSearchParams({ t: token, theme: b.dataset.theme }), { method: 'POST' }).catch(() => { /* the next read shows the saved one */ });
  });

  loadUi().then(() => {
    uiLoaded = true;
    userScale = ui[scaleKey] || 1;
    $('docSize').textContent = Math.round((ui.docScale || 1) * 100) + ' %';
    applyScale();
    applyNight();
    delete ui.transparency;   // the transparency was removed (7/12)
    applyCompact();
    if (window.RmlAnalysis) window.RmlAnalysis.init(ui);
    // the first state says Mission or Control Center (setMode); until then the tab of last time, if it is there
    const tab = document.querySelector('.tab[data-tab="' + (ui.tab || 'messages') + '"]');
    if (tab) tab.onclick(); else layout();
    loadCharts();
    poll();
  });
})();
