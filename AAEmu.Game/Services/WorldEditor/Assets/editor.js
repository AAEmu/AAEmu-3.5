import * as THREE from './three.module.min.js';
import { TransformControls } from './TransformControls.js';
import { mergeGeometries } from './BufferGeometryUtils.js';

// World (game) coordinates: X east, Y north, Z up.  three.js: x = X, y = Z (up), z = -Y.
// Game yaw: forward = (-sin yaw, cos yaw), i.e. 0 = north, counter-clockwise from above. With z = -Y and the
// "nose" on local -Z, three's rotation.y is exactly the game yaw (radians).
const toThree = (x, y, z) => new THREE.Vector3(x, z, -y);
const $ = id => document.getElementById(id);

const COLORS = { enemy: 0xd8453f, guard: 0xe08a2e, friendly: 0x4fb35a, doodad: 0x4a90e8, player: 0xf2d24b, removed: 0x6a6670 };
const SKY = 0x9fb3c4;

// ---------- Renderer, scene, camera ----------
const host = $('view');
const renderer = new THREE.WebGLRenderer({ antialias: true });
renderer.setPixelRatio(Math.min(window.devicePixelRatio, 2));
host.appendChild(renderer.domElement);
const scene = new THREE.Scene();
scene.background = new THREE.Color(SKY);
scene.fog = new THREE.Fog(SKY, 900, 2600);
const camera = new THREE.PerspectiveCamera(60, 1, 0.5, 6000);
camera.rotation.order = 'YXZ';
scene.add(new THREE.HemisphereLight(0xdfe8f0, 0x3a3226, 1.1));
const sun = new THREE.DirectionalLight(0xfff1dc, 1.6);
sun.position.set(0.6, 1, 0.35);
scene.add(sun);

function resize() {
  const w = host.clientWidth, h = host.clientHeight;
  renderer.setSize(w, h, false);
  camera.aspect = w / h;
  camera.updateProjectionMatrix();
}
window.addEventListener('resize', resize);
resize();

// ---------- World info and zone grid ----------
let info = null, zoneGrid = null, zoneW = 0, zoneH = 0, zoneNames = {};
const zoneAt = (x, y) => {
  if (!zoneGrid) return 0;
  const rx = Math.floor(x / info.regionSize), ry = Math.floor(y / info.regionSize);
  if (rx < 0 || ry < 0 || rx >= zoneW || ry >= zoneH) return 0;
  return zoneGrid[ry * zoneW + rx];
};

// ---------- Terrain ----------
const STEP = 8, LOAD_RADIUS = 2, UNLOAD_RADIUS = 3;
const terrain = new Map();
const terrainGroup = new THREE.Group();
scene.add(terrainGroup);
const terrainMat = new THREE.MeshLambertMaterial({ vertexColors: true });
let loadingCells = 0;
let showBorders = true;

const cSand = new THREE.Color(0xc9b98a), cGrass = new THREE.Color(0x5f7d3a), cGrassDry = new THREE.Color(0x9a8a4c),
      cRock = new THREE.Color(0x77716a), cSnow = new THREE.Color(0xe8ecef), cBorder = new THREE.Color(0xf0c060), cSea = new THREE.Color(0x4f6a55);

async function loadCell(cx, cy) {
  const key = `${cx}_${cy}`;
  terrain.set(key, null);
  loadingCells++;
  try {
    const res = await fetch(`/api/terrain?cx=${cx}&cy=${cy}&step=${STEP}`);
    if (!res.ok) return;
    const heights = new Float32Array(await res.arrayBuffer());
    if (!terrain.has(key)) return;
    const mesh = buildCell(cx, cy, heights);
    if (mesh) { terrainGroup.add(mesh); terrain.set(key, mesh); }
  } catch (e) {
    terrain.delete(key);
  } finally {
    loadingCells--;
  }
}

function buildCell(cx, cy, h) {
  const n = info.cellSize / STEP + 1;
  const baseX = cx * info.cellSize, baseY = cy * info.cellSize;
  const pos = new Float32Array(n * n * 3);
  const col = new Float32Array(n * n * 3);
  let any = false;
  for (let j = 0; j < n; j++) for (let i = 0; i < n; i++) {
    const k = j * n + i, x = baseX + i * STEP, y = baseY + j * STEP;
    let z = h[k];
    if (Number.isNaN(z)) z = info.oceanLevel - 40; else any = true;
    pos[k * 3] = x; pos[k * 3 + 1] = z; pos[k * 3 + 2] = -y;
  }
  if (!any) return null;
  const idx = [];
  for (let j = 0; j < n - 1; j++) for (let i = 0; i < n - 1; i++) {
    const a = j * n + i, b = a + 1, c = a + n, d = c + 1;
    if (Number.isNaN(h[a]) || Number.isNaN(h[b]) || Number.isNaN(h[c]) || Number.isNaN(h[d])) continue;
    idx.push(a, b, c, b, d, c);   // counter-clockwise seen from above, so the faces point up
  }
  const geo = new THREE.BufferGeometry();
  geo.setAttribute('position', new THREE.BufferAttribute(pos, 3));
  geo.setIndex(idx);
  geo.computeVertexNormals();
  const nrm = geo.getAttribute('normal');
  const c = new THREE.Color();
  for (let j = 0; j < n; j++) for (let i = 0; i < n; i++) {
    const k = j * n + i, x = baseX + i * STEP, y = baseY + j * STEP, z = pos[k * 3 + 1];
    const up = nrm.getY(k), above = z - info.oceanLevel;
    if (above < 0) c.copy(cSea);
    else if (above < 3) c.copy(cSand);
    else {
      c.copy(cGrass).lerp(cGrassDry, Math.min(1, Math.max(0, (above - 40) / 260)));
      if (up < 0.8) c.lerp(cRock, Math.min(1, (0.8 - up) / 0.25));
      if (above > 700) c.lerp(cSnow, Math.min(1, (above - 700) / 200));
    }
    const zk = zoneAt(x, y);
    if (zk) { const t = ((zk * 2654435761) >>> 0) / 4294967296; c.offsetHSL((t - 0.5) * 0.04, 0, (t - 0.5) * 0.05); }
    if (showBorders && zk && (zoneAt(x + STEP, y) !== zk || zoneAt(x, y + STEP) !== zk || zoneAt(x - STEP, y) !== zk || zoneAt(x, y - STEP) !== zk)) c.copy(cBorder);
    col[k * 3] = c.r; col[k * 3 + 1] = c.g; col[k * 3 + 2] = c.b;
  }
  geo.setAttribute('color', new THREE.BufferAttribute(col, 3));
  const mesh = new THREE.Mesh(geo, terrainMat);
  mesh.userData.cell = [cx, cy];
  return mesh;
}

