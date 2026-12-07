// FSX Learning Center - flight analysis, as the FSX "Flight Analysis" window: the flown path seen from above with the
// airports, runways and navaids of MSFS 2024 (read by the instructor around the aircraft), the altitude profile with the
// ground and, when the lesson ended on an ILS, the glide slope cone; playback with the aircraft data on the left. Live
// during the lesson (the path grows every 2 s), on an OpenStreetMap background (tiles cached by the instructor).
// Coherent GT (MSFS panel): no replaceChildren, no ?? / ?., no <select> or range input, sizes from Rml.k().
(() => {
  'use strict';
  const token = new URLSearchParams(location.search).get('t') || '';
  const NS = 'http://www.w3.org/2000/svg';
  const $ = id => document.getElementById(id);
  const DEG = Math.PI / 180;

  let nav = null;                 // { navaids, airports }
  let track = [];                 // [{lat, lon, altFeet, seconds, heading, ias, groundFeet}]
  let dist = [];                  // cumulative distance (nm) of each track point
  let ils = null;                 // the ILS flown at the end of the lesson, with its approach segment
  let pos = 0;                    // playback position: fractional index in track
  let playing = false, lastFrame = 0, speed = 8, needsFit = true, epoch = -1, follow = true, loading = false;
  let mode = 'live', lastStatus = null, savedCount = -1; // 'live' or the id of a saved flight
  let navAt = 0, flights = [];
  let hits = [];                  // the navaids drawn on the map, for the clicks (step 8): {x, y, n}
  const clear = e => window.Rml.clear(e);
  const view = { lat0: 47.5, lon0: -122.3, cx: 0, cy: 0, ppn: 40, w: 400, h: 300 }; // centre (nm from lat0/lon0), pixels per nm
  const show = { osm: true, apt: true, vor: true, ndb: true, ils: true, labels: true };

  // ------------------------------------------------------------------ geometry (flat, nm, around lat0/lon0)
  const kx = () => 60 * Math.cos(view.lat0 * DEG);
  // Web Mercator (as the OpenStreetMap tiles), in nm at the centre latitude
  const mercY = lat => Math.log(Math.tan(Math.PI / 4 + lat * DEG / 2)) / DEG;
  const toNm = (lat, lon) => [(lon - view.lon0) * kx(), -(mercY(lat) - mercY(view.lat0)) * kx()];
  function distNm(a, b) {
    const dx = (b.lon - a.lon) * 60 * Math.cos((a.lat + b.lat) / 2 * DEG), dy = (b.lat - a.lat) * 60;
    return Math.hypot(dx, dy);
  }
  function bearing(a, b) { // true, degrees
    const dx = (b.lon - a.lon) * Math.cos((a.lat + b.lat) / 2 * DEG), dy = b.lat - a.lat;
    return (Math.atan2(dx, dy) / DEG + 360) % 360;
  }
  function offset(lat, lon, brg, nm) {
    return { lat: lat + nm * Math.cos(brg * DEG) / 60, lon: lon + nm * Math.sin(brg * DEG) / (60 * Math.cos(lat * DEG)) };
  }

  // ------------------------------------------------------------------ live path from the instructor
  const visible = () => $('tab-analysis').classList.contains('on');
  // the instructor reads the facilities of MSFS in the background when a lesson starts: asked again every 20 s
  async function navData() {
    if (nav && Date.now() - navAt < 20000) return false;
    navAt = Date.now();
    try {
      const fresh = await (await fetch('/api/navdata?t=' + encodeURIComponent(token), { cache: 'no-store' })).json();
      const changed = !nav || fresh.navaids.length !== nav.navaids.length || fresh.airports.length !== nav.airports.length;
      nav = fresh;
      return changed;
    } catch (e) { if (!nav) nav = { navaids: [], airports: [] }; return false; }
  }
  /** New points (status.trackEpoch / trackCount from the poll of app.js). */
  async function sync(status) {
    if (!status) return;
    lastStatus = status;
    if (status.flightsSaved !== savedCount) { savedCount = status.flightsSaved; refreshFlights(); }
    if (mode !== 'live') return;
    setTitle(status.inLesson && status.lessonTitle ? `Live - ${status.lessonTitle}` : status.freeFlight ? 'Live - free flight (recording)' : 'Live - waiting for a flight');
    setStats('');
    if (loading) return;
    const reset = status.trackEpoch !== epoch;
    if (!reset && status.trackCount <= track.length) {
      if (track.length && await navData() && visible()) { ils = findIls(); render(); }
      return;
    }
    loading = true;
    try {
      await navData();
      const from = reset ? 0 : track.length;
      const r = await (await fetch('/api/track?t=' + encodeURIComponent(token) + '&from=' + from, { cache: 'no-store' })).json();
      if (reset || r.epoch !== epoch) { track = []; dist = []; pos = 0; needsFit = true; epoch = r.epoch; play(false); }
      if (r.from !== track.length) return; // out of step: the next poll starts again
      const atEnd = pos >= track.length - 1.5;
      for (const p of r.points) {
        dist.push(track.length ? dist[dist.length - 1] + distNm(track[track.length - 1], p) : 0);
        track.push(p);
      }
      ils = findIls();
      if (atEnd && !playing) pos = Math.max(0, track.length - 1);
      if (visible()) {
        if (needsFit) window.RmlAnalysis.resize();
        else { if (follow) keepInView(); render(); }
      }
    } catch (e) { /* the next poll retries */ }
    finally { loading = false; }
  }
  function keepInView() {
    const p = at(pos), [x, y] = px(p.lat, p.lon), m = 40;
    if (x < m || y < m || x > view.w - m || y > view.h - m) { const [nx, ny] = toNm(p.lat, p.lon); view.cx = nx; view.cy = ny; }
  }

  // ------------------------------------------------------------------ saved flights (FlightLog)
  const fmtDate = d => new Date(d).toLocaleString([], { day: '2-digit', month: '2-digit', year: 'numeric', hour: '2-digit', minute: '2-digit' });
  const fmtDur = s => `${Math.floor(s / 60)} min`;
  function setTitle(text) { const t = $('anTitle'); if (t.textContent !== text) t.textContent = text; }
  async function refreshFlights() {
    try {
      flights = await (await fetch('/api/flights?t=' + encodeURIComponent(token), { cache: 'no-store' })).json();
      fillFlightList();
    } catch (e) { /* list stays as it is */ }
  }
  // one list, newest first: the lessons (kept 12 months) and the free flights (3 months, step 5)
  function flightLabel(f) {
    return f.kind === 'free' ? `${fmtDate(f.started)} - ${f.resultTitle} - ${fmtDur(f.durationSeconds)}` : `${fmtDate(f.started)} - ${f.title} - ${f.resultTitle}`;
  }
  // the summary of the flight under its title (free flight: distance, altitudes, speeds, landings; lesson: the outcome)
  function setStats(text) {
    const e = $('anStats');
    if (e.textContent === text) return;
    e.textContent = text;
    e.classList.toggle('hidden', !text);
    window.Rml.layout();
  }
  function fillFlightList() {
    const list = $('anFlightList');
    clear(list);
    const add = (id, text) => {
      const d = document.createElement('div');
      d.textContent = text;
      if (id === mode) d.className = 'on';
      d.onclick = () => { list.classList.add('hidden'); $('anFlightBtn').textContent = text; openFlight(id); };
      list.appendChild(d);
    };
    add('live', 'Live (current flight)');
    flights.forEach(f => add(f.id, flightLabel(f)));
  }
  async function openFlight(id) {
    play(false);
    closeRadio();
    exportMsg('');
    if (id === 'live') { mode = 'live'; epoch = -1; track = []; dist = []; fillFlightList(); sync(lastStatus); render(); return; }
    try {
      await navData();
      const f = await (await fetch('/api/flights/' + encodeURIComponent(id) + '?t=' + encodeURIComponent(token), { cache: 'no-store' })).json();
      mode = id;
      track = f.track; dist = [0];
      for (let i = 1; i < track.length; i++) dist.push(dist[i - 1] + distNm(track[i - 1], track[i]));
      ils = findIls(); pos = 0; needsFit = true;
      fillFlightList();
      setTitle(f.kind === 'free' ? `${fmtDate(f.started)} - ${f.resultTitle} - ${fmtDur(f.durationSeconds)}`
        : `${fmtDate(f.started)} - ${f.resultTitle} - ${fmtDur(f.durationSeconds)} - ${f.difficulty}`);
      setStats(f.detail || '');
      $('anTitle').title = [f.detail].concat(f.rodLines.map(l => 'Rod: ' + l), f.warnings.map(w => `${w.count}x ${w.text}`)).join('\n');
      window.RmlAnalysis.resize();
    } catch (e) { setTitle('This flight cannot be opened'); }
  }

  // ------------------------------------------------------------------ state kept by the instructor (Rml.ui)
  let ui = {};
  function saveState() {
    ui.map = { show, follow, speed, view: { lat0: view.lat0, lon0: view.lon0, cx: view.cx, cy: view.cy, ppn: view.ppn } };
    window.Rml.saveUi();
  }
  let restoredView = null;
  function init(state) {
    ui = state;
    const m = ui.map;
    if (m) {
      if (m.show) for (const key in show) if (typeof m.show[key] === 'boolean') show[key] = m.show[key];
      if (typeof m.follow === 'boolean') follow = m.follow;
      if (m.speed) speed = m.speed;
      restoredView = m.view || null;
    }
    $('anSpeed').textContent = speed + 'x';
    document.querySelectorAll('[data-show]').forEach(b => b.classList.toggle('on', show[b.dataset.show]));
    $('anFollow').classList.toggle('on', follow);
  }

  window.RmlAnalysis = {
    init,
    sync,
    /** Opens a saved flight (Logbook > Details): the list says which. */
    async open(id) {
      if (!flights.some(f => f.id === id)) await refreshFlights();
      const f = flights.find(x => x.id === id);
      $('anFlightBtn').textContent = f ? flightLabel(f) : id;
      await openFlight(id);
    },
    /** Called when the tab becomes visible or the window changes size: the map needs its real size. */
    resize() {
      if (!visible()) return;
      if (track.length && needsFit) { fit(); needsFit = track.length < 15; }
      render();
    },
  };

  // ------------------------------------------------------------------ ILS of the final approach
  function findIls() {
    if (track.length < 10) return null;
    let best = null;
    for (const n of (nav.navaids || [])) {
      if (n.kind !== 'ILS' || n.gsLat == null || n.locCourseTrue == null) continue;
      const gs = { lat: n.gsLat, lon: n.gsLon };
      const outbound = (n.locCourseTrue + 180) % 360;
      const half = Math.max(2, (n.locWidth || 5)) ;
      let first = -1, last = -1, count = 0;
      for (let i = Math.floor(track.length * 0.3); i < track.length; i++) {
        const p = track[i], d = distNm(gs, p);
        if (d > 12 || d < 0.05) continue;
        let off = Math.abs(((bearing(gs, p) - outbound + 540) % 360) - 180);
        if (off <= half) { if (first < 0) first = i; last = i; count++; }
      }
      if (count >= 5 && (!best || count > best.count)) best = { navaid: n, first, last, count };
    }
    return best;
  }

  // ------------------------------------------------------------------ view
  function fit() {
    if (!track.length) return;
    // the view the pilot left (panel closed and opened again during the same flight)
    if (restoredView && Math.abs(restoredView.lat0 - track[0].lat) < 1.5 && Math.abs(restoredView.lon0 - track[0].lon) < 2) {
      Object.assign(view, restoredView);
      view.w = size($('anMap')).w; view.h = size($('anMap')).h;
      restoredView = null;
      return;
    }
    restoredView = null;
    view.lat0 = track.reduce((a, p) => a + p.lat, 0) / track.length;
    view.lon0 = track.reduce((a, p) => a + p.lon, 0) / track.length;
    const pts = track.map(p => toNm(p.lat, p.lon));
    const xs = pts.map(p => p[0]), ys = pts.map(p => p[1]);
    const minX = Math.min(...xs), maxX = Math.max(...xs), minY = Math.min(...ys), maxY = Math.max(...ys);
    view.cx = (minX + maxX) / 2; view.cy = (minY + maxY) / 2;
    const w = size($('anMap')).w, h = size($('anMap')).h;
    view.w = w; view.h = h;
    view.ppn = Math.min(w / Math.max(maxX - minX + 2, 6), h / Math.max(maxY - minY + 2, 6));
  }
  function px(lat, lon) {
    const [x, y] = toNm(lat, lon);
    return [view.w / 2 + (x - view.cx) * view.ppn, view.h / 2 + (y - view.cy) * view.ppn];
  }

  // ------------------------------------------------------------------ drawing helpers
  let K = 1; // symbol and label scale (text size of the page)
  function size(svg) { return { w: +svg.getAttribute('width') || 300, h: +svg.getAttribute('height') || 200 }; }
  function el(tag, attrs, parent) {
    const e = document.createElementNS(NS, tag);
    for (const k in attrs) e.setAttribute(k, attrs[k]);
    if (parent) parent.appendChild(e);
    return e;
  }
  function label(g, x, y, text, color, anchor) {
    if (!show.labels) return;
    const t = el('text', { x, y, fill: color, 'font-size': 11 * K, 'text-anchor': anchor || 'start', class: 'lbl' }, g);
    t.textContent = text;
  }

  function render() { K = window.Rml.k(); renderMap(); renderProfile(); renderInfo(); }

  function renderMap() {
    const svg = $('anMap'), W = size(svg).w, H = size(svg).h;
    view.w = W; view.h = H;
    clear(svg);
    if (!track.length || !nav) {
      tiles(W, H);
      const t = el('text', { x: W / 2, y: H / 2, 'text-anchor': 'middle', class: 'lbl', fill: '#20297b', 'font-size': 14 * K }, svg);
      t.textContent = 'The path appears when a lesson or a free flight starts';
      return;
    }
    const inView = (x, y, m = 60) => x > -m && y > -m && x < W + m && y < H + m;
    tiles(W, H);
    const base = el('g', {}, svg);
    // grid every 10' as FSX (N048 30' labels)
    const grid = el('g', { class: 'grid' }, base);
    for (let lat = Math.floor(view.lat0 * 6 - 12) / 6; lat < view.lat0 + 2; lat += 1 / 6) {
      const [, y] = px(lat, view.lon0);
      if (y < 0 || y > H) continue;
      el('line', { x1: 0, y1: y, x2: W, y2: y }, grid);
      const m = Math.round((lat % 1) * 60), d = Math.floor(lat);
      label(grid, 4 * K, y - 3 * K, `N${String(d).padStart(3, '0')}° ${String(m).padStart(2, '0')}'`, '#5c6b5c');
    }
    for (let lon = Math.floor(view.lon0 * 6 - 18) / 6; lon < view.lon0 + 3; lon += 1 / 6) {
      const [x] = px(view.lat0, lon);
      if (x < 0 || x > W) continue;
      el('line', { x1: x, y1: 0, x2: x, y2: H }, grid);
      const a = -lon, d = Math.floor(a + 1e-9), m = Math.round((a - d) * 60);
      label(grid, x + 3 * K, H - 4 * K, `W${String(d).padStart(3, '0')}° ${String(m % 60).padStart(2, '0')}'`, '#5c6b5c');
    }

    hits = [];
    // ILS feathers (10 nm, as the FSX map)
    if (show.ils) for (const n of nav.navaids) {
      if (n.kind !== 'ILS' || n.locCourseTrue == null) continue;
      const from = n.gsLat != null ? { lat: n.gsLat, lon: n.gsLon } : n;
      const out = (n.locCourseTrue + 180) % 360, half = (n.locWidth || 5) / 2;
      const a = offset(from.lat, from.lon, out - half, 10), b = offset(from.lat, from.lon, out + half, 10), c = offset(from.lat, from.lon, out, 10.6);
      const p0 = px(from.lat, from.lon), pa = px(a.lat, a.lon), pb = px(b.lat, b.lon), pc = px(c.lat, c.lon);
      if (!inView(...p0, 400)) continue;
      const used = ils && ils.navaid === n;
      el('polygon', { points: [p0, pa, pc, pb].map(p => p.join(',')).join(' '), class: used ? 'ils used' : 'ils' }, base);
      el('line', { x1: p0[0], y1: p0[1], x2: pc[0], y2: pc[1], class: used ? 'ilsc used' : 'ilsc' }, base);
      label(base, pc[0] + 4 * K, pc[1], `${n.ident} ${n.freq.toFixed(2)}${n.runway ? ' ' + n.runway : ''}`, '#b0108c');
      hits.push({ x: pc[0], y: pc[1], n }, { x: p0[0], y: p0[1], n });
    }
    // runways and airports
    if (show.apt) for (const a of nav.airports) {
      const [ax, ay] = px(a.lat, a.lon);
      if (!inView(ax, ay)) continue;
      const big = a.runways.some(r => r.lengthM >= 1000 && !r.water);
      if (view.ppn < 8 && !big) continue;
      if (!a.runways.some(r => !r.water)) continue; // seaplane bases
      for (const r of a.runways) {
        if (r.water) continue;
        const half = r.lengthM / 1852 / 2;
        const e1 = offset(r.lat, r.lon, r.headingTrue, half), e2 = offset(r.lat, r.lon, r.headingTrue + 180, half);
        const p1 = px(e1.lat, e1.lon), p2 = px(e2.lat, e2.lon);
        el('line', { x1: p1[0], y1: p1[1], x2: p2[0], y2: p2[1], class: 'rwy', 'stroke-width': Math.max(2, r.widthM / 1852 * view.ppn) }, base);
      }
      if (view.ppn >= 8 || big) {
        el('circle', { cx: ax, cy: ay, r: 9 * K, class: 'apt' }, base);
        label(base, ax + 11 * K, ay - 6 * K, a.name ? `${a.name} (${a.icao})` : a.icao, '#b0108c');
      }
    }
    // navaids
    for (const n of nav.navaids) {
      const [x, y] = px(n.lat, n.lon);
      if (!inView(x, y)) continue;
      if (n.kind === 'VOR' && show.vor) {
        const r = 7 * K, pts = [];
        for (let i = 0; i < 6; i++) pts.push([x + r * Math.cos((60 * i) * DEG), y + r * Math.sin((60 * i) * DEG)].join(','));
        el('polygon', { points: pts.join(' '), class: 'vor' }, base);
        if (n.dme) el('rect', { x: x - 9 * K, y: y - 8 * K, width: 18 * K, height: 16 * K, class: 'vor' }, base);
        el('circle', { cx: x, cy: y, r: 1.5 * K, class: 'vordot' }, base);
        label(base, x + 11 * K, y + 4 * K, `${n.ident} ${n.freq.toFixed(2)}`, '#1d6f7d');
        hits.push({ x, y, n });
      } else if (n.kind === 'NDB' && show.ndb) {
        el('circle', { cx: x, cy: y, r: 8 * K, class: 'ndb' }, base);
        el('circle', { cx: x, cy: y, r: 4 * K, class: 'ndb' }, base);
        el('circle', { cx: x, cy: y, r: 1.5 * K, class: 'ndbdot' }, base);
        label(base, x + 10 * K, y - 6 * K, `${n.ident} ${n.freq.toFixed(0)}`, '#8b2252');
        hits.push({ x, y, n });
      }
    }

    // the flown path (red, as FSX), the start chevron and the aircraft
    const pts = track.map(p => px(p.lat, p.lon));
    el('polyline', { points: pts.map(p => p.join(',')).join(' '), class: 'path' }, svg);
    const s = pts[0], sb = track.length > 1 ? bearing(track[0], track[1]) : 0;
    el('path', { d: 'M-6,7 L0,-7 L6,7', class: 'start', transform: `translate(${s[0]},${s[1]}) rotate(${sb}) scale(${K})` }, svg);
    const plane = el('g', { id: 'anPlane' }, svg);
    el('path', { d: 'M0,-10 L1.6,-3 L10,1 L10,3 L1.6,1.5 L1.2,7 L4,9 L4,10.5 L0,9.5 L-4,10.5 L-4,9 L-1.2,7 L-1.6,1.5 L-10,3 L-10,1 L-1.6,-3 Z', class: 'plane' }, plane);
    placePlane();
    if (show.osm) {
      const a = el('text', { x: W - 4, y: H - 4, 'text-anchor': 'end', class: 'osm', 'font-size': 10 * K }, svg);
      a.textContent = '© OpenStreetMap contributors';
    }
  }

  // OpenStreetMap tiles (Web Mercator, 256 px) at the zoom closest to the map scale, as HTML images under the SVG
  // (an SVG <image> is not drawn by Coherent GT). The images are kept between drawings so the map does not flicker.
  const tileImgs = {};
  function tiles(W, H) {
    const layer = $('anTiles');
    const used = {};
    if (show.osm && track.length) {
      const mPerPx = 1852 / view.ppn;
      const z = Math.max(3, Math.min(17, Math.round(Math.log2(156543.03 * Math.cos(view.lat0 * DEG) / mPerPx))));
      const n = Math.pow(2, z);
      const tileX = lon => (lon + 180) / 360 * n;
      const tileY = lat => (1 - Math.log(Math.tan(lat * DEG) + 1 / Math.cos(lat * DEG)) / Math.PI) / 2 * n;
      const lonOf = x => x / n * 360 - 180;
      const latOf = y => Math.atan(Math.sinh(Math.PI * (1 - 2 * y / n))) / DEG;
      const nmToLatLon = (x, y) => {
        const lon = view.lon0 + x / kx();
        const my = mercY(view.lat0) - y / kx();
        return { lat: (2 * Math.atan(Math.exp(my * DEG)) - Math.PI / 2) / DEG, lon };
      };
      const tl = nmToLatLon(view.cx - W / 2 / view.ppn, view.cy - H / 2 / view.ppn);
      const br = nmToLatLon(view.cx + W / 2 / view.ppn, view.cy + H / 2 / view.ppn);
      const x0 = Math.floor(tileX(tl.lon)), x1 = Math.floor(tileX(br.lon)), y0 = Math.floor(tileY(tl.lat)), y1 = Math.floor(tileY(br.lat));
      if ((x1 - x0 + 1) * (y1 - y0 + 1) <= 80)
        for (let x = x0; x <= x1; x++) for (let y = y0; y <= y1; y++) {
          if (x < 0 || y < 0 || x >= n || y >= n) continue;
          const key = z + '/' + x + '/' + y;
          let img = tileImgs[key];
          if (!img) {
            img = document.createElement('img');
            img.src = '/tiles/' + key + '?t=' + encodeURIComponent(token);
            img.draggable = false;
            tileImgs[key] = img;
          }
          const a = px(latOf(y), lonOf(x)), b = px(latOf(y + 1), lonOf(x + 1));
          img.style.left = a[0].toFixed(1) + 'px'; img.style.top = a[1].toFixed(1) + 'px';
          img.style.width = (b[0] - a[0] + 0.5).toFixed(1) + 'px'; img.style.height = (b[1] - a[1] + 0.5).toFixed(1) + 'px';
          if (img.parentNode !== layer) layer.appendChild(img);
          used[key] = true;
        }
    }
    for (const key in tileImgs) if (!used[key] && tileImgs[key].parentNode === layer) layer.removeChild(tileImgs[key]);
  }

  function at(i) {
    const a = track[Math.floor(i)], b = track[Math.min(track.length - 1, Math.floor(i) + 1)], f = i - Math.floor(i);
    const mix = (x, y) => x + (y - x) * f;
    return {
      lat: mix(a.lat, b.lat), lon: mix(a.lon, b.lon), altFeet: mix(a.altFeet, b.altFeet), seconds: mix(a.seconds, b.seconds),
      heading: a.heading, ias: mix(a.ias, b.ias), groundFeet: mix(a.groundFeet, b.groundFeet), dist: mix(dist[Math.floor(i)], dist[Math.min(track.length - 1, Math.floor(i) + 1)]),
      brg: a === b ? (Math.floor(i) > 0 ? bearing(track[Math.floor(i) - 1], a) : 0) : bearing(a, b),
    };
  }
  function placePlane() {
    const g = $('anPlane');
    if (!g || !track.length) return;
    const p = at(pos), [x, y] = px(p.lat, p.lon);
    g.setAttribute('transform', `translate(${x},${y}) rotate(${p.brg}) scale(${K * 1.2})`);
  }

  // ------------------------------------------------------------------ altitude profile
  let prof = null; // scales of the last profile drawing
  function renderProfile() {
    const svg = $('anProfile'), W = size(svg).w, H = size(svg).h;
    clear(svg);
    if (!track.length) return;
    const left = 48 * K, right = 10 * K, top = 8 * K, bottom = 18 * K;
    const total = Math.max(dist[dist.length - 1], 1);
    const altMax = Math.max(...track.map(p => p.altFeet), 500);
    const step = altMax > 6000 ? 2000 : altMax > 2500 ? 1000 : 500;
    const top_ = Math.ceil((altMax + step * 0.3) / step) * step;
    const X = d => left + d / total * (W - left - right), Y = a => H - bottom - Math.max(0, a) / top_ * (H - top - bottom);
    prof = { X, Y, total, left, right, W };
    const g = el('g', { class: 'pgrid' }, svg);
    for (let a = 0; a <= top_; a += step) {
      el('line', { x1: left, y1: Y(a), x2: W - right, y2: Y(a) }, g);
      const t = el('text', { x: left - 4 * K, y: Y(a) + 4 * K, 'text-anchor': 'end', class: 'plbl', 'font-size': 10 * K }, g); t.textContent = `${a} ft`;
    }
    const dstep = total > 40 ? 10 : total > 15 ? 5 : total > 6 ? 2 : 1;
    for (let d = 0; d <= total; d += dstep) {
      el('line', { x1: X(d), y1: top, x2: X(d), y2: H - bottom }, g);
      const t = el('text', { x: X(d), y: H - 4 * K, 'text-anchor': 'middle', class: 'plbl', 'font-size': 10 * K }, g); t.textContent = `${d} mi`;
    }
    // glide slope cone of the ILS flown at the end (centre line and ±0.7°, full scale of the FSX needle)
    if (ils) {
      const n = ils.navaid, gsFt = (n.gsAltM || 0) / 0.3048, pitch = n.gsPitch || 3;
      const upper = [], lower = [], centre = [];
      for (let i = ils.first; i <= ils.last; i++) {
        const dFt = distNm({ lat: n.gsLat, lon: n.gsLon }, track[i]) * 6076.1;
        upper.push([X(dist[i]), Y(gsFt + Math.tan((pitch + 0.7) * DEG) * dFt)]);
        lower.push([X(dist[i]), Y(gsFt + Math.tan(Math.max(0.3, pitch - 0.7) * DEG) * dFt)]);
        centre.push([X(dist[i]), Y(gsFt + Math.tan(pitch * DEG) * dFt)]);
      }
      el('polygon', { points: upper.concat(lower.reverse()).map(p => p.join(',')).join(' '), class: 'cone' }, svg);
      el('polyline', { points: centre.map(p => p.join(',')).join(' '), class: 'conec' }, svg);
      const t = el('text', { x: upper[0][0] + 4 * K, y: Math.max(top + 10 * K, upper[0][1] - 4 * K), class: 'plbl ilslbl', 'font-size': 10 * K }, svg);
      t.textContent = `${n.ident} ${n.runway || ''} GS ${pitch}°`;
    }
    // ground (orange) and the flown altitude (red)
    el('polyline', { points: track.map((p, i) => `${X(dist[i])},${Y(p.groundFeet)}`).join(' '), class: 'ground' }, svg);
    el('polyline', { points: track.map((p, i) => `${X(dist[i])},${Y(p.altFeet)}`).join(' '), class: 'palt' }, svg);
    el('rect', { id: 'anCursor', x: 0, y: top, width: 4 * K, height: H - top - bottom, class: 'cursor' }, svg);
    placeCursor();
  }
  function placeCursor() {
    const c = $('anCursor');
    if (!c || !prof) return;
    c.setAttribute('x', prof.X(at(pos).dist) - 2 * K);
  }

  // ------------------------------------------------------------------ data on the left (as FSX)
  function dm(v, pos_, neg) {
    const h = v >= 0 ? pos_ : neg, a = Math.abs(v), d = Math.floor(a), m = (a - d) * 60;
    return `${h}${d}° ${m.toFixed(2).padStart(5, '0')}'`;
  }
  function renderInfo() {
    if (!track.length) return;
    const p = at(pos);
    $('anLat').textContent = dm(p.lat, 'N', 'S');
    $('anLon').textContent = dm(p.lon, 'E', 'W');
    $('anAlt').textContent = (p.altFeet >= 0 ? '+' : '') + Math.round(p.altFeet) + ' ft';
    $('anHdg').textContent = String(Math.round(p.heading) % 360).padStart(3, '0') + '°';
    $('anIas').textContent = Math.round(p.ias) + ' kt';
    const s = Math.round(p.seconds);
    $('anTime').textContent = `${Math.floor(s / 60)}:${String(s % 60).padStart(2, '0')}`;
    // the slider (a div: no range input in Coherent GT)
    const f = track.length > 1 ? pos / (track.length - 1) : 0;
    $('anSliderFill').style.width = (f * 100).toFixed(2) + '%';
    $('anSliderKnob').style.left = (f * 100).toFixed(2) + '%';
  }
  function seek(i) {
    pos = Math.max(0, Math.min(track.length - 1, i));
    placePlane(); placeCursor(); renderInfo();
  }

  // ------------------------------------------------------------------ playback
  function frame(t) {
    if (!playing) return;
    const dt = lastFrame ? (t - lastFrame) / 1000 : 0;
    lastFrame = t;
    // advance by simulated seconds: the points are about 2 s apart
    const i = Math.floor(pos), a = track[i], b = track[Math.min(track.length - 1, i + 1)];
    const span = Math.max(0.5, b.seconds - a.seconds);
    let next = pos + dt * speed / span;
    if (next >= track.length - 1) { next = track.length - 1; playing = false; $('anPlay').classList.remove('on'); }
    seek(next);
    if (playing) requestAnimationFrame(frame);
  }
  function play(on) {
    playing = on && track.length > 1;
    if (playing && pos >= track.length - 1) pos = 0;
    $('anPlay').classList.toggle('on', playing);
    lastFrame = 0;
    if (playing) requestAnimationFrame(frame);
  }

  // ------------------------------------------------------------------ radios from the map (step 8, 7/12)
  // As the map of FSX: a click on a VOR, an ILS (its antenna or the end of its feather) or an NDB shows it, and in the live
  // flight tunes NAV1, NAV2 or the ADF. An ILS also puts its course on the OBS/CDI (magnetic, from the variation of MSFS).
  let radioNav = null;
  function closeRadio() { radioNav = null; $('anRadio').classList.add('hidden'); }
  const canTune = () => mode === 'live' && lastStatus && (lastStatus.inLesson || lastStatus.freeFlight);
  function radioClick(mx, my) {
    let best = null, bestD = 14 * K;
    for (const h of hits) { const d = Math.hypot(h.x - mx, h.y - my); if (d <= bestD) { best = h; bestD = d; } }
    if (!best) { closeRadio(); return; }
    const n = best.n;
    radioNav = n;
    const mhz = n.kind !== 'NDB';
    $('anRadioTitle').textContent = `${n.kind} ${n.ident}`;
    $('anRadioInfo').textContent = mhz
      ? `${n.freq.toFixed(2)} MHz${n.dme ? ', DME' : ''}${n.kind === 'ILS' && n.runway ? ', runway ' + n.runway : ''}`
      : `${n.freq.toFixed(n.freq % 1 ? 1 : 0)} kHz`;
    $('anRadioMsg').textContent = canTune() ? (n.kind === 'ILS' ? 'The course goes on the OBS too. Set the CDI to NAV/VLOC to fly it.' : '')
      : 'The radios can be tuned from the map in the live flight.';
    const box = $('anRadioBtns');
    clear(box);
    if (canTune()) (mhz ? ['nav1', 'nav2'] : ['adf']).forEach(r => {
      const b = document.createElement('button');
      b.className = 'btn';
      b.textContent = 'Tune ' + r.toUpperCase();
      b.onclick = () => tune(r);
      box.appendChild(b);
    });
    const p = $('anRadio');
    p.classList.remove('hidden');
    // next to the navaid, inside the map
    const w = p.offsetWidth, h = p.offsetHeight;
    p.style.left = Math.max(4, Math.min(view.w - w - 4, best.x + 14 * K)) + 'px';
    p.style.top = Math.max(4, Math.min(view.h - h - 4, best.y - h / 2)) + 'px';
  }
  async function tune(radio) {
    const n = radioNav;
    if (!n || !canTune()) return;
    const parts = [radio, radio === 'adf' ? String(n.freq) : n.freq.toFixed(2)];
    if (n.kind === 'ILS' && n.locCourseTrue != null) parts.push(n.locCourseTrue.toFixed(1));
    try {
      await fetch('/api/command?' + new URLSearchParams({ t: token, name: 'radio', value: parts.join('|') }), { method: 'POST' });
      $('anRadioMsg').textContent = `${radio.toUpperCase()}: ${n.ident} ${radio === 'adf' ? n.freq + ' kHz' : n.freq.toFixed(2) + ' MHz'} sent to the aircraft.`;
    } catch (e) { $('anRadioMsg').textContent = 'Not sent: the instructor does not answer.'; }
  }

  // ------------------------------------------------------------------ export of a saved flight (step 9, 7/12)
  // GPX, KML or the printable summary (PDF) in Documents\FSX Learning Center\Flights; the live flight is exported once saved.
  function exportMsg(text) {
    const e = $('anExportMsg');
    if (e.textContent === text) return;
    e.textContent = text;
    e.classList.toggle('hidden', !text);
    window.Rml.layout();
  }
  async function exportFlight(format) {
    $('anExportList').classList.add('hidden');
    if (mode === 'live') { exportMsg('Choose a saved flight in the list: the current one is exported when it is saved (end of the lesson or of the free flight).'); return; }
    exportMsg('Saving...');
    try {
      const r = await (await fetch('/api/export?' + new URLSearchParams({ t: token, id: mode, format }), { method: 'POST' })).json();
      exportMsg(r.path ? 'Saved: ' + r.path : 'Not saved: ' + (r.error || 'error'));
    } catch (e) { exportMsg('Not saved: the instructor does not answer.'); }
  }

  // ------------------------------------------------------------------ controls
  function zoom(f, cx, cy) {
    const box = { width: view.w, height: view.h };
    if (cx == null) { cx = box.width / 2; cy = box.height / 2; }
    // keep the point under the mouse in place
    const nx = view.cx + (cx - box.width / 2) / view.ppn, ny = view.cy + (cy - box.height / 2) / view.ppn;
    view.ppn = Math.max(1, Math.min(2000, view.ppn * f));
    view.cx = nx - (cx - box.width / 2) / view.ppn; view.cy = ny - (cy - box.height / 2) / view.ppn;
    renderMap();
    saveState();
  }
  function wire() {
    $('anZoomIn').onclick = () => zoom(1.5);
    $('anZoomOut').onclick = () => zoom(1 / 1.5);
    $('anCenter').onclick = () => { if (!track.length) return; const p = at(pos), [x, y] = toNm(p.lat, p.lon); view.cx = x; view.cy = y; renderMap(); saveState(); };
    $('anFit').onclick = () => { restoredView = null; fit(); renderMap(); saveState(); };
    document.querySelectorAll('[data-show]').forEach(b => {
      b.classList.toggle('on', show[b.dataset.show]);
      b.onclick = () => { show[b.dataset.show] = !show[b.dataset.show]; b.classList.toggle('on', show[b.dataset.show]); renderMap(); saveState(); };
    });
    $('anPlay').onclick = () => play(!playing);
    $('anFlightBtn').onclick = () => { $('anExportList').classList.add('hidden'); $('anFlightList').classList.toggle('hidden'); fillFlightList(); };
    $('anExportBtn').onclick = () => { $('anFlightList').classList.add('hidden'); $('anExportList').classList.toggle('hidden'); };
    document.querySelectorAll('[data-export]').forEach(d => { d.onclick = () => exportFlight(d.dataset.export); });
    $('anFollow').classList.toggle('on', follow);
    $('anFollow').onclick = () => { follow = !follow; $('anFollow').classList.toggle('on', follow); if (follow && track.length) { seek(track.length - 1); keepInView(); renderMap(); } saveState(); };
    $('anStop').onclick = () => { play(false); seek(0); };
    $('anBack').onclick = () => seek(pos - 15);
    $('anFwd').onclick = () => seek(pos + 15);
    const speeds = [1, 2, 4, 8, 16, 32];
    $('anSpeed').onclick = () => { speed = speeds[(speeds.indexOf(speed) + 1) % speeds.length]; $('anSpeed').textContent = speed + 'x'; saveState(); };
    // slider: click or drag
    let sliding = false;
    const slideTo = e => {
      const r = $('anSlider').getBoundingClientRect();
      if (!track.length || r.width <= 0) return;
      seek(Math.max(0, Math.min(1, (e.clientX - r.left) / r.width)) * (track.length - 1));
    };
    $('anSlider').addEventListener('mousedown', e => { sliding = true; play(false); slideTo(e); });
    window.addEventListener('mousemove', e => { if (sliding) slideTo(e); });
    window.addEventListener('mouseup', () => { sliding = false; });
    const map = $('anMap');
    map.addEventListener('wheel', e => {
      e.preventDefault();
      const r = map.getBoundingClientRect();
      zoom(e.deltaY < 0 ? 1.25 : 0.8, e.clientX - r.left, e.clientY - r.top);
    }, { passive: false });
    let drag = null;
    map.addEventListener('mousedown', e => { drag = { x: e.clientX, y: e.clientY, cx: view.cx, cy: view.cy, moved: false }; });
    window.addEventListener('mousemove', e => {
      if (!drag) return;
      if (!drag.moved && Math.hypot(e.clientX - drag.x, e.clientY - drag.y) < 4) return;   // a click, not a drag
      if (!drag.moved) closeRadio();
      drag.moved = true;
      view.cx = drag.cx - (e.clientX - drag.x) / view.ppn; view.cy = drag.cy - (e.clientY - drag.y) / view.ppn;
      renderMap();
    });
    window.addEventListener('mouseup', e => {
      if (drag && !drag.moved) { const r = map.getBoundingClientRect(); radioClick(e.clientX - r.left, e.clientY - r.top); }
      else if (drag) saveState();
      drag = null;
    });
    $('anRadioClose').onclick = closeRadio;
    $('anProfile').addEventListener('click', e => {
      if (!prof || !track.length) return;
      const r = $('anProfile').getBoundingClientRect();
      const d = (e.clientX - r.left - prof.left) / (prof.W - prof.left - prof.right) * prof.total;
      let i = 0;
      while (i < dist.length - 1 && dist[i + 1] < d) i++;
      play(false); seek(i);
    });
  }
  wire();
})();