function updateTerrain() {
  if (!info) return;
  const gx = camera.position.x, gy = -camera.position.z;
  const ccx = Math.floor(gx / info.cellSize), ccy = Math.floor(gy / info.cellSize);
  for (const [key, mesh] of terrain) {
    const [x, y] = key.split('_').map(Number);
    if (Math.abs(x - ccx) > UNLOAD_RADIUS || Math.abs(y - ccy) > UNLOAD_RADIUS) {
      if (mesh) { terrainGroup.remove(mesh); mesh.geometry.dispose(); }
      terrain.delete(key);
    }
  }
  const wanted = [];
  for (let dy = -LOAD_RADIUS; dy <= LOAD_RADIUS; dy++) for (let dx = -LOAD_RADIUS; dx <= LOAD_RADIUS; dx++) {
    const x = ccx + dx, y = ccy + dy;
    if (x < 0 || y < 0 || x >= info.cellX || y >= info.cellY || terrain.has(`${x}_${y}`)) continue;
    wanted.push([dx * dx + dy * dy, x, y]);
  }
  wanted.sort((a, b) => a[0] - b[0]);
  for (const [, x, y] of wanted.slice(0, Math.max(0, 3 - loadingCells))) loadCell(x, y);
}

function rebuildTerrainColors() {
  for (const [key, mesh] of terrain) {
    if (!mesh) continue;
    terrainGroup.remove(mesh); mesh.geometry.dispose(); terrain.delete(key);
  }
}

// ---------- Water ----------
const water = new THREE.Mesh(new THREE.PlaneGeometry(8000, 8000),
  new THREE.MeshLambertMaterial({ color: 0x2d6f9e, transparent: true, opacity: 0.55, depthWrite: false }));
water.rotation.x = -Math.PI / 2;
scene.add(water);

// ---------- Spawns (instanced cubes) ----------
// NPC cube with a small "nose" on its front (local -Z) so you can see which way it faces
const npcBody = new THREE.BoxGeometry(1.2, 2.0, 1.2); npcBody.translate(0, 1.0, 0);
const npcNose = new THREE.BoxGeometry(0.5, 0.35, 0.5); npcNose.translate(0, 1.55, -0.8);
const npcGeo = mergeGeometries([npcBody, npcNose]);
const doodadBody = new THREE.BoxGeometry(0.9, 0.9, 0.9); doodadBody.translate(0, 0.45, 0);
const doodadNose = new THREE.BoxGeometry(0.3, 0.25, 0.3); doodadNose.translate(0, 0.6, -0.55);
const doodadGeo = mergeGeometries([doodadBody, doodadNose]);
const playerGeo = new THREE.BoxGeometry(1.0, 2.3, 1.0); playerGeo.translate(0, 1.15, 0);
const layers = {};   // kind -> { mesh, items }
let spawnData = { npcs: [], doodads: [], npcTotal: 0, doodadTotal: 0 };
let players = [];
const playerMeshes = new THREE.Group();
scene.add(playerMeshes);
const dummy = new THREE.Object3D();

const spawnKey = s => `${s.type}:${s.id}:${s.unitId}`;
function filterOn(kind) {
  return { enemy: $('fEnemy'), guard: $('fGuard'), friendly: $('fFriendly'), doodad: $('fDoodad'), removedNpc: $('fRemoved'), removedDoodad: $('fRemoved') }[kind].checked;
}

function rebuildSpawns() {
  for (const k of Object.keys(layers)) { scene.remove(layers[k].mesh); layers[k].mesh.dispose(); delete layers[k]; }
  const groups = { enemy: [], guard: [], friendly: [], doodad: [], removedNpc: [], removedDoodad: [] };
  for (const s of spawnData.npcs) (s.removed ? groups.removedNpc : (groups[s.kind] || groups.friendly)).push(s);
  for (const s of spawnData.doodads) (s.removed ? groups.removedDoodad : groups.doodad).push(s);
  let shown = 0;
  for (const [kind, items] of Object.entries(groups)) {
    if (!items.length || !filterOn(kind)) continue;
    const isRemoved = kind.startsWith('removed');
    const mat = new THREE.MeshLambertMaterial({ color: isRemoved ? COLORS.removed : COLORS[kind], transparent: isRemoved, opacity: isRemoved ? 0.45 : 1 });
    const mesh = new THREE.InstancedMesh(kind === 'doodad' || kind === 'removedDoodad' ? doodadGeo : npcGeo, mat, items.length);
    items.forEach((s, i) => {
      // hide the cube being dragged; the gizmo proxy shows it instead
      if (dragging && selected && spawnKey(s) === spawnKey(selected.data)) { dummy.scale.set(0, 0, 0); }
      else dummy.scale.setScalar(s.scale || 1);   // size set in the editor
      dummy.position.copy(toThree(s.x, s.y, s.z));
      dummy.rotation.set(0, s.yaw * Math.PI / 180, 0);
      dummy.updateMatrix();
      mesh.setMatrixAt(i, dummy.matrix);
    });
    dummy.scale.set(1, 1, 1);
    mesh.instanceMatrix.needsUpdate = true;
    mesh.computeBoundingSphere();
    mesh.userData.kind = kind;
    scene.add(mesh);
    layers[kind] = { mesh, items };
    shown += items.length;
  }
  $('sSpawns').textContent = `${shown.toLocaleString()} shown · ${spawnData.npcTotal.toLocaleString()} NPC + ${spawnData.doodadTotal.toLocaleString()} object spawns in the world`;
  rebuildModels();
  refreshSelectionVisuals();
}

// ---------- Object shapes (real models from the game files, plain colour) ----------
const MODEL_RANGE = 250;   // metres from the camera
const modelCache = new Map();   // "templateId:phase" -> BufferGeometry, null (no model) or undefined (loading)
const modelMat = new THREE.MeshLambertMaterial({ color: 0x9cc4f2, side: THREE.DoubleSide });
const modelMatRemoved = new THREE.MeshLambertMaterial({ color: COLORS.removed, side: THREE.DoubleSide, transparent: true, opacity: 0.35 });
const modelLayers = [];   // { mesh, items }
const modelKey = (id, phase) => `${id}:${phase || 0}`;
let modelRebuildTimer = 0;

/** The shape of a template at a build stage if already loaded; starts loading it otherwise. */
function modelGeo(id, phase) {
  const k = modelKey(id, phase);
  if (modelCache.has(k)) return modelCache.get(k) || null;
  modelCache.set(k, undefined);
  fetch(`/api/model?id=${id}&phase=${phase || 0}`)
    .then(r => r.ok ? r.json() : null)
    .then(m => {
      if (!m) { modelCache.set(k, null); return; }
      // game (x east, y north, z up) -> three (x, z up, -y)
      const src = m.positions, pos = new Float32Array(src.length);
      for (let i = 0; i < src.length; i += 3) { pos[i] = src[i]; pos[i + 1] = src[i + 2]; pos[i + 2] = -src[i + 1]; }
      const g = new THREE.BufferGeometry();
      g.setAttribute('position', new THREE.BufferAttribute(pos, 3));
      g.setIndex(m.indices);
      g.computeVertexNormals();
      g.computeBoundingBox();
      g.computeBoundingSphere();
      modelCache.set(k, g);
      clearTimeout(modelRebuildTimer);
      modelRebuildTimer = setTimeout(() => { rebuildModels(); refreshSelectionVisuals(); if (placing) refreshPlaceGhost(); }, 60);
    })
    .catch(() => modelCache.set(k, null));
  return null;
}

function rebuildModels() {
  for (const l of modelLayers) { scene.remove(l.mesh); l.mesh.dispose(); }
  modelLayers.length = 0;
  if (!$('fModels').checked) return;
  const cx = camera.position.x, cz = camera.position.z;
  const groups = new Map();   // "key|removed" -> { geo, removed, items }
  for (const s of spawnData.doodads) {
    if (s.removed ? !$('fRemoved').checked : !$('fDoodad').checked) continue;
    const p = toThree(s.x, s.y, s.z);
    if (Math.hypot(p.x - cx, p.z - cz) > MODEL_RANGE) continue;
    const geo = modelGeo(s.unitId, s.phase);
    if (!geo) continue;
    const gk = `${modelKey(s.unitId, s.phase)}|${s.removed ? 1 : 0}`;
    if (!groups.has(gk)) groups.set(gk, { geo, removed: s.removed, items: [] });
    groups.get(gk).items.push(s);
  }
  for (const { geo, removed, items } of groups.values()) {
    const mesh = new THREE.InstancedMesh(geo, removed ? modelMatRemoved : modelMat, items.length);
    items.forEach((s, i) => {
      if (dragging && selected && spawnKey(s) === spawnKey(selected.data)) dummy.scale.set(0, 0, 0);
      else dummy.scale.setScalar(s.scale || 1);
      dummy.position.copy(toThree(s.x, s.y, s.z));
      dummy.rotation.set(0, s.yaw * Math.PI / 180, 0);
      dummy.updateMatrix();
      mesh.setMatrixAt(i, dummy.matrix);
    });
    dummy.scale.set(1, 1, 1);
    mesh.instanceMatrix.needsUpdate = true;
    mesh.computeBoundingSphere();
    mesh.userData.modelItems = items;
    scene.add(mesh);
    modelLayers.push({ mesh, items });
  }
}

/** Replace one spawn's data (after an edit) everywhere the page keeps it. */
function updateSpawnLocal(s) {
  const list = s.type === 'npc' ? spawnData.npcs : spawnData.doodads;
  const i = list.findIndex(o => spawnKey(o) === spawnKey(s));
  if (i >= 0) list[i] = s; else list.push(s);
  if (selected && spawnKey(selected.data) === spawnKey(s)) selected.data = s;
  rebuildSpawns();
  if (selected) showSelection();
}

let lastSpawnFetch = { x: 1e9, y: 1e9, at: 0, r: 0 };
async function updateSpawns(force) {
  if (dragging) return;
  const gx = camera.position.x, gy = -camera.position.z, r = +$('radius').value;
  const moved = Math.hypot(gx - lastSpawnFetch.x, gy - lastSpawnFetch.y);
  if (!force && moved < r * 0.25 && performance.now() - lastSpawnFetch.at < 8000 && r === lastSpawnFetch.r) return;
  lastSpawnFetch = { x: gx, y: gy, at: performance.now(), r };
  try {
    const res = await fetch(`/api/spawns?x=${gx.toFixed(1)}&y=${gy.toFixed(1)}&r=${r}`);
    if (!res.ok || dragging) return;
    spawnData = await res.json();
    // keep the selection pointing at fresh data
    if (selected && selected.type !== 'player') {
      const list = selected.type === 'npc' ? spawnData.npcs : spawnData.doodads;
      const fresh = list.find(o => spawnKey(o) === spawnKey(selected.data));
      if (fresh) selected.data = fresh;
    }
    rebuildSpawns();
    if (selected) showSelection(true);
  } catch { /* server busy or restarting */ }
}

async function updatePlayers() {
  try {
    const res = await fetch('/api/players');
    if (!res.ok) return;
    players = await res.json();
  } catch { return; }
  while (playerMeshes.children.length) playerMeshes.remove(playerMeshes.children[0]);
  const box = $('players');
  box.innerHTML = '';
  if (!players.length) box.innerHTML = '<span class="muted small">Nobody online</span>';
  for (const p of players) {
    const m = new THREE.Mesh(playerGeo, new THREE.MeshLambertMaterial({ color: COLORS.player }));
    m.position.copy(toThree(p.x, p.y, p.z));
    m.rotation.y = p.yaw * Math.PI / 180;
    m.userData.player = p;
    m.visible = $('fPlayer').checked;
    playerMeshes.add(m);
    const row = document.createElement('div');
    row.innerHTML = `<span>${escapeHtml(p.name)}${p.isGm ? ' <span class="muted">(GM)</span>' : ''}</span><span class="muted">Lv ${p.level}</span>`;
    row.onclick = () => flyTo(p.x, p.y, p.z);
    box.appendChild(row);
  }
}

// ---------- Selection + gizmo ----------
let selected = null;        // { type: 'npc'|'doodad'|'player', data }
let dragging = false;
const selBox = new THREE.Mesh(new THREE.BoxGeometry(1, 1, 1), new THREE.MeshBasicMaterial({ color: 0xf6e3a8, wireframe: true }));
selBox.visible = false;
scene.add(selBox);

// What you drag: a copy of the selected cube that the move/rotate gizmo is attached to
const proxy = new THREE.Mesh(npcGeo, new THREE.MeshLambertMaterial({ color: 0xf6e3a8 }));
// Yaw first: with three's default XYZ order a heading past ±90° reads back as x=z=180°, y folded into ±90°,
// so the rotate gizmo flipped between 90 and -90 instead of going the whole way round
proxy.rotation.order = 'YXZ';
proxy.visible = false;
scene.add(proxy);
const gizmo = new TransformControls(camera, renderer.domElement);
gizmo.setSize(0.9);
gizmo.visible = false;
gizmo.enabled = false;
scene.add(gizmo);
let gizmoMode = null;       // 'translate' | 'rotate' | null

function setGizmoMode(mode) {
  const editable = selected && selected.type !== 'player' && !selected.data.removed;
  gizmoMode = editable ? mode : null;
  if (gizmoMode) {
    gizmo.attach(proxy);
    gizmo.setMode(gizmoMode);
    gizmo.setSpace(gizmoMode === 'rotate' ? 'local' : 'world');
    gizmo.showX = gizmoMode === 'translate';
    gizmo.showZ = gizmoMode === 'translate';
    gizmo.showY = true;
    gizmo.visible = true;
    gizmo.enabled = true;
  } else {
    gizmo.detach();
    gizmo.visible = false;
    gizmo.enabled = false;
  }
  $('moveBtn').classList.toggle('active', gizmoMode === 'translate');
  $('rotateBtn').classList.toggle('active', gizmoMode === 'rotate');
}

function placeProxyAtSelection() {
  if (!selected || selected.type === 'player') { proxy.visible = false; return; }
  const d = selected.data;
  proxy.geometry = selected.type === 'doodad' ? (modelGeo(d.unitId, d.phase) || doodadGeo) : npcGeo;
  proxy.position.copy(toThree(d.x, d.y, d.z));
  proxy.rotation.set(0, d.yaw * Math.PI / 180, 0);
  proxy.visible = dragging;
}

function refreshSelectionVisuals() {
  if (!selected) { selBox.visible = false; proxy.visible = false; return; }
  const d = selected.data, isDoodad = selected.type === 'doodad', isPlayer = selected.type === 'player';
  const k = isPlayer ? 1 : (d.scale || 1);
  // Objects with a known shape: the box hugs the shape; otherwise a box around the marker cube
  const geo = isDoodad ? modelGeo(d.unitId, d.phase) : null;
  const bb = geo?.boundingBox;
  const size = bb
    ? [bb.max.x - bb.min.x, bb.max.y - bb.min.y, bb.max.z - bb.min.z].map(v => Math.max(0.3, v) * k + 0.2)
    : (isDoodad ? [1.4, 1.4, 1.6] : isPlayer ? [1.5, 2.8, 1.5] : [1.8, 2.6, 2.0]).map(v => v * k);
  proxy.scale.setScalar(k);
  selBox.scale.set(...size);
  if (dragging) {
    selBox.position.copy(proxy.position);
    selBox.rotation.copy(proxy.rotation);
  } else {
    selBox.position.copy(toThree(d.x, d.y, d.z));
    selBox.rotation.set(0, (d.yaw || 0) * Math.PI / 180, 0, 'YXZ');
    placeProxyAtSelection();
  }
  if (bb) {
    // centre of the shape, turned with the object
    const c = new THREE.Vector3().addVectors(bb.min, bb.max).multiplyScalar(0.5 * k).applyEuler(new THREE.Euler(0, selBox.rotation.y, 0));
    selBox.position.add(c);
  } else {
    selBox.position.y += size[1] / 2 - 0.15;
  }
  selBox.visible = true;
}

const kindText = { enemy: 'Enemy (hostile to everyone)', guard: 'Faction guard (hostile to one side)', friendly: 'Friendly NPC', doodad: 'World object', player: 'Player' };
function showSelection(keepFields) {
  $('selNone').style.display = selected ? 'none' : '';
  $('sel').style.display = selected ? '' : 'none';
  if (!selected) return;
  const { type, data } = selected;
  $('selTitle').textContent = data.name;
  $('selKind').textContent = type === 'player' ? kindText.player : kindText[data.kind] || type;
  const editable = type !== 'player';
  $('editBox').style.display = editable ? '' : 'none';
  $('removedNote').style.display = data.removed ? 'block' : 'none';
  $('addedNote').style.display = data.added ? 'block' : 'none';
  if (editable && !(keepFields && document.activeElement?.id === 'eResp')) $('eResp').value = data.respawnOverride || '';
  $('respHint').textContent = editable ? `Empty or 0 = the game's own time (${data.respawnDefault || '?'})` : '';
  $('respBox').style.display = type === 'npc' ? '' : 'none';   // objects come back on their own game-data timer
  $('deleteBtn').style.display = editable && !data.removed ? '' : 'none';
  $('restoreBtn').style.display = editable && data.removed ? '' : 'none';
  for (const id of ['applyBtn', 'snapBtn', 'moveBtn', 'rotateBtn', 'respBtn', 'eResp', 'eScale', 'scaleBtn', 'scaleDown', 'scaleUp', 'scaleReset']) $(id).disabled = !!data.removed;
  if (editable && !(keepFields && document.activeElement?.id === 'eScale')) $('eScale').value = data.scale ?? 1;
  const focused = ['eX', 'eY', 'eZ', 'eYaw'].includes(document.activeElement?.id);
  if (editable && !(keepFields && focused)) {
    $('eX').value = data.x; $('eY').value = data.y; $('eZ').value = data.z; $('eYaw').value = data.yaw;
  }
  const zk = zoneAt(data.x, data.y);
  // "twins": other spawn points of the same NPC on exactly the same spot; the server moves/removes them together
  const twins = type === 'npc'
    ? spawnData.npcs.filter(o => o.unitId === data.unitId && o.id !== data.id && o.x === data.x && o.y === data.y && o.z === data.z).map(o => `#${o.id}`)
    : [];
  const rows = type === 'player'
    ? [['Level', data.level], ['X', data.x], ['Y', data.y], ['Z', data.z], ['Heading', `${data.yaw}°`], ['Zone', zoneNames[zk] || zk]]
    : [['Template', data.unitId], ['Spawn point', `#${data.id}`], ...(twins.length ? [['Same spot', `${twins.join(', ')} (edited together)`]] : []),
       ...(type === 'npc' ? [['Level', data.level]] : []),
       ...((data.scale ?? 1) !== 1 ? [['Size', `${data.scale}× (set in editor)`]] : []),
       ['Respawns', data.respawnOverride ? `${data.respawnOverride} s (set in editor)` : type === 'npc' ? `${data.respawnDefault} (game)` : data.respawnDefault], ['Count', data.count], ['Up now', data.alive ? 'yes' : 'no (or nobody near)'], ['Zone', zoneNames[zk] || zk]];
  $('selInfo').innerHTML = rows.map(([k, v]) => `<dt>${k}</dt><dd>${escapeHtml(String(v))}</dd>`).join('');
}

function select(type, data) {
  selected = data ? { type, data } : null;
  setGizmoMode(selected && type !== 'player' && !data.removed ? (gizmoMode || 'translate') : null);
  refreshSelectionVisuals();
  showSelection();
}

gizmo.addEventListener('dragging-changed', e => {
  dragging = e.value;
  if (dragging) {
    proxy.visible = true;
    rebuildSpawns();                 // hides the real cube while you drag
  } else {
    proxy.visible = false;
    commitProxy();
  }
});
gizmo.addEventListener('objectChange', () => {
  if (gizmoMode === 'rotate') {
    // yaw only, read as a full turn from the gizmo's rotation
    const e = new THREE.Euler().setFromQuaternion(proxy.quaternion, 'YXZ');
    proxy.rotation.set(0, e.y, 0, 'YXZ');
  }
  refreshSelectionVisuals();
  // live numbers while dragging
  const p = proxy.position;
  $('eX').value = p.x.toFixed(2); $('eY').value = (-p.z).toFixed(2); $('eZ').value = p.y.toFixed(2);
  $('eYaw').value = (THREE.MathUtils.radToDeg(proxy.rotation.y)).toFixed(1);
});

async function commitProxy() {
  if (!selected || selected.type === 'player') return;
  const p = proxy.position;
  let x = +p.x.toFixed(2), y = +(-p.z).toFixed(2), z = +p.y.toFixed(2);
  const yaw = normYaw(THREE.MathUtils.radToDeg(proxy.rotation.y));
  if (gizmoMode === 'translate' && $('autoSnap').checked) z = await groundOr(x, y, z);
  await moveSpawn(selected.data, { x, y, z, yaw }, true);
}

// ---------- Edits (live in game) with undo / redo ----------
const undoStack = [], redoStack = [];
let unsaved = 0, saveBlocked = null;

async function api(path, body) {
  const res = await fetch(path, {
    method: 'POST',
    headers: { 'Content-Type': 'application/json', 'X-World-Editor': '1' },
    body: JSON.stringify(body),
  });
  if (!res.ok) throw new Error(await res.text());
  const result = await res.json();
  if (!result.ok) throw new Error(result.message);
  return result.spawn;
}

const pose = s => ({ x: s.x, y: s.y, z: s.z, yaw: s.yaw });
const ref = s => ({ type: s.type, id: s.id, unitId: s.unitId });

async function moveSpawn(spawn, to, record) {
  const before = pose(spawn);
  try {
    const updated = await api('/api/edit/move', { ...ref(spawn), ...to });
    if (record) pushUndo({ op: 'move', ref: ref(spawn), name: spawn.name, before, after: pose(updated) });
    noteChange(updated);
    updateSpawnLocal(updated);
    updateSpawns(true);   // twins on the same spot move too; show the server's view
    return updated;
  } catch (e) {
    toast(`Couldn't move it: ${e.message}`, true);
    rebuildSpawns(); refreshSelectionVisuals(); showSelection();
  }
}

async function setRemoved(spawn, removed, record) {
  try {
    const updated = await api(removed ? '/api/edit/remove' : '/api/edit/restore', ref(spawn));
    if (record) pushUndo({ op: removed ? 'remove' : 'restore', ref: ref(spawn), name: spawn.name });
    noteChange(updated);
    updateSpawnLocal(updated);
    updateSpawns(true);
    if (selected && spawnKey(selected.data) === spawnKey(updated)) select(selected.type, updated);
    toast(`${removed ? 'Removed' : 'Restored'} ${spawn.name}`);
  } catch (e) {
    toast(`Couldn't ${removed ? 'remove' : 'restore'} it: ${e.message}`, true);
  }
}

function pushUndo(entry) { undoStack.push(entry); redoStack.length = 0; updateUndoButtons(); }
function noteChange() { refreshStatus(); }
async function refreshStatus() {
  try {
    const st = await (await fetch('/api/edit/status')).json();
    unsaved = st.unsaved;
    saveBlocked = st.loadError;
    if (st.loadError && !refreshStatus.warned) { refreshStatus.warned = true; toast(st.loadError, true); }
    if (st.unmatched && !refreshStatus.warnedUnmatched) {
      refreshStatus.warnedUnmatched = true;
      toast(`${st.unmatched} saved change(s) could not be applied at startup (see the server log). They are kept in the file.`, true);
    }
    $('changes').dataset.saved = st.saved;
  } catch { /* server busy */ }
  updateUndoButtons();
}
function updateUndoButtons() {
  $('undoBtn').disabled = !undoStack.length;
  $('redoBtn').disabled = !redoStack.length;
  $('undoBtn').title = undoStack.length ? `Undo: ${describe(undoStack.at(-1))} (Ctrl+Z)` : 'Ctrl+Z';
  $('redoBtn').title = redoStack.length ? `Redo: ${describe(redoStack.at(-1))} (Ctrl+Y)` : 'Ctrl+Y';
  const saved = +($('changes').dataset.saved || 0);
  $('changes').textContent = unsaved
    ? `${unsaved} spawn point${unsaved > 1 ? 's' : ''} changed, not saved`
    : saved ? `all saved (${saved} in the editor file)` : 'no changes yet';
  $('changes').classList.toggle('unsaved', unsaved > 0);
  $('saveBtn').disabled = !unsaved || !!saveBlocked;
  $('saveBtn').title = saveBlocked || 'Ctrl+S';
}
const describe = e => `${e.op} ${e.name}`;

async function save() {
  if (!unsaved || saveBlocked) return;
  try {
    const res = await fetch('/api/edit/save', { method: 'POST', headers: { 'Content-Type': 'application/json', 'X-World-Editor': '1' }, body: '{}' });
    if (!res.ok) throw new Error(await res.text());
    const r = await res.json();
    if (!r.ok) throw new Error(r.message);
    toast(`Saved: ${r.changed} changed + ${r.added} added spawn points${r.backup ? ' (old file backed up)' : ''}`);
  } catch (e) {
    toast(`Couldn't save: ${e.message}`, true);
  }
  refreshStatus();
}

async function setRespawn(spawn, seconds, record) {
  const before = spawn.respawnOverride || 0;
  try {
    const updated = await api('/api/edit/respawn', { ...ref(spawn), seconds });
    if (record) pushUndo({ op: 'respawn', ref: ref(spawn), name: spawn.name, before, after: seconds });
    noteChange(updated);
    updateSpawnLocal(updated);
    updateSpawns(true);
    toast(seconds ? `${spawn.name} respawns after ${seconds} s` : `${spawn.name} uses the game's respawn time`);
  } catch (e) {
    toast(`Couldn't set the respawn time: ${e.message}`, true);
  }
}
async function setScale(spawn, scale, record) {
  const before = spawn.scale ?? 1;
  try {
    const updated = await api('/api/edit/scale', { ...ref(spawn), scale });
    if (record) pushUndo({ op: 'size', ref: ref(spawn), name: spawn.name, before, after: scale });
    noteChange(updated);
    updateSpawnLocal(updated);
    updateSpawns(true);
    if (selected && spawnKey(selected.data) === spawnKey(updated)) { selected.data = updated; refreshSelectionVisuals(); showSelection(true); }
    toast(`${spawn.name}: size ${scale}×`);
  } catch (e) {
    toast(`Couldn't set the size: ${e.message}`, true);
  }
}
const cleanScale = v => Math.round(Math.min(10, Math.max(0.1, v)) * 100) / 100;
function applyScale(value) {
  if (!selected || selected.type === 'player' || selected.data.removed) return;
  const v = value ?? +$('eScale').value;
  if (!Number.isFinite(v) || v < 0.1 || v > 10) { toast('Size must be from 0.1 to 10 (1 = normal)', true); return; }
  const scale = cleanScale(v);
  if (scale === (selected.data.scale ?? 1)) return;
  setScale(selected.data, scale, true);
}
function stepScale(dir) {
  if (!selected || selected.type === 'player' || selected.data.removed) return;
  const cur = selected.data.scale ?? 1;
  // 0.1 steps around normal size, bigger steps for big things
  const step = cur >= 3 ? 0.5 : cur >= 1.5 ? 0.25 : 0.1;
  applyScale(cleanScale(cur + dir * step));
}

function applyRespawn() {
  if (!selected || selected.type === 'player' || selected.data.removed) return;
  const v = $('eResp').value.trim(), seconds = v === '' ? 0 : Math.round(+v);
  if (!Number.isFinite(seconds) || seconds < 0 || seconds > 604800) { toast('Respawn must be 0 to 604800 seconds (a week)', true); return; }
  if (seconds === (selected.data.respawnOverride || 0)) return;
  setRespawn(selected.data, seconds, true);
}

// ---------- Placing new spawn points ----------
let placeType = 'npc', placing = null;   // placing: the template being placed
const placeGhost = new THREE.Mesh(npcGeo, new THREE.MeshLambertMaterial({ color: 0xf6e3a8, transparent: true, opacity: 0.6 }));
placeGhost.visible = false;
scene.add(placeGhost);

function setPlaceType(t) {
  placeType = t;
  $('tNpc').classList.toggle('active', t === 'npc');
  $('tDoodad').classList.toggle('active', t === 'doodad');
  stopPlacing();
  runSearch();
}
let searchTimer = 0, searchSeq = 0;
function runSearch() {
  clearTimeout(searchTimer);
  searchTimer = setTimeout(async () => {
    const q = $('search').value.trim(), seq = ++searchSeq, box = $('results');
    if (!q) { box.innerHTML = ''; return; }
    try {
      const list = await (await fetch(`/api/templates?type=${placeType}&q=${encodeURIComponent(q)}`)).json();
      if (seq !== searchSeq) return;
      box.innerHTML = list.length ? '' : '<span class="muted small">Nothing found</span>';
      for (const t of list) {
        const row = document.createElement('div');
        const bits = [`#${t.id}`, t.type === 'npc' ? `Lv ${t.level}` : null, t.type === 'npc' ? t.kind : null, t.inWorld ? `${t.inWorld} in world` : 'not in world yet'].filter(Boolean);
        row.innerHTML = `<div>${escapeHtml(t.name)}</div><div class="sub">${escapeHtml(bits.join(' · '))}</div>`;
        if (!t.placeable) { row.className = 'off'; row.title = 'This NPC has no spawn data in the game files, so it can\'t be given a spawn point'; }
        else row.onclick = () => startPlacing(t, row);
        if (placing && placing.id === t.id && placing.type === t.type) row.classList.add('on');
        box.appendChild(row);
      }
    } catch { box.innerHTML = '<span class="muted small">Search failed</span>'; }
  }, 200);
}
/** The placement preview: the object's real shape once it has loaded, the marker cube until then. */
function refreshPlaceGhost() {
  if (!placing) return;
  placeGhost.geometry = placing.type === 'doodad' ? (modelGeo(placing.id, 0) || doodadGeo) : npcGeo;
}
function startPlacing(t, row) {
  placing = t;
  for (const r of $('results').children) r.classList.remove('on');
  row?.classList.add('on');
  refreshPlaceGhost();
  $('placing').style.display = 'block';
  $('placing').textContent = `Placing ${t.name}: click the ground. Shift+click to place more. Esc to stop.`;
  select(null, null);
}
function stopPlacing() {
  placing = null;
  placeGhost.visible = false;
  $('placing').style.display = 'none';
  for (const r of $('results').children) r.classList.remove('on');
}
/** Ground point under the mouse (from the terrain shown on screen), in game coordinates. */
function groundUnder(clientX, clientY) {
  const rect = renderer.domElement.getBoundingClientRect();
  const ndc = new THREE.Vector2(((clientX - rect.left) / rect.width) * 2 - 1, -((clientY - rect.top) / rect.height) * 2 + 1);
  raycaster.setFromCamera(ndc, camera);
  const hit = raycaster.intersectObjects(terrainGroup.children, false)[0];
  return hit ? hit.point : null;
}
/** Yaw that makes a new spawn face the camera. */
function yawTowardCamera(p) {
  const dx = camera.position.x - p.x, dz = camera.position.z - p.z;
  return normYaw(THREE.MathUtils.radToDeg(Math.atan2(-dx, -dz)));
}
async function placeAt(clientX, clientY, keepPlacing) {
  const p = groundUnder(clientX, clientY);
  if (!p) { toast('Click on the ground to place it', true); return; }
  const t = placing;
  const x = +p.x.toFixed(2), y = +(-p.z).toFixed(2);
  const z = await groundOr(x, y, +p.y.toFixed(2));
  const yaw = yawTowardCamera(p);
  try {
    const res = await fetch('/api/edit/place', {
      method: 'POST', headers: { 'Content-Type': 'application/json', 'X-World-Editor': '1' },
      body: JSON.stringify({ type: t.type, unitId: t.id, x, y, z, yaw }),
    });
    if (!res.ok) throw new Error(await res.text());
    const r = await res.json();
    if (!r.ok) throw new Error(r.message);
    const s = r.spawn;
    pushUndo({ op: 'place', ref: ref(s), name: s.name });
    noteChange(s);
    updateSpawnLocal(s);
    updateSpawns(true);
    toast(`Placed ${s.name}${s.type === 'npc' ? ' (it appears when a player is near)' : ''}`);
    if (!keepPlacing) { stopPlacing(); select(s.type, s); }
  } catch (e) {
    toast(`Couldn't place it: ${e.message}`, true);
  }
}
const findLocal = r => (r.type === 'npc' ? spawnData.npcs : spawnData.doodads).find(o => o.id === r.id && o.unitId === r.unitId)
  || { ...r, name: '', x: 0, y: 0, z: 0, yaw: 0 };

async function undo() {
  const e = undoStack.pop(); if (!e) return;
  if (e.op === 'move') await moveSpawn({ ...findLocal(e.ref), ...e.ref }, e.before, false);
  else if (e.op === 'respawn') await setRespawn({ ...findLocal(e.ref), ...e.ref, name: e.name }, e.before, false);
  else if (e.op === 'size') await setScale({ ...findLocal(e.ref), ...e.ref, name: e.name }, e.before, false);
  else if (e.op === 'place') await setRemoved({ ...findLocal(e.ref), ...e.ref, name: e.name }, true, false);
  else await setRemoved({ ...findLocal(e.ref), ...e.ref, name: e.name }, e.op !== 'remove', false);
  redoStack.push(e); updateUndoButtons(); toast(`Undone: ${describe(e)}`);
}
async function redo() {
  const e = redoStack.pop(); if (!e) return;
  if (e.op === 'move') await moveSpawn({ ...findLocal(e.ref), ...e.ref }, e.after, false);
  else if (e.op === 'respawn') await setRespawn({ ...findLocal(e.ref), ...e.ref, name: e.name }, e.after, false);
  else if (e.op === 'size') await setScale({ ...findLocal(e.ref), ...e.ref, name: e.name }, e.after, false);
  else if (e.op === 'place') await setRemoved({ ...findLocal(e.ref), ...e.ref, name: e.name }, false, false);
  else await setRemoved({ ...findLocal(e.ref), ...e.ref, name: e.name }, e.op === 'remove', false);
  undoStack.push(e); updateUndoButtons(); toast(`Redone: ${describe(e)}`);
}

async function groundOr(x, y, fallback) {
  try {
    const r = await (await fetch(`/api/ground?x=${x}&y=${y}`)).json();
    return r.z == null ? fallback : +r.z.toFixed(2);
  } catch { return fallback; }
}
const normYaw = d => { d = ((d + 180) % 360 + 360) % 360 - 180; return +d.toFixed(1); };

async function applyFields() {
  if (!selected || selected.type === 'player' || selected.data.removed) return;
  const to = { x: +$('eX').value, y: +$('eY').value, z: +$('eZ').value, yaw: normYaw(+$('eYaw').value) };
  if (![to.x, to.y, to.z, to.yaw].every(Number.isFinite)) { toast('Those numbers are not valid', true); return; }
  await moveSpawn(selected.data, to, true);
}
async function snapSelection() {
  if (!selected || selected.type === 'player' || selected.data.removed) return;
  const d = selected.data;
  const z = await groundOr(d.x, d.y, null);
  if (z == null) { toast('No ground data here', true); return; }
  await moveSpawn(d, { x: d.x, y: d.y, z, yaw: d.yaw }, true);
}
function removeSelection() {
  if (!selected || selected.type === 'player' || selected.data.removed) return;
  const d = selected.data;
  if (!confirm(`Remove ${d.name} (spawn point #${d.id})?\n\nIt disappears from the game and stops respawning. Undo or Restore brings it back (and until you Save, so does a server restart).`)) return;
  setRemoved(d, true, true);
}

// ---------- Picking ----------
const raycaster = new THREE.Raycaster();
function pick(clientX, clientY) {
  const rect = renderer.domElement.getBoundingClientRect();
  const ndc = new THREE.Vector2(((clientX - rect.left) / rect.width) * 2 - 1, -((clientY - rect.top) / rect.height) * 2 + 1);
  raycaster.setFromCamera(ndc, camera);
  const targets = [...Object.values(layers).map(l => l.mesh), ...modelLayers.map(l => l.mesh), ...playerMeshes.children.filter(m => m.visible)];
  const hit = raycaster.intersectObjects(targets, false)[0];
  if (!hit) return null;
  if (hit.object.userData.player) return { type: 'player', data: hit.object.userData.player };
  if (hit.object.userData.modelItems) {
    const data = hit.object.userData.modelItems[hit.instanceId];
    return data ? { type: data.type, data } : null;
  }
  const layer = layers[hit.object.userData.kind];
  const data = layer?.items[hit.instanceId];
  return data ? { type: data.type, data } : null;
}

// ---------- Fly camera ----------
const keys = new Set();
let yaw = 0, pitch = -0.35, speed = 40, looking = false, downAt = null;
const canvas = renderer.domElement;
canvas.addEventListener('contextmenu', e => e.preventDefault());
canvas.addEventListener('pointerdown', e => {
  if (e.button === 2) { looking = true; canvas.requestPointerLock(); }
  // clicks on the gizmo handles are for dragging, not selecting
  if (e.button === 0) downAt = gizmo.axis ? null : [e.clientX, e.clientY];
});
window.addEventListener('pointerup', e => {
  if (e.button === 2 && looking) { looking = false; if (document.pointerLockElement) document.exitPointerLock(); }
  if (e.button === 0 && downAt) {
    if (!dragging && Math.hypot(e.clientX - downAt[0], e.clientY - downAt[1]) < 5 && e.target === canvas) {
      if (placing) placeAt(e.clientX, e.clientY, e.shiftKey);
      else {
        const hit = pick(e.clientX, e.clientY);
        select(hit?.type, hit?.data);
      }
    }
    downAt = null;
  }
});
document.addEventListener('pointerlockchange', () => { if (!document.pointerLockElement) looking = false; });
window.addEventListener('mousemove', e => {
  if (looking && document.pointerLockElement === canvas) {
    yaw -= e.movementX * 0.0025;
    pitch = Math.max(-1.5, Math.min(1.5, pitch - e.movementY * 0.0025));
    $('tip').style.display = 'none';
  } else if (e.target === canvas && placing) {
    const p = groundUnder(e.clientX, e.clientY);
    placeGhost.visible = !!p;
    if (p) { placeGhost.position.copy(p); placeGhost.rotation.set(0, THREE.MathUtils.degToRad(yawTowardCamera(p)), 0); }
    $('tip').style.display = 'none';
    canvas.style.cursor = 'crosshair';
  } else if (e.target === canvas && !dragging) {
    const hit = gizmo.axis ? null : pick(e.clientX, e.clientY);
    const tip = $('tip');
    if (hit) {
      tip.textContent = `${hit.data.name}${hit.data.level ? ' · Lv ' + hit.data.level : ''}${hit.data.removed ? ' · removed' : ''}`;
      tip.style.left = (e.clientX + 14) + 'px'; tip.style.top = (e.clientY + 12) + 'px'; tip.style.display = 'block';
      canvas.style.cursor = 'pointer';
    } else { tip.style.display = 'none'; canvas.style.cursor = ''; }
  }
});
canvas.addEventListener('wheel', e => {
  e.preventDefault();
  speed = Math.max(5, Math.min(600, speed * (e.deltaY < 0 ? 1.2 : 1 / 1.2)));
}, { passive: false });
const typing = () => ['INPUT', 'TEXTAREA'].includes(document.activeElement?.tagName);
window.addEventListener('keydown', e => {
  if ((e.ctrlKey || e.metaKey) && e.code === 'KeyZ' && !typing()) { e.preventDefault(); e.shiftKey ? redo() : undo(); return; }
  if ((e.ctrlKey || e.metaKey) && e.code === 'KeyY' && !typing()) { e.preventDefault(); redo(); return; }
  if ((e.ctrlKey || e.metaKey) && e.code === 'KeyS') { e.preventDefault(); save(); return; }
  if (typing()) {
    if (e.code === 'Enter' && ['eX', 'eY', 'eZ', 'eYaw'].includes(document.activeElement.id)) applyFields();
    if (e.code === 'Enter' && document.activeElement.id === 'eResp') applyRespawn();
    if (e.code === 'Enter' && document.activeElement.id === 'eScale') applyScale();
    if (e.code === 'Escape' && placing) stopPlacing();
    if (e.code === 'Escape') document.activeElement.blur();
    return;
  }
  keys.add(e.code);
  if (e.code === 'KeyF' && selected) focusSelected();
  if (e.code === 'KeyG') setGizmoMode('translate');
  if (e.code === 'KeyR') setGizmoMode('rotate');
  if (e.code === 'BracketLeft') stepScale(-1);
  if (e.code === 'BracketRight') stepScale(1);
  if (e.code === 'Delete') removeSelection();
  if (e.code === 'Escape') { if (placing) stopPlacing(); else select(null, null); }
});
window.addEventListener('keyup', e => keys.delete(e.code));
window.addEventListener('blur', () => keys.clear());

function flyTo(x, y, z) {
  const target = toThree(x, y, z ?? groundAt(x, y));
  const back = new THREE.Vector3(Math.sin(yaw), 0, Math.cos(yaw)).multiplyScalar(18);
  camera.position.copy(target).add(back).add(new THREE.Vector3(0, 10, 0));
  const d = target.clone().sub(camera.position);
  yaw = Math.atan2(-d.x, -d.z);
  pitch = Math.atan2(d.y, Math.hypot(d.x, d.z));
  updateTerrain();
  updateSpawns(true);
}
function focusSelected() { if (selected) flyTo(selected.data.x, selected.data.y, selected.data.z); }
function groundAt(x, y) {
  raycaster.set(new THREE.Vector3(x, 5000, -y), new THREE.Vector3(0, -1, 0));
  const hit = raycaster.intersectObjects(terrainGroup.children, false)[0];
  return hit ? hit.point.y : (info?.oceanLevel ?? 100) + 50;
}

// ---------- UI wiring ----------
$('goBtn').onclick = async () => {
  const x = +$('gx').value, y = +$('gy').value;
  if (!Number.isFinite(x) || !Number.isFinite(y)) return;
  // the terrain there may not be loaded yet, so ask the server how high the ground is
  const z = await groundOr(x, y, null);
  flyTo(x, y, z ?? undefined);
};
$('focusBtn').onclick = focusSelected;
$('copyBtn').onclick = async () => {
  if (!selected) return;
  const d = selected.data, cmd = `/move ${Math.round(d.x)} ${Math.round(d.y)} ${Math.round(d.z + 2)}`;
  try { await navigator.clipboard.writeText(cmd); toast(`Copied: ${cmd}`); } catch { toast(cmd); }
};
$('applyBtn').onclick = applyFields;
$('snapBtn').onclick = snapSelection;
$('moveBtn').onclick = () => setGizmoMode(gizmoMode === 'translate' ? null : 'translate');
$('rotateBtn').onclick = () => setGizmoMode(gizmoMode === 'rotate' ? null : 'rotate');
$('deleteBtn').onclick = removeSelection;
$('restoreBtn').onclick = () => selected && setRemoved(selected.data, false, true);
$('respBtn').onclick = applyRespawn;
$('scaleBtn').onclick = () => applyScale();
$('scaleDown').onclick = () => stepScale(-1);
$('scaleUp').onclick = () => stepScale(1);
$('scaleReset').onclick = () => applyScale(1);
$('saveBtn').onclick = save;
$('tNpc').onclick = () => setPlaceType('npc');
$('tDoodad').onclick = () => setPlaceType('doodad');
$('search').oninput = runSearch;
$('undoBtn').onclick = undo;
$('redoBtn').onclick = redo;
for (const id of ['fEnemy', 'fGuard', 'fFriendly', 'fDoodad', 'fRemoved', 'fModels']) $(id).onchange = rebuildSpawns;
$('fPlayer').onchange = () => playerMeshes.children.forEach(m => m.visible = $('fPlayer').checked);
$('fWater').onchange = () => water.visible = $('fWater').checked;
$('fBorders').onchange = () => { showBorders = $('fBorders').checked; rebuildTerrainColors(); };
$('radius').oninput = () => { $('radiusVal').textContent = `${$('radius').value} m`; };
$('radius').onchange = () => updateSpawns(true);
window.addEventListener('beforeunload', e => { if (unsaved) { e.preventDefault(); e.returnValue = ''; } });

function toast(text, isError) {
  const t = $('toast'); t.textContent = text; t.className = isError ? 'error' : ''; t.style.display = 'block';
  clearTimeout(toast.timer); toast.timer = setTimeout(() => t.style.display = 'none', isError ? 5000 : 2500);
}
function escapeHtml(s) { return s.replace(/[&<>"']/g, c => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[c])); }

// ---------- Player name tags ----------
const tags = $('tags');
function updateTags() {
  tags.innerHTML = '';
  if (!$('fPlayer').checked) return;
  const rect = renderer.domElement.getBoundingClientRect();
  for (const m of playerMeshes.children) {
    const p = m.position.clone().add(new THREE.Vector3(0, 2.8, 0)).project(camera);
    if (p.z > 1 || Math.abs(p.x) > 1 || Math.abs(p.y) > 1) continue;
    if (m.position.distanceTo(camera.position) > 600) continue;
    const el = document.createElement('div');
    el.className = 'nametag';
    el.textContent = m.userData.player.name;
    el.style.left = (rect.left + (p.x + 1) / 2 * rect.width) + 'px';
    el.style.top = (rect.top + (1 - p.y) / 2 * rect.height) + 'px';
    tags.appendChild(el);
  }
}

// ---------- Main loop ----------
let last = performance.now(), frames = 0, fpsAt = last, terrainAt = 0;
function frame(now) {
  const dt = Math.min(0.1, (now - last) / 1000); last = now;
  camera.rotation.set(pitch, yaw, 0);
  const fwd = new THREE.Vector3(0, 0, -1).applyEuler(camera.rotation);
  const right = new THREE.Vector3(1, 0, 0).applyEuler(new THREE.Euler(0, yaw, 0));
  const move = new THREE.Vector3();
  if (!typing() && !(keys.has('ControlLeft') || keys.has('ControlRight'))) {
    if (keys.has('KeyW')) move.add(fwd);
    if (keys.has('KeyS')) move.sub(fwd);
    if (keys.has('KeyD')) move.add(right);
    if (keys.has('KeyA')) move.sub(right);
    if (keys.has('KeyE') || keys.has('Space')) move.y += 1;
    if (keys.has('KeyQ')) move.y -= 1;
  }
  if (move.lengthSq() > 0) {
    move.normalize().multiplyScalar(speed * (keys.has('ShiftLeft') || keys.has('ShiftRight') ? 4 : 1) * dt);
    camera.position.add(move);
  }
  water.position.set(camera.position.x, info?.oceanLevel ?? 100, camera.position.z);
  if (now - terrainAt > 400) { terrainAt = now; updateTerrain(); updateSpawns(false); }
  renderer.render(scene, camera);
  updateTags();

  frames++;
  if (now - fpsAt > 500) {
    $('sFps').textContent = Math.round(frames * 1000 / (now - fpsAt)); frames = 0; fpsAt = now;
    const gx = camera.position.x, gy = -camera.position.z, gz = camera.position.y;
    $('sCam').textContent = `${gx.toFixed(0)}, ${gy.toFixed(0)}, ${gz.toFixed(0)}`;
    const zk = zoneAt(gx, gy);
    $('sZone').textContent = zk ? (zoneNames[zk] || `#${zk}`) : 'none';
    $('sSpeed').textContent = `${Math.round(speed)} m/s`;
    $('sLoad').textContent = loadingCells ? `loading terrain…` : '';
  }
  requestAnimationFrame(frame);
}

// ---------- Start ----------
async function start() {
  info = await (await fetch('/api/info')).json();
  zoneW = info.cellX * info.cellSize / info.regionSize;
  zoneH = info.cellY * info.cellSize / info.regionSize;
  const [gridBuf, names] = await Promise.all([fetch('/api/zonegrid').then(r => r.arrayBuffer()), fetch('/api/zonenames').then(r => r.json())]);
  zoneGrid = new Uint16Array(gridBuf);
  zoneNames = names;
  await updatePlayers();
  await refreshStatus();
  const startAt = players.find(p => p.isGm) || players[0];
  if (startAt) flyTo(startAt.x, startAt.y, startAt.z);
  else { camera.position.copy(toThree(14800, 13600, 400)); }
  setInterval(updatePlayers, 3000);
  requestAnimationFrame(frame);
}
start().catch(e => toast(`Could not reach the server: ${e}`, true));