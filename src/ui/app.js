'use strict';

const GAMELIST_ROLES = [
  { id: 'image', label: t('Image') },
  { id: 'marquee', label: t('Logo') },
  { id: 'video', label: t('Vidéo') },
];
// Cocoon (lanceur Android) : ses propres sortes d'images, pas de vidéo ni de description.
const COCOON_ROLES = [
  { id: 'thumbnail', label: t('Icône'), tag: 'icon' },
  { id: 'marquee', label: t('Logo'), tag: 'logo' },
  { id: 'image', label: t('Capture'), tag: 'screenshot' },
  { id: 'fanart', label: t('Bannière'), tag: 'hero' },
];
const isCocoon = () => S.systems[0]?.frontend === 'cocoon';
const roles = () => (isCocoon() ? COCOON_ROLES : GAMELIST_ROLES);

const RATIO_NAMES = [[4 / 3, '4:3'], [3 / 2, '3:2'], [16 / 10, '16:10'], [16 / 9, '16:9']];

/** Classe une image par format : 1 = 4:3 ou 3:2 (écrans rétro 8:7 compris), 2 = 16:9, 3 = très large, 4 = le reste. */
function imageTier(candidate) {
  if (!candidate.width || !candidate.height) return 4;
  const ratio = candidate.width / candidate.height;
  if (ratio >= 1.05 && ratio <= 1.6) return 1;
  if (ratio > 1.6 && ratio <= 1.9) return 2;
  return ratio > 1.9 ? 3 : 4;
}

function ratioName(width, height) {
  const ratio = width / height;
  const known = RATIO_NAMES.find(([value]) => Math.abs(value - ratio) / value < 0.025);
  return known ? known[1] : `${ratio.toFixed(2)}:1`;
}
const SOURCE_NAMES = {
  sgdb: 'SteamGridDB', steam: 'Steam', libretro: 'Libretro', custom: 'Perso', archive: 'Archive.org',
  wikipedia: 'Wikipédia', 'wikipedia-en': 'Wikipédia (anglais)',
  library: 'Déjà préparée',
};
const sourceName = (source) => (SOURCE_NAMES[source] ? t(SOURCE_NAMES[source]) : source);

const S = {
  state: null, profileId: null, systems: [], system: null, games: [], game: null,
  role: 'image', pending: {}, matches: [], selected: new Set(), media: new Map(),
  custom: [], kind: 'role', searchSeq: 0, busy: false, version: Date.now(),
  loading: 0, limit: 12, style: 'screenshot', infoFor: null,
};

// Nombre de propositions affichées d'un coup : les premières sont presque toujours les bonnes.
const PAGE = 12;

/** Type d'image préféré : mis en premier dans les propositions, et choisi en priorité par le scrap automatique. */
const IMAGE_STYLES = [
  { id: 'screenshot', label: 'Capture du jeu', hint: 'Prise pendant une partie', match: (c) => c.kind === 'Capture' },
  { id: 'title', label: 'Écran titre', hint: 'Le premier écran du jeu', match: (c) => c.kind === 'Écran titre' },
  { id: 'boxart', label: 'Pochette', hint: 'La boîte du jeu', match: (c) => c.kind === 'Jaquette' || (c.kind === 'Grille' && c.role === 'thumbnail') },
  { id: 'artwork', label: 'Illustration', hint: 'Un visuel officiel du jeu', match: (c) => c.role === 'image' && ['Grille', 'Bannière', 'Hero'].includes(c.kind) },
];
try { S.style = localStorage.getItem('imageStyle') ?? S.style; } catch { /* stockage indisponible */ }
if (!IMAGE_STYLES.some((s) => s.id === S.style)) S.style = 'screenshot';

function setImageStyle(id) {
  S.style = id;
  S.limit = PAGE;
  try { localStorage.setItem('imageStyle', id); } catch { /* stockage indisponible */ }
  $('imageStyle').value = id;
}

const $ = (id) => document.getElementById(id);

function h(tag, props = {}, ...children) {
  const node = document.createElement(tag);
  for (const [key, value] of Object.entries(props)) {
    if (key === 'class') node.className = value;
    else if (key.startsWith('on')) node.addEventListener(key.slice(2), value);
    else if (key in node) node[key] = value;
    else node.setAttribute(key, value);
  }
  node.append(...children.filter((c) => c !== null && c !== undefined));
  return node;
}

/** Relance une animation CSS (la classe est retirée puis remise). */
function replayAnimation(node, className) {
  node.classList.remove(className);
  void node.offsetWidth;
  node.classList.add(className);
}

async function api(path, options) {
  const init = options ? { method: 'POST', ...options } : undefined;
  if (init && init.json !== undefined) {
    init.headers = { 'Content-Type': 'application/json' };
    init.body = JSON.stringify(init.json);
    delete init.json;
  }
  const response = await fetch(path, withLang(init));
  if (response.status === 204) return null;
  const data = await response.json().catch(() => null);
  if (!response.ok) throw Object.assign(new Error(data?.error ?? t('Erreur {n}', { n: response.status })), { code: data?.code });
  if (init && SPACE_ACTIONS.test(path)) spaceChanged();
  return data;
}

/** Une fenêtre modale passe au-dessus de tout : les messages doivent alors s'afficher dedans. */
function topLayerHost() {
  const open = [...document.querySelectorAll('dialog[open]')];
  return open.length ? open[open.length - 1] : document.body;
}

let toastTimer;
function toast(message, bad = false) {
  const box = $('toast');
  box.textContent = message;
  box.className = bad ? 'toast bad' : 'toast';
  const host = topLayerHost();
  if (box.parentNode !== host) host.append(box);
  box.hidden = false;
  clearTimeout(toastTimer);
  toastTimer = setTimeout(() => { box.hidden = true; }, bad ? 7000 : 3500);
}

function setStatus(text, kind = '') {
  const el = $('status');
  el.textContent = text;
  el.className = 'status ' + kind;
}

/**
 * Resserre la barre du haut quand la console, l'état de la connexion, la place restante et les boutons n'y tiennent plus.
 * Mesuré plutôt que déduit de la largeur : les textes changent avec la langue, et deux boutons ne sont là que par moments.
 */
function fitTop() {
  const top = document.querySelector('.top');
  const status = $('status');
  const picker = status.parentNode;
  for (const level of ['', 'tight', 'tight tighter']) {
    top.className = `top ${level}`;
    const cut = picker.scrollWidth > picker.clientWidth + 1 || top.scrollWidth > top.clientWidth || status.clientWidth < Math.min(status.scrollWidth, 160);
    if (!cut) return;
  }
}
new MutationObserver(fitTop).observe(document.querySelector('.top'), { subtree: true, childList: true, characterData: true, attributes: true, attributeFilter: ['hidden'] });
window.addEventListener('resize', fitTop);

const profile = () => S.state.profiles.find((p) => p.id === S.profileId);
const q = (params) => new URLSearchParams(params).toString();

/* --- Consoles, systèmes, jeux --- */

function renderProfiles() {
  // Aucune console n'est ouverte d'office : chercher à joindre une console éteinte ferait attendre à chaque lancement.
  if (!profile()) S.profileId = null;
  const select = $('profile');
  select.replaceChildren(
    ...(S.profileId ? [] : [h('option', { value: '' }, t('Choisis une console…'))]),
    ...S.state.profiles.map((p) => h('option', { value: p.id }, p.name)));
  select.value = S.profileId ?? '';
  if (S.profileId) try { localStorage.setItem('profile', S.profileId); } catch { /* stockage indisponible */ }
  $('profileShape').replaceChildren(...(profile() ? [shapeIcon(shapeOf(profile()))] : []));
  $('reload').disabled = profile()?.mode !== 'ssh';
  $('refresh').disabled = $('openFiles').disabled = $('openDiag').disabled = !S.profileId;
  document.body.classList.toggle('no-console', !S.profileId);
  renderPicker();
}

/** Accueil : une carte par console ; la dernière utilisée est présélectionnée (Entrée l'ouvre). */
function renderPicker() {
  $('picker').hidden = !!S.profileId;
  $('emptyText').textContent = S.profileId ? t('Choisis un jeu dans la liste pour gérer ses images, sa vidéo, sa description, ses sauvegardes et ses fichiers.')
    : S.state.profiles.length ? t('Quelle console veux-tu gérer ?') : t('Aucune console pour l’instant : ajoute la tienne.');
  if (S.profileId) { $('picker').replaceChildren(); return; }
  let last = null;
  try { last = localStorage.getItem('profile'); } catch { /* stockage indisponible */ }
  const cards = S.state.profiles.map((p) => h('button', { type: 'button', class: 'pitem shaped' + (p.id === last ? ' last' : ''), onclick: () => openConsole(p.id) },
    shapeIcon(shapeOf(p)), h('b', {}, p.name || t('Sans nom')), h('span', { title: consoleDetails(p) }, consoleDetails(p))));
  $('picker').replaceChildren(...cards, h('button', { type: 'button', class: 'ghost add', onclick: () => { $('openSettings').click(); fillProfile(null); } }, '＋ ' + t('Ajouter une console')));
  if (!document.querySelector('dialog[open]')) $('picker').querySelector('.last')?.focus();
}

function openConsole(id) {
  S.pending = {};
  S.profileId = id;
  renderProfiles();
  loadSystems();
}

function needsSetup(p) {
  if (p.mode === 'local') return p.localRoot ? null : t('Indique le dossier de la carte SD dans les Paramètres.');
  if (!p.host) return t('Indique l’adresse IP de cette console dans les Paramètres.');
  if (p.mode === 'ssh' && !p.hasPassword && !p.keyFile && p.os !== 'auto') return t('Saisis le mot de passe SSH (ou une clé) de cette console dans les Paramètres.');
  return null;
}

async function loadSystems() {
  clearGame();
  seen.systems.clear();
  S.system = null;
  S.systems = [];
  $('games').replaceChildren();
  if (SPACE.profile !== S.profileId) clearSpace();
  const box = $('systems');
  if (!profile()) {
    setStatus('');
    box.replaceChildren();
    return;
  }
  const missing = needsSetup(profile());
  if (missing) {
    clearSpace();
    setStatus(missing, 'bad');
    box.replaceChildren();
    return;
  }
  setStatus(t('Connexion…'));
  box.replaceChildren(h('div', { class: 'loading' }, t('Chargement…')));
  const wanted = S.profileId;
  try {
    // Console enregistrée sans avoir pu être jointe : son système est reconnu à la première connexion.
    if (profile().mode !== 'local' && profile().os === 'auto') {
      const { state } = await api(`/api/profiles/${wanted}/detect`, {});
      S.state = state;
    }
    const systems = await api('/api/systems?' + q({ profile: wanted }));
    if (S.profileId !== wanted) return;   // une autre console a été choisie entre-temps
    S.systems = systems;
    loadSpace();
    setStatus(profile().mode !== 'local' ? t('Connecté à {host}', { host: profile().host }) : t('Carte SD : {path}', { path: profile().localRoot }), 'ok');
    renderSystems();
    const visible = S.systems.filter(systemVisible);
    const first = visible.find((s) => s.id.toLowerCase() === 'ports') ?? visible[0];
    if (first) selectSystem(first);
  } catch (error) {
    if (S.profileId !== wanted) return;
    clearSpace();
    setStatus(t('Non connecté'), 'bad');
    const changedKey = error.code === 'hostkey';
    box.replaceChildren(h('div', { class: 'error-box' }, error.message,
      changedKey ? h('button', { class: 'ghost', type: 'button', style: 'display:block;margin-top:8px', onclick: trustNewKey },
        t('Accepter la nouvelle empreinte')) : null));
  }
}

async function trustNewKey() {
  if (!confirm(t('Accepter la nouvelle empreinte de « {name} » ?\n\nFais-le seulement si tu as réinstallé cette console ou changé sa carte SD.', { name: profile().name }))) return;
  try {
    await api(`/api/profiles/${S.profileId}/trust`, {});
    await loadSystems();
  } catch (error) { toast(error.message, true); }
}

// Noms lisibles des dossiers de systèmes les plus courants (le nom du dossier reste affiché en petit).
const SYSTEM_NAMES = {
  ports: 'Ports (PortMaster)', gb: 'Game Boy', gbc: 'Game Boy Color', gba: 'Game Boy Advance', nds: 'Nintendo DS',
  nes: 'NES', famicom: 'Famicom', fds: 'Famicom Disk System', snes: 'Super Nintendo', sfc: 'Super Famicom', n64: 'Nintendo 64',
  virtualboy: 'Virtual Boy', pokemini: 'Pokémon Mini', gamecube: 'GameCube', gc: 'GameCube', wii: 'Wii',
  megadrive: 'Mega Drive', genesis: 'Genesis', mastersystem: 'Master System', gamegear: 'Game Gear', sega32x: 'Mega Drive 32X',
  segacd: 'Mega-CD', saturn: 'Saturn', dreamcast: 'Dreamcast', sg1000: 'SG-1000', 'sg-1000': 'SG-1000',
  psx: 'PlayStation', ps2: 'PlayStation 2', psp: 'PSP', pcengine: 'PC Engine', pcenginecd: 'PC Engine CD', supergrafx: 'SuperGrafx',
  ngp: 'Neo Geo Pocket', ngpc: 'Neo Geo Pocket Color', neogeo: 'Neo Geo', neogeocd: 'Neo Geo CD',
  wonderswan: 'WonderSwan', wonderswancolor: 'WonderSwan Color', atari2600: 'Atari 2600', atari7800: 'Atari 7800', atarilynx: 'Atari Lynx',
  arcade: 'Arcade', mame: 'MAME', fbneo: 'FinalBurn Neo', cps1: 'CPS-1', cps2: 'CPS-2', cps3: 'CPS-3',
  dos: 'MS-DOS', scummvm: 'ScummVM', amiga: 'Amiga', c64: 'Commodore 64', msx: 'MSX', zxspectrum: 'ZX Spectrum',
  '3ds': 'Nintendo 3DS', n3ds: 'Nintendo 3DS', wiiu: 'Wii U', switch: 'Nintendo Switch', 'switch 2': 'Nintendo Switch 2',
  psvita: 'PS Vita', vita: 'PS Vita', ps3: 'PlayStation 3', xbox: 'Xbox', xbox360: 'Xbox 360', x360: 'Xbox 360',
  'pico-8': 'PICO-8', pico8: 'PICO-8', tic80: 'TIC-80', openbor: 'OpenBOR', easyrpg: 'EasyRPG',
  // Les mêmes sous un autre nom de dossier, et des machines plus rares.
  switch2: 'Nintendo Switch 2', ds: 'Nintendo DS', dc: 'Dreamcast', sms: 'Master System', gg: 'Game Gear', '32x': 'Mega Drive 32X', megacd: 'Mega-CD', vb: 'Virtual Boy',
  ps1: 'PlayStation', playstation: 'PlayStation', tg16: 'TurboGrafx-16', tg16cd: 'TurboGrafx-CD', sgfx: 'SuperGrafx', pcfx: 'PC-FX',
  wswan: 'WonderSwan', wswanc: 'WonderSwan Color', n64dd: 'Nintendo 64DD', satellaview: 'Satellaview', sufami: 'Sufami Turbo',
  'snes-msu1': 'Super Nintendo (MSU-1)', snesmsu1: 'Super Nintendo (MSU-1)', gameandwatch: 'Game & Watch', gw: 'Game & Watch',
  atari5200: 'Atari 5200', lynx: 'Atari Lynx', jaguar: 'Atari Jaguar', atarijaguar: 'Atari Jaguar', atarist: 'Atari ST',
  fba: 'FinalBurn Alpha', mame2003: 'MAME 2003', mame2010: 'MAME 2010', naomi: 'Naomi', naomi2: 'Naomi 2', atomiswave: 'Atomiswave',
  amiga500: 'Amiga 500', amiga1200: 'Amiga 1200', amigacd32: 'Amiga CD32', amstradcpc: 'Amstrad CPC', cpc: 'Amstrad CPC',
  msx1: 'MSX', msx2: 'MSX2', zx81: 'ZX81', x68000: 'X68000', vectrex: 'Vectrex', colecovision: 'ColecoVision', coleco: 'ColecoVision',
  intellivision: 'Intellivision', '3do': '3DO', pc: 'PC (DOS)',
};

// Noms abrégés, là où la place manque. Les autres : leur nom s'il est court, sinon celui de leur dossier.
const SHORT_NAMES = {
  ports: 'Ports', gb: 'GB', gbc: 'GBC', gba: 'GBA', nds: 'NDS', ds: 'NDS', '3ds': '3DS', n3ds: '3DS', fds: 'FDS', snes: 'SNES', sfc: 'SFC', n64: 'N64',
  virtualboy: 'VB', gamecube: 'GC', gc: 'GC', switch: 'Switch', 'switch 2': 'Switch 2', switch2: 'Switch 2', megadrive: 'MD', mastersystem: 'SMS', gamegear: 'GG',
  sega32x: '32X', dreamcast: 'DC', psx: 'PS1', ps2: 'PS2', ps3: 'PS3', psvita: 'Vita', vita: 'Vita', pcengine: 'PCE', pcenginecd: 'PCE CD',
  ngp: 'NGP', ngpc: 'NGPC', neogeocd: 'NeoGeo CD', wonderswan: 'WS', wonderswancolor: 'WSC', atari2600: 'A2600', atari7800: 'A7800', atarilynx: 'Lynx',
  fbneo: 'FBNeo', dos: 'DOS', c64: 'C64', zxspectrum: 'ZX', xbox360: 'X360', x360: 'X360',
};
function shortName(system) {
  const id = system.id.toLowerCase();
  const name = SYSTEM_NAMES[id] ?? system.name;
  return SHORT_NAMES[id] ?? (name.length > 10 && system.id.length < name.length ? system.id : name);
}

/* --- Systèmes masqués --- */

// Choix de l'utilisateur, par console : { gba: true (affiché), cannonball: false (masqué) }.
function systemChoices() {
  try { return JSON.parse(localStorage.getItem('systems:' + S.profileId) ?? '{}'); } catch { return {}; }
}

/** Masqué d'office : aucun jeu, ou un seul « jeu » dans un dossier qui n'est pas une console connue (cannonball, odcommander…). */
const logoUrl = (id) => '/sys/' + encodeURIComponent(id.toLowerCase()) + '?v=2';   // le numéro change avec les dessins : l'ancien reste un jour en mémoire
const uselessSystem = (system) => system.count === 0 || (system.count === 1 && !SYSTEM_NAMES[system.id.toLowerCase()]);

function systemVisible(system) {
  const choice = systemChoices()[system.id];
  return choice ?? !uselessSystem(system);
}

function setSystemVisible(system, visible) {
  const choices = systemChoices();
  if (visible === !uselessSystem(system)) delete choices[system.id]; else choices[system.id] = visible;
  try { localStorage.setItem('systems:' + S.profileId, JSON.stringify(choices)); } catch { /* stockage indisponible */ }
  renderSystems();
}

function systemItem(system, visible) {
  const pretty = SYSTEM_NAMES[system.id.toLowerCase()];
  const eye = h('span', {
    class: 'sys-toggle', role: 'button', tabindex: '-1',
    title: visible ? t('Masquer ce système') : t('Afficher ce système'),
    onclick: (e) => { e.stopPropagation(); setSystemVisible(system, !visible); },
  }, visible ? '✕' : '＋');
  return h('button', {
    class: 'item' + (visible ? '' : ' sys-hidden') + (system === S.system ? ' active' : '') + appear('systems', system.id),
    title: system.id,
    onclick: () => selectSystem(system),
  },
    h('img', { class: 'sys-icon', src: logoUrl(system.id), alt: '' }),
    h('span', { class: 'name sys-name' }, pretty ?? system.name, pretty ? h('small', {}, system.id) : null),
    h('span', { class: 'count' }, String(system.count)),
    eye);
}

function renderSystems() {
  const shown = S.systems.filter(systemVisible);
  const hidden = S.systems.filter((s) => !systemVisible(s));
  const items = shown.map((s) => systemItem(s, true));
  if (hidden.length) {
    items.push(h('button', { class: 'sys-more', type: 'button', onclick: () => { S.showHiddenSystems = !S.showHiddenSystems; renderSystems(); } },
      S.showHiddenSystems ? t('Cacher les systèmes masqués') : t('{n} système(s) masqué(s) — afficher', { n: hidden.length })));
    if (S.showHiddenSystems) items.push(...hidden.map((s) => systemItem(s, false)));
  }
  $('systems').replaceChildren(...items);
}

async function selectSystem(system) {
  if (!confirmDiscard()) return;
  S.system = system;
  renderSystems();
  clearGame();
  await loadGames();
}

/** Prévient la disposition Android (android/ui/mobile.js) : console, système ou jeu choisi. */
const viewChanged = () => document.dispatchEvent(new Event('viewchange'));

async function loadGames(keepPath) {
  const box = $('games');
  if (!keepPath) {
    seen.games.clear();
    box.replaceChildren(h('div', { class: 'loading' }, t('Chargement…')));
  }
  const system = S.system;
  try {
    const games = await api('/api/games?' + q({ profile: S.profileId, system: system.id }));
    if (S.system !== system) return;   // un autre système a été choisi entre-temps
    S.games = games;
    renderGames();
    if (keepPath) {
      const found = S.games.find((g) => g.path === keepPath);
      if (found) { S.game = found; renderGames(); renderHeader(); renderSlots(); fillInfo(); }
    }
  } catch (error) {
    if (S.system === system) box.replaceChildren(h('div', { class: 'error-box' }, error.message));
  }
}

/* Petites icônes d'état de la liste des jeux : grisées si l'élément manque, colorées sinon. */
const STATUS_ICONS = [
  { id: 'image', label: 'Image', svg: '<rect x="2" y="3" width="12" height="10" rx="1.5"/><circle cx="6" cy="6.5" r="1.3" class="fill"/><path d="M3 12l3.5-3.5 2.5 2.5 2-2 2 2"/>' },
  { id: 'marquee', label: 'Logo', svg: '<path d="M8 2.2l1.7 3.5 3.8.5-2.8 2.7.7 3.8L8 10.9l-3.4 1.8.7-3.8-2.8-2.7 3.8-.5z"/>' },
  { id: 'video', label: 'Vidéo', svg: '<rect x="2" y="3.5" width="12" height="9" rx="1.5"/><path d="M6.8 6.2v3.6l3-1.8z" class="fill"/>' },
  { id: 'desc', label: 'Description', svg: '<path d="M3 4h10M3 7h10M3 10h7M3 13h5"/>' },
  { id: 'thumbnail', label: 'Icône', svg: '<rect x="3" y="3" width="10" height="10" rx="2.5"/><circle cx="8" cy="8" r="2" class="fill"/>' },
  { id: 'fanart', label: 'Bannière', svg: '<rect x="1.5" y="4.5" width="13" height="7" rx="1.2"/><path d="M2.5 10.5l3-2.5 2 1.6 2.5-2.3 3.5 3"/>' },
];
/** Ce que la console affiche vraiment pour un jeu. */
const statusIds = () => (isCocoon() ? ['thumbnail', 'marquee', 'image', 'fanart'] : ['image', 'marquee', 'video', 'desc']);

const iconModels = new Map();

/** Une icône d'état ; dessinée une fois par sorte, puis copiée (la liste peut compter des milliers de jeux). */
function statusIcon(id, present) {
  const key = id + present;
  if (!iconModels.has(key)) {
    const icon = STATUS_ICONS.find((i) => i.id === id);
    const span = h('span', { class: `si si-${id}${present ? ' on' : ''}`, title: colon(t(icon.label), present ? t('présent') : t('manquant')) });
    span.innerHTML = `<svg viewBox="0 0 16 16" aria-hidden="true">${icon.svg}</svg>`;
    iconModels.set(key, span);
  }
  return iconModels.get(key).cloneNode(true);
}

const statusIcons = (game) => h('span', { class: 'status-icons' },
  ...statusIds().map((id) => statusIcon(id, id === 'desc' ? !!game.desc?.trim() : !!game.images[id])));

const gameRows = new Map();   // ligne affichée de chaque jeu, pour n'en mettre à jour qu'une

// Un système peut compter des milliers de jeux : leurs lignes ne sont créées qu'à l'approche. Un vide tient la place des suivantes.
const ROWS = 150;
const LIST = { games: [], shown: 0, rest: h('div', { class: 'rest' }) };

/** Crée les lignes jusqu'à celle-ci. */
function showRows(upTo) {
  const { rest, games } = LIST;
  const lines = document.createDocumentFragment();
  for (const game of games.slice(LIST.shown, upTo)) {
    if (LIST.shown) seen.games.add(game.path);   // pas de fondu en faisant défiler
    lines.append(gameRow(game));
  }
  LIST.shown = Math.min(Math.max(LIST.shown, upTo), games.length);
  rest.before(lines);
  sizeRest();
}

function sizeRest() {
  const { rest, games, shown } = LIST;
  rest.hidden = shown >= games.length;
  if (rest.hidden || !rest.isConnected) return;
  const height = rest.getBoundingClientRect().top - rest.parentNode.firstElementChild.getBoundingClientRect().top;
  rest.style.height = `${Math.round((height / shown) * (games.length - shown))}px`;
}

/** Garde toujours un écran de lignes d'avance. */
function fillRows() {
  const { rest, games } = LIST;
  const box = $('games').getBoundingClientRect();
  while (box.height && rest.isConnected && !rest.hidden) {
    const { top, height } = rest.getBoundingClientRect();
    const missing = box.bottom + box.height - top;
    if (missing <= 0) return;
    showRows(LIST.shown + Math.max(ROWS, Math.ceil((missing / Math.max(1, height)) * (games.length - LIST.shown))));
  }
}
$('games').addEventListener('scroll', fillRows, { passive: true });
new ResizeObserver(() => { sizeRest(); fillRows(); }).observe($('games'));

/** Amène ce jeu dans la partie visible de la liste. */
function showRow(path) {
  if (!gameRows.has(path)) {
    const at = LIST.games.findIndex((g) => g.path === path);
    if (at >= 0) showRows(at + ROWS);
  }
  gameRows.get(path)?.scrollIntoView({ block: 'nearest' });
}

function gameRow(game) {
  const row = h('button', {
    class: 'item' + (S.game && game.path === S.game.path ? ' active' : '') + (game.hidden ? ' masked' : '') + appear('games', game.path),
    title: game.path,
    onclick: () => selectGame(S.games.find((g) => g.path === game.path) ?? game),
  },
    h('span', { class: 'name' }, game.name, game.folder ? h('small', {}, game.folder) : null),
    statusIcons(game),
  );
  gameRows.set(game.path, row);
  return row;
}

function refreshRow(game) {
  const at = LIST.games.findIndex((g) => g.path === game.path);
  if (at >= 0) LIST.games[at] = game;
  const old = gameRows.get(game.path);
  if (old?.isConnected) old.replaceWith(gameRow(game));
}

function markActiveRow() {
  document.querySelectorAll('#games .item.active').forEach((row) => row.classList.remove('active'));
  if (S.game) gameRows.get(S.game.path)?.classList.add('active');
}

/** Jeux affichés dans la liste, une fois les filtres appliqués. */
function visibleGames() {
  const needle = $('filter').value.trim().toLowerCase();
  const onlyMissing = $('missing').checked;
  const showHidden = $('showHidden').checked;
  return S.games.filter((g) => (showHidden || !g.hidden) &&
    (!needle || g.name.toLowerCase().includes(needle) || g.file.toLowerCase().includes(needle)) &&
    (!onlyMissing || isIncomplete(g)));
}

/** Les scripts rangés dans les sous-dossiers des ports ne sont pas des jeux : le scrap automatique les ignore. */
const gameOf = (system) => (g) => !g.hidden && !(system?.id.toLowerCase() === 'ports' && g.folder);
const countsAsGame = (g) => gameOf(S.system)(g);

function renderGames() {
  const scripts = S.games.filter((g) => g.folder && !g.hidden);
  $('hideScripts').hidden = scripts.length === 0;
  $('hideScripts').textContent = t('Masquer les scripts des sous-dossiers ({n})', { n: scripts.length });

  const box = $('games');
  const before = box.scrollTop > 0 ? LIST.shown : 0;   // liste déjà déroulée : on y garde sa place
  gameRows.clear();
  Object.assign(LIST, { games: visibleGames(), shown: 0 });
  box.replaceChildren(LIST.rest);
  showRows(Math.max(ROWS, before));
  renderAutoCount();
}

function renderAutoCount() {
  const n = S.games.filter((g) => countsAsGame(g) && isIncomplete(g)).length;
  $('autoCount').textContent = n ? t('{n} jeu(x) incomplet(s)', { n }) : t('rien ne manque ici');
}

/* --- Jeu sélectionné --- */

/* --- Description et date --- */

const descChanged = () => !!S.game && $('desc').value.trim() !== S.game.desc.trim();
const dateChanged = () => !!S.game && $('date').value !== S.game.releaseDate;
const pendingCount = () => Object.keys(S.pending).length + (descChanged() ? 1 : 0) + (dateChanged() ? 1 : 0);

function fillInfo() {
  $('desc').value = S.game.desc;
  $('date').value = S.game.releaseDate;
  onInfoInput();
}

function onInfoInput() {
  const length = $('desc').value.trim().length;
  $('descCount').textContent = length ? t('({n} caractères)', { n: length }) : '';
  const changed = descChanged() || dateChanged();
  document.querySelector('.info').classList.toggle('changed', changed);
  // Bloc replié : son titre résume ce qu'il contient.
  const parts = [
    length ? t('description renseignée') : t('pas de description'),
    $('date').value ? t('sortie le {date}', { date: formatDate($('date').value) }) : t('pas de date'),
  ];
  if (onAndroid()) parts.length = 1;   // une seule ligne sur un petit écran
  $('infoBoxSummary').textContent = `${t('Description et date')} · ${parts.join(', ')}${changed ? ' · ' + t('modifié') : ''}`;
  updateSaveBar();
}

function formatDate(iso) {
  return iso ? new Date(iso + 'T00:00:00').toLocaleDateString(LOCALE, { day: 'numeric', month: 'long', year: 'numeric' }) : '';
}

async function loadInfoSuggestions(seq, query) {
  const box = $('infoSuggestions');
  $('infoSummary').textContent = t('Propositions de description (recherche…)');
  box.replaceChildren(h('div', { class: 'muted' }, t('Recherche de descriptions…')));
  const steamIds = S.matches.filter((m) => m.source === 'steam' && S.selected.has(matchId(m))).map((m) => m.id).slice(0, 2);
  const lists = await Promise.all([
    ...steamIds.map((id) => api('/api/info/steam?' + q({ id })).then((s) => (s ? [s] : [])).catch(() => [])),
    api('/api/info/wiki?' + q({ query })).catch(() => []),
  ]);
  if (seq !== S.searchSeq) return;
  const suggestions = lists.flat().filter((s) => s.desc || s.date);
  $('infoSummary').textContent = suggestions.length
    ? t('Propositions de description et de date ({n})', { n: suggestions.length })
    : t('Aucune proposition de description');
  box.replaceChildren(...(suggestions.length ? suggestions.map(suggestionCard)
    : [h('div', { class: 'muted' }, t('Aucune description trouvée : écris-en une, ou essaie un autre nom.'))]));
}

function suggestionCard(s) {
  const useText = () => { $('desc').value = s.desc; onInfoInput(); };
  const useDate = () => { $('date').value = s.date; onInfoInput(); };
  return h('div', { class: 'suggestion' },
    h('div', { class: 'head' }, h('b', {}, s.title), h('span', {}, sourceName(s.source))),
    s.desc ? h('p', { title: s.desc }, s.desc) : null,
    h('div', { class: 'row' },
      s.desc ? h('button', { class: 'ghost', type: 'button', onclick: useText }, t('Utiliser le texte')) : null,
      s.date ? h('button', { class: 'ghost', type: 'button', onclick: useDate }, t('Date : {date}', { date: formatDate(s.date) })) : null,
    ),
  );
}

function confirmDiscard() {
  return pendingCount() === 0 || confirm(t('Abandonner les modifications non enregistrées ?'));
}

function clearGame() {
  S.game = null;
  S.pending = {};
  S.matches = [];
  S.selected.clear();
  S.custom = [];
  S.videoSource = null;
  $('videoPreview').pause();
  S.archive = null;
  S.libraryVideos = null;
  $('videoPanel').hidden = true;
  $('infoBox').open = false;
  S.searchSeq++;
  $('game').hidden = true;
  $('empty').hidden = false;
  updateSaveBar();
  viewChanged();
}



function selectGame(game) {
  if (S.game?.path === game.path || !confirmDiscard()) return;
  clearGame();
  S.game = game;
  S.role = roles()[0].id;
  S.kind = 'role';
  $('empty').hidden = true;
  $('game').hidden = false;
  $('game').scrollTop = 0;
  replayAnimation($('game'), 'enter');
  renderHeader();
  renderSlots();
  markActiveRow();
  fillInfo();
  $('query').value = game.search;
  $('lrSystem').value = S.system.libretro ?? '';
  $('customUrl').value = '';
  viewChanged();
  runSearch();
}

function renderHeader() {
  $('title').textContent = S.game.name;
  $('file').textContent = S.game.file;
  $('rename').hidden = false;
  $('delete').hidden = false;
  $('gameFiles').hidden = false;
  $('gameSaves').hidden = false;
  $('gameDiag').hidden = false;
  $('toggleHidden').hidden = $('infoBox').hidden = isCocoon();
  $('cocoonNote').hidden = !isCocoon();
  const noVideo = $('customVideo').closest('label').hidden = isCocoon() || onAndroid();
  $('customVideo').closest('details').querySelector('summary').textContent = noVideo ? t('Ajouter ma propre image') : t('Ajouter ma propre image ou vidéo');
  $('toggleHidden').textContent = S.game.hidden ? t('Réafficher sur la console') : t('Masquer sur la console');
}

async function setHidden(games, hidden, keepPath) {
  try {
    await api('/api/hide', { json: { profile: S.profileId, system: S.system.id, games, hidden } });
    await loadGames(keepPath);
    toast((hidden ? t('Masqué, sans supprimer de fichier.') : t('Réaffiché.'))
      + (profile().mode === 'ssh' ? ' ' + t('Utilise « Recharger la console » pour voir le résultat.') : ''));
  } catch (error) { toast(error.message, true); }
}

function currentImageUrl(role) {
  const path = S.game.images[role];
  if (!path) return null;
  return '/api/console-image?' + q({ profile: S.profileId, system: S.system.id, path, v: S.version });
}

/**
 * Les cases sont construites une seule fois par jeu, puis seulement mises à jour : une image ou une vidéo
 * n'est remplacée (et ne réapparaît en fondu) que si elle change vraiment. La vidéo ne repart donc pas à zéro à chaque clic.
 */
function renderSlots() {
  const box = $('slots');
  const list = roles();
  if (box.dataset.game !== S.game.path || box.children.length !== list.length) {
    box.dataset.game = S.game.path;
    box.classList.toggle('four', list.length === 4);
    box.replaceChildren(...list.map(buildSlot));
  }
  list.forEach((role, i) => updateSlot(box.children[i], role));
}

function buildSlot(role) {
  return h('div', {
    class: 'slot', role: 'button', tabIndex: 0,
    onclick: () => selectRole(role.id),
    onkeydown: (e) => { if (e.key === 'Enter') selectRole(role.id); },
  },
    h('div', { class: 'label' }, role.label, h('code', {}, role.tag ?? role.id)),
    h('div', { class: 'frame' }),
    h('span', { class: 'badge', hidden: true }),
    h('button', {
      class: 'remove', type: 'button', title: t('Retirer'), hidden: true,
      onclick: (e) => { e.stopPropagation(); removeRole(role.id); },
    }, '✕'),
  );
}

function updateSlot(slot, role) {
  const pending = S.pending[role.id];
  const current = currentImageUrl(role.id);
  const src = pending === undefined ? current : pending.key ? `/api/proxy?key=${pending.key}` : null;
  const isVideo = role.id === 'video';

  slot.classList.toggle('active', role.id === S.role);
  const frame = slot.querySelector('.frame');
  if (frame.dataset.src !== (src ?? '')) {
    frame.dataset.src = src ?? '';
    frame.replaceChildren(!src ? (isVideo ? t('Aucune vidéo') : t('Aucune image'))
      : isVideo
        ? h('video', { class: 'appear', src, muted: true, loop: true, autoplay: true, playsInline: true, controls: true, onerror(e) { e.target.replaceWith(t('Vidéo illisible')); } })
        : h('img', { class: 'appear', src, alt: role.label, onerror(e) { e.target.replaceWith(t('Image introuvable')); } }));
  }

  const badge = slot.querySelector('.badge');
  badge.hidden = pending === undefined;
  badge.textContent = pending?.key ? t('Nouvelle') : t('À retirer');
  slot.querySelector('.remove').hidden = !(pending === undefined ? current : pending.key);
}

/* Les animations d'apparition ne concernent que ce qui s'affiche pour la première fois. */
const seen = { systems: new Set(), games: new Set(), chips: new Set(), cards: new Set() };
function appear(kind, key) {
  if (seen[kind].has(key)) return '';
  seen[kind].add(key);
  return ' appear';
}

function selectRole(role) {
  if (S.role !== role) S.limit = PAGE;
  S.role = role;
  if (S.kind !== 'all') S.kind = 'role';
  $('videoPanel').hidden = role !== 'video' || !S.videoSource;
  renderSlots();
  renderCandidates();
  if (role === 'video' && !onAndroid()) { loadArchiveVideos(); loadLibraryVideos(); }
}

/** Extraits déjà préparés pour un jeu au nom proche (sur n'importe quelle console) : rien à refaire. */
async function loadLibraryVideos() {
  const game = S.game?.name;
  if (!game) return;
  try {
    const list = await api("/api/videos/library?" + q({ query: game }));
    if (S.game?.name === game) { S.libraryVideos = list; renderCandidates(); }
  } catch { /* la bibliothèque est un bonus */ }
}

/** Vidéos d'archive.org, cherchées seulement quand on ouvre la case Vidéo (une fois par recherche). */
async function loadArchiveVideos() {
  const query = $('query').value.trim();
  if (!query || S.archive?.query === query) return;
  const seq = S.searchSeq;
  S.archive = { query, items: [], loading: true };
  renderCandidates();
  try {
    const items = await api('/api/videos/archive?' + q({ query }));
    if (seq === S.searchSeq && S.archive?.query === query) S.archive = { query, items, loading: false };
  } catch (error) {
    if (seq === S.searchSeq) S.archive = { query, items: [], loading: false };
    toast(colon('Archive.org', error.message), true);
  }
  renderCandidates();
}

/* --- Vidéo --- */

function openVideoPanel(candidate) {
  S.videoSource = candidate;
  $('videoSourceName').textContent = candidate.title || candidate.detail || t(candidate.kind);
  $('videoSourceInfo').textContent = [sourceName(candidate.source), candidate.length].filter(Boolean).join(' · ');
  $('videoStatus').textContent = '';
  $('videoStart').value = '0';

  // Aperçu lu directement depuis la source (archive.org) ; les flux Steam se voient une fois préparés.
  const player = $('videoPreview');
  player.pause();
  player.hidden = !candidate.preview;
  $('useCurrentTime').hidden = !candidate.preview;
  $('videoNoPreview').hidden = !!candidate.preview || candidate.source === 'custom';
  if (candidate.preview) player.src = candidate.preview; else player.removeAttribute('src');

  $('videoPanel').hidden = false;
  if (!ffmpegState?.found) loadFfmpeg();
  renderCandidates();
  $('videoPanel').scrollIntoView({ block: 'nearest', behavior: 'smooth' });
}

function formatTime(seconds) {
  const s = Math.floor(seconds);
  return `${Math.floor(s / 60)}:${String(s % 60).padStart(2, '0')}`;
}

async function prepareVideo() {
  const button = $('prepareVideo');
  button.disabled = true;
  $('videoStatus').textContent = t('Préparation… (quelques secondes à une minute)');
  try {
    // « 90 », « 1:30 » ou « 1:02:30 »
    const start = $('videoStart').value.trim().split(':').reduce((total, part) => total * 60 + (Number(part) || 0), 0);
    const duration = 30;   // durée fixe : seul le début se règle
    const { key, size, crop } = await api('/api/video/prepare', { json: { key: S.videoSource.key, start, duration, cropBars: $('videoCrop').checked, game: S.game.name, sourceTitle: S.videoSource.title || S.videoSource.detail || '' } });
    S.pending.video = { key };
    const bars = !$('videoCrop').checked ? '' : ' ' + (crop ? t('Bandes retirées ({crop}).', { crop }) : t('Aucune bande détectée.'));
    $('videoStatus').textContent = t('Prête : {size} Mo.', { size: (size / 1024 / 1024).toFixed(1) }) + bars + ' ' + t('Vérifie l’aperçu dans la case Vidéo, puis enregistre.');
    afterPendingChange();
  } catch (error) {
    $('videoStatus').textContent = '';
    if (error.code === 'ffmpeg-missing') { await loadFfmpeg(); $('ffmpegVideoBox').scrollIntoView({ block: 'nearest' }); }
    toast(error.message, true);
  } finally {
    button.disabled = false;
  }
}

async function uploadVideo(file) {
  if (isCocoon()) { toast(t('RetroScrap ne gère pas les vidéos de Cocoon.'), true); return; }
  toast(t('Envoi de « {name} »…', { name: file.name }));
  try {
    const { key } = await api('/api/custom-video', { body: file });
    const entry = { key, source: 'custom', kind: 'Ma vidéo', role: 'video', width: 0, height: 0, detail: file.name };
    S.custom.unshift(entry);
    S.role = 'video';
    S.kind = 'role';
    renderSlots();
    openVideoPanel(entry);
  } catch (error) { toast(error.message, true); }
}

function removeRole(role) {
  if (S.game.images[role]) S.pending[role] = { key: '' };
  else delete S.pending[role];
  afterPendingChange();
}

function afterPendingChange() {
  renderSlots();
  renderCandidates();
  updateSaveBar();
}

function updateSaveBar() {
  const count = pendingCount();
  $('saveBar').hidden = count === 0;
  $('saveInfo').textContent = t('{n} modification(s) à enregistrer', { n: count });
}

/* --- Recherche --- */

const GOOD_MATCH = 0.66;      // même seuil que NameMatch.Accept côté serveur
const MATCHES_SHOWN = 6;
const sourceRank = (source) => Object.keys(SOURCE_NAMES).indexOf(source);
const addNotice = (text) => $('notices').append(h('div', { class: 'notice' }, text));

/** Sans clé SteamGridDB, tout marche déjà : une simple astuce, que l'on peut fermer pour de bon. */
function keyTip() {
  if (localStorage.getItem('keyTip') === 'off') return;
  const tip = h('div', { class: 'tip' }, h('span', {}, '💡 ' + t('Avec une clé SteamGridDB (gratuite), RetroScrap trouve beaucoup plus de logos.')),
    h('button', { type: 'button', onclick: () => { $('openSettings').click(); showTab('sources'); } }, t('Obtenir ma clé gratuite')),
    h('button', { type: 'button', title: t('Fermer'), 'aria-label': t('Fermer'), onclick: () => { localStorage.setItem('keyTip', 'off'); tip.remove(); } }, '✕'));
  $('notices').append(tip);
}

/** Chaque source affiche ses images dès qu'elle répond, sans attendre les autres. */
async function runSearch() {
  const query = $('query').value.trim();
  if (!query || !S.game) return;
  const seq = ++S.searchSeq;
  const system = $('lrSystem').value;
  const checked = [...document.querySelectorAll('[data-source]:checked')].map((c) => c.dataset.source);
  const withoutKey = checked.includes('sgdb') && !S.state.settings.hasSgdbKey;
  const sources = checked.filter((source) => source === 'libretro' ? system : source !== 'sgdb' || !withoutKey);

  S.matches = [];
  S.selected.clear();
  S.media.clear();
  S.limit = PAGE;
  S.loading = sources.length;
  S.allMatches = false;
  S.infoFor = null;
  seen.chips.clear();
  seen.cards.clear();
  S.archive = null;
  $('notices').replaceChildren();
  if (withoutKey) keyTip();
  $('infoSummary').textContent = t('Propositions de description');
  $('infoSuggestions').replaceChildren();
  renderMatches();
  renderCandidates();

  await Promise.all([...sources.map(async (source) => {
    try {
      const hits = await api('/api/search', { json: { source, query, system } });
      if (seq !== S.searchSeq) return;
      S.matches.push(...hits);
      S.matches.sort((a, b) => b.score - a.score || sourceRank(a.source) - sourceRank(b.source));
      // Présélectionné seulement si le nom correspond vraiment : « Pokémon Rouge » n'est pas « Pokémon Émeraude ».
      const best = hits[0]?.score >= GOOD_MATCH ? hits[0] : null;
      if (best) S.selected.add(matchId(best));
      renderMatches();
      if (best) await loadMedia(best, seq);
    } catch (error) {
      if (seq === S.searchSeq) addNotice(colon(sourceName(source), error.message));
    } finally {
      if (seq === S.searchSeq) { S.loading--; renderCandidates(); }
    }
  }), S.role === 'video' && !onAndroid() ? loadArchiveVideos() : null]);
  if (seq !== S.searchSeq) return;
  // Aucun nom assez proche : on montre quand même le premier résultat, à l'utilisateur de juger.
  if (!S.selected.size && S.matches.length) await toggleMatch(S.matches[0]);
  if (seq === S.searchSeq) ensureInfo();
}

/** Les descriptions ne sont cherchées que si leur bloc est ouvert. */
function ensureInfo() {
  if (!S.game || isCocoon() || !$('infoBox').open || S.loading > 0 || S.infoFor === S.searchSeq) return;
  const query = $('query').value.trim();
  if (!query) return;
  S.infoFor = S.searchSeq;
  loadInfoSuggestions(S.searchSeq, query);
}

const matchId = (m) => `${m.source}:${m.id}`;

/** Ajoute ou retire les images d'un des jeux trouvés. */
async function toggleMatch(match) {
  const id = matchId(match);
  const seq = S.searchSeq;
  if (S.selected.has(id)) S.selected.delete(id); else S.selected.add(id);
  S.limit = PAGE;
  renderMatches();
  if (S.selected.has(id) && !S.media.has(id)) {
    S.loading++;
    renderCandidates();
    await loadMedia(match, seq);
    if (seq === S.searchSeq) S.loading--;
  }
  if (seq === S.searchSeq) renderCandidates();
}

function renderMatches() {
  // Les plus proches seulement, plus ceux qui sont cochés ; le reste se déplie à la demande.
  const shown = S.matches.filter((m, i) => S.allMatches || i < MATCHES_SHOWN || S.selected.has(matchId(m)));
  const chips = shown.map((match) => {
    const id = matchId(match);
    return h('button', {
      class: 'chip' + (S.selected.has(id) ? ' on' : '') + appear('chips', id),
      type: 'button',
      onclick: () => toggleMatch(match),
    }, match.name, h('small', {}, [sourceName(match.source), match.detail !== sourceName(match.source) ? match.detail : ''].filter(Boolean).join(' · ')));
  });
  const rest = S.matches.length - shown.length;
  if (rest > 0) chips.push(h('button', { class: 'chip chip-more', type: 'button', onclick: () => { S.allMatches = true; renderMatches(); } }, t('+ {n} autres jeux', { n: rest })));
  $('matches').replaceChildren(...chips);
}

async function loadMedia(match, seq) {
  try {
    const list = await api('/api/media?' + q({ source: match.source, id: match.id }));
    if (seq === S.searchSeq) S.media.set(matchId(match), list);
  } catch (error) {
    if (seq !== S.searchSeq) return;
    S.media.set(matchId(match), []);
    addNotice(colon(sourceName(match.source), error.message));
  }
}

function allCandidates() {
  const fromSearch = S.matches.filter((m) => S.selected.has(matchId(m))).flatMap((m) => S.media.get(matchId(m)) ?? []);
  return [...(S.libraryVideos ?? []), ...S.custom, ...fromSearch, ...(S.archive?.items ?? [])];
}

/** Mélange les groupes en gardant l'ordre de chacun : la première page montre le meilleur de chaque source. */
function interleave(list, groupOf) {
  const groups = new Map();
  for (const item of list) {
    const key = groupOf(item);
    if (!groups.has(key)) groups.set(key, []);
    groups.get(key).push(item);
  }
  const result = [];
  for (let i = 0; result.length < list.length; i++) for (const group of groups.values()) if (i < group.length) result.push(group[i]);
  return result;
}

/** Cocoon : icône carrée de préférence, sinon la pochette ; bannière très large de préférence. */
const isSquare = (c) => c.width > 0 && c.width === c.height;
function cocoonCandidates(found) {
  const [best, others] = S.role === 'thumbnail'
    ? [found.filter((c) => c.kind === 'Grille' && isSquare(c)), found.filter((c) => c.role === 'thumbnail')]
    : [found.filter((c) => c.kind === 'Hero'), found.filter((c) => c.kind === 'Bannière' || (c.kind === 'Grille' && c.width > c.height))];
  return [...interleave(best, (c) => c.source), ...interleave(others, (c) => c.source + c.kind)];
}

/** Propositions de l'onglet ouvert, les plus intéressantes d'abord. */
function orderedCandidates(all) {
  const custom = all.filter((c) => c.source === 'custom');
  const found = all.filter((c) => c.source !== 'custom');
  if (S.kind === 'all') return [...custom, ...interleave(found, (c) => c.source + c.kind)];
  if (S.kind !== 'role') return [...custom, ...found.filter((c) => c.kind === S.kind)];
  if (S.role === 'video') return all;
  if (S.role === 'thumbnail' || S.role === 'fanart') return [...custom, ...cocoonCandidates(found)];
  if (S.role !== 'image') return [...custom, ...interleave(found.filter((c) => c.role === S.role), (c) => c.source)];

  // Image : le type préféré d'abord, puis les autres images dans le meilleur format disponible (4:3 avant 16:9).
  const { match } = IMAGE_STYLES.find((s) => s.id === S.style);
  const preferred = found.filter(match).sort((a, b) => imageTier(a) - imageTier(b));
  const others = found.filter((c) => c.role === 'image' && !match(c));
  const tier = Math.min(...others.map(imageTier));
  return [...custom, ...interleave(preferred, (c) => c.source), ...interleave(others.filter((c) => imageTier(c) === tier), (c) => c.source)];
}

function renderCandidates() {
  if (!S.game) return;
  // Les vidéos n'apparaissent que dans la case Vidéo, et inversement.
  const videoRole = S.role === 'video';
  // FFmpeg, qui prépare les extraits, n'existe pas sur Android : on peut y voir la vidéo du jeu et la retirer, pas en ajouter.
  if (videoRole && onAndroid()) {
    $('kinds').replaceChildren();
    $('styleRow').hidden = $('moreCandidates').hidden = true;
    $('candidates').replaceChildren(h('div', { class: 'loading done' }, t('Pour ajouter une vidéo, utilise RetroScrap sur un PC Windows. Ici, tu peux voir celle du jeu ou la retirer.')));
    return;
  }
  const all = allCandidates().filter((c) => (c.role === 'video') === videoRole);
  const kinds = [...new Set(all.filter((c) => c.source !== 'custom').map((c) => c.kind))];
  if (S.kind !== 'role' && S.kind !== 'all' && !kinds.includes(S.kind)) S.kind = 'role';

  const tabs = [['role', t('Pour : {role}', { role: roles().find((r) => r.id === S.role).label })], ['all', t('Tout')], ...kinds.map((k) => [k, t(k)])];
  $('kinds').replaceChildren(...tabs.map(([id, label]) => h('button', {
    class: S.kind === id ? 'on' : '', type: 'button',
    onclick: () => { S.kind = id; S.limit = PAGE; renderCandidates(); },
  }, label)));
  $('styleRow').hidden = S.role !== 'image' || S.kind !== 'role';

  const shown = orderedCandidates(all);
  const rest = shown.length - S.limit;
  $('moreCandidates').hidden = rest <= 0;
  if (rest > 0) $('moreCandidates').textContent = t('Afficher {n} de plus (encore {rest})', { n: Math.min(PAGE, rest), rest });
  const grid = $('candidates');
  if ((S.loading > 0 || (videoRole && S.archive?.loading)) && !shown.length) {
    grid.replaceChildren(h('div', { class: 'loading' }, videoRole ? t('Recherche de vidéos (Steam, Archive.org)…') : t('Chargement des images…')));
    return;
  }
  if (!shown.length) {
    grid.replaceChildren(h('div', { class: 'loading done' }, videoRole
      ? t('Aucune vidéo trouvée sur Steam ni sur Archive.org. Essaie un autre nom (en anglais, « trailer », « gameplay »…) ou « Vidéo du PC… ».')
      : S.matches.length
      ? t('Aucune image de ce type. Essaie l’onglet « Tout » ou un autre résultat.')
      : t('Rien trouvé. Essaie un autre nom, en anglais par exemple, ou Google Images.')));
    return;
  }
  grid.replaceChildren(...shown.slice(0, S.limit).map(candidateCard));
}

function candidateCard(candidate, index = 0) {
  const assigned = roles().filter((r) => S.pending[r.id]?.key === candidate.key);
  if (candidate.role === 'video' && S.videoSource?.key === candidate.key) assigned.push({ label: t('Sélectionnée') });
  const preview = candidate.source === 'library'
    ? h('video', { src: candidate.preview + '#t=3', muted: true, preload: 'metadata' })
    : candidate.source === 'custom' && candidate.role === 'video'
    ? h('span', {}, '🎬')
    : h('img', { loading: 'lazy', alt: t(candidate.kind), src: `/api/proxy?key=${candidate.key}`, onerror: () => card.remove() });
  // Le format reste juste même quand seules les dimensions de l'aperçu sont connues.
  const size = !candidate.width ? ''
    : candidate.role === 'image' ? ratioName(candidate.width, candidate.height)
    : `${candidate.width}×${candidate.height}`;
  const meta = [size, candidate.detail].filter(Boolean).join(' · ');
  // Vidéos : le titre d'abord, bien lisible ; source et durée en dessous.
  const caption = candidate.role === 'video'
    ? h('div', { class: 'meta video-meta' },
      h('b', {}, candidate.title || candidate.detail || t(candidate.kind)),
      h('span', {}, [sourceName(candidate.source), candidate.length, candidate.preview ? '▶ ' + t('aperçu') : ''].filter(Boolean).join(' · ')))
    : h('div', { class: 'meta' }, h('b', {}, t(candidate.kind)), ` · ${sourceName(candidate.source)}${meta ? ' · ' + meta : ''}`);
  const card = h('button', {
    class: 'card' + (assigned.length ? ' chosen' : '') + appear('cards', candidate.key),
    style: '--i:' + Math.min(index, 24),
    type: 'button',
    title: candidate.role === 'video' ? (candidate.title || candidate.detail) : `${sourceName(candidate.source)} — ${t(candidate.kind)}${meta ? ' — ' + meta : ''}`,
    onclick: () => choose(candidate),
  },
    h('div', { class: 'thumb' }, preview),
    caption,
    assigned.length ? h('span', { class: 'tag' }, assigned.map((r) => r.label).join(', ')) : null,
  );
  return card;
}

function choose(candidate) {
  if (candidate.source === 'library') {
    S.pending.video = { key: candidate.key };
    afterPendingChange();
    toast(t('Vidéo déjà prête : enregistre pour l’envoyer sur la console.'));
    return;
  }
  if (candidate.role === 'video') { openVideoPanel(candidate); return; }
  if (S.pending[S.role]?.key === candidate.key) delete S.pending[S.role];
  else S.pending[S.role] = { key: candidate.key };
  afterPendingChange();
}

function addCustom(key) {
  if (!S.custom.some((c) => c.key === key)) {
    S.custom.unshift({ key, source: 'custom', kind: 'Mon image', role: '*', width: 0, height: 0, detail: '' });
  }
  S.pending[S.role] = { key };
  afterPendingChange();
  toast(t('Image ajoutée. Enregistre pour l’envoyer sur la console.'));
}

async function uploadBlob(blob) {
  try {
    const { key } = await api('/api/custom-file', { body: blob });
    addCustom(key);
  } catch (error) { toast(error.message, true); }
}

/* --- Enregistrement, renommage --- */

/** Remplace un jeu par sa version à jour, sans relire tout le système sur la console. */
function replaceGame(game) {
  const index = S.games.findIndex((g) => g.path === game.path);
  if (index >= 0) S.games[index] = game; else S.games.push(game);
}

const isIncomplete = (game) => (isCocoon() ? ['thumbnail', 'fanart', 'marquee'] : ['image', 'marquee']).some((id) => !game.images[id]);

/** Prochain jeu affiché à qui il manque une image ou un logo, en repartant du début de la liste si besoin. */
function nextIncomplete(path) {
  const list = visibleGames();
  const from = list.findIndex((g) => g.path === path);
  return [...list.slice(from + 1), ...list.slice(0, Math.max(0, from))].find((g) => isIncomplete(g) && g.path !== path);
}

async function save(thenNext = false) {
  const selections = Object.fromEntries(Object.entries(S.pending).map(([role, p]) => [role, p.key]));
  const desc = descChanged() ? $('desc').value : null;
  const releaseDate = dateChanged() ? $('date').value : null;
  const button = $('save');
  button.disabled = $('saveNext').disabled = true;
  button.textContent = t('Envoi…');
  try {
    const path = S.game.path;
    const { game } = await api('/api/apply', { json: { profile: S.profileId, system: S.system.id, game: path, selections, desc, releaseDate } });
    S.pending = {};
    S.version = Date.now();
    const next = thenNext ? nextIncomplete(path) : null;   // avant la mise à jour : le filtre pourrait masquer ce jeu
    replaceGame(game);
    if (S.game?.path === path) S.game = game;
    refreshRow(game);
    renderAutoCount();
    fillInfo();
    toast(profile().mode === 'ssh'
      ? t('Enregistré. Utilise « Recharger la console » pour voir le résultat.')
      : profile().mode === 'ftp' ? t('Enregistré sur la console.') : t('Enregistré sur la carte SD.'));
    if (next) { selectGame(S.games.find((g) => g.path === next.path)); showRow(next.path); return; }
    if (thenNext) toast(t('Enregistré. Tous les jeux de la liste ont une image et un logo.'));
    renderHeader();
    renderSlots();
    renderCandidates();
  } catch (error) {
    toast(error.message, true);
  } finally {
    button.disabled = $('saveNext').disabled = false;
    button.textContent = t('Enregistrer sur la console');
  }
}

async function rename(newName) {
  try {
    const { path, saves } = await api('/api/rename', {
      json: { profile: S.profileId, system: S.system.id, game: S.game.path, newName },
    });
    S.version = Date.now();
    await loadGames(path);
    toast(saves ? t('Jeu renommé avec ses sauvegardes ({n} fichier(s)).', { n: saves }) : t('Jeu renommé.'));
  } catch (error) { toast(error.message, true); }
}

/* --- Paramètres --- */

let editing = null;
let editShape = null;   // choix de la forme dans la fiche ouverte
let consolesChanged = false;

function fillSettings() {
  const s = S.state.settings;
  $('sgdbKey').value = '';
  $('sgdbKey').placeholder = s.hasSgdbKey ? '●●●●●●●● ' + t('(enregistrée)') : t('À saisir');
  $('getSgdb').classList.toggle('primary', !s.hasSgdbKey);
  $('maxWidth').value = s.maxImageWidth;
  $('checkUpdates').checked = s.checkUpdates;
  const target = S.state.profiles.find((p) => p.id === editing) ?? profile() ?? S.state.profiles[0];
  fillProfile(target ?? null);
}

const osPreset = (id) => S.state.osPresets.find((p) => p.id === id);
/** « Knulli · 192.168.1.42 », ou « Carte SD · E:\\roms ». */
const consoleDetails = (p) => p.mode === 'local' ? `${t('Carte SD')} · ${p.localRoot || t('dossier à indiquer')}` : `${osName(p.os)} · ${p.host || t('IP à renseigner')}`;
const osName = (id) => (id === 'auto' ? t('Système à détecter') : id === 'other' ? t('Autre') : osPreset(id)?.name ?? id);

/** Liste des consoles à gauche de l'écran Paramètres ; « null » = nouvelle console en cours de création. */
function renderProfileList() {
  const items = S.state.profiles.map((p) => h('button', {
    type: 'button', class: 'pitem shaped' + (p.id === editing ? ' on' : ''),
    onclick: () => withFeedback(async () => {
      if (p.id === editing) return null;
      await saveAll();
      fillProfile(S.state.profiles.find((x) => x.id === p.id));
      return null;
    }),
  },
    shapeIcon(shapeOf(p)),
    h('b', {}, p.name || t('Sans nom')),
    h('span', { title: consoleDetails(p) }, consoleDetails(p))));
  $('pList').replaceChildren(...items);
  $('pNew').classList.toggle('on', !editing);
}

/** Remplit d'office ce qui est connu pour ce système : dossier des jeux, utilisateur, rechargement. */
function applyPreset(os) {
  const preset = osPreset(os);
  if (preset) {
    $('pRoot').value = preset.root;
    $('pReload').value = preset.reload;
    $('pUser').value = preset.user;
  }
  updatePasswordHint();
}

/** Le mot de passe par défaut du système est seulement suggéré : c'est à toi de le saisir. */
function updatePasswordHint() {
  const saved = S.state.profiles.find((p) => p.id === editing)?.hasPassword;
  const hint = osPreset($('pOs').value)?.passwordHint;
  $('pPassword').placeholder = saved ? '●●●●●●●● ' + t('(enregistré)') : $('pMode').value === 'ftp' ? t('Affiché dans l’application FTP') : hint ? t('Par défaut sur {os} : {hint}', { os: osName($('pOs').value), hint }) : t('Ex. : linux sur Knulli');
}

/** Connexion à la console pour reconnaître son système ; met le profil à jour. */
async function detectOs() {
  if (!$('pHost').value.trim()) throw new Error(t('Indique d’abord l’adresse IP de la console.'));
  await saveAll();
  const result = await api(`/api/profiles/${editing}/detect`, {});
  S.state = result.state;
  fillProfile(S.state.profiles.find((p) => p.id === editing));
  renderProfiles();
  consolesChanged = true;
  return result.message;
}

/** Cherche les consoles allumées sur le réseau ; cliquer sur l'une d'elles remplit son adresse. */
async function scanNetwork() {
  const list = $('scanList');
  $('pScan').disabled = true;
  list.hidden = false;
  list.replaceChildren(h('p', { class: 'muted' }, t('Recherche sur le réseau… (quelques secondes)')));
  try {
    const found = await api('/api/scan', {});
    list.replaceChildren(...found.map((f) => h('button', { type: 'button', class: 'pitem', onclick: () => withFeedback(() => useFound(f)) },
      h('b', {}, f.profileName ?? (f.name || t('Appareil sans nom'))),
      h('span', {}, [f.host + (f.port === 22 ? '' : ':' + f.port), f.mode === 'ftp' ? 'FTP' : '', f.profileName ? f.name : '', f.os ? osName(f.os) : '',
        f.moved ? t('nouvelle adresse de cette console') : f.profileId ? t('déjà enregistrée') : ''].filter(Boolean).join(' · ')))));
    list.append(h('p', { class: 'muted' }, found.length
      ? t('Ta console n’est pas dans la liste ? Vérifie que le Wi-Fi et SSH sont activés dans ses réglages (sur Android, que son application FTP est ouverte), puis relance la recherche.')
      : t('Aucune console trouvée. Vérifie qu’elle est allumée, sur le même réseau que ce PC, et que SSH est activé dans ses réglages (sur Android, que son application FTP est ouverte).')));
  } catch (error) {
    list.hidden = true;
    throw error;
  } finally { $('pScan').disabled = false; }
}

async function useFound(found) {
  if (found.profileId && found.profileId !== editing) {
    // Console déjà enregistrée : on ouvre sa fiche au lieu d'en créer une deuxième.
    if (editing) await saveAll();
    fillProfile(S.state.profiles.find((p) => p.id === found.profileId));
  }
  $('pHost').value = found.host;
  $('pPort').value = found.port;
  $('pMode').value = found.mode;
  updateModeFields();
  if (found.os && $('pOs').value === 'auto') {
    $('pOs').value = found.os;
    applyPreset(found.os);
  }
  $('scanList').hidden = true;
  return found.profileId && !found.moved ? '' : t('Adresse {ip} reprise. Complète le mot de passe si besoin, puis enregistre.', { ip: found.host });
}

/** Sans console : l'ajout guidé (setup.js) ; sinon, la fiche de la console. */
function fillProfile(p) {
  editing = p?.id ?? null;
  $('editView').hidden = !p;
  $('addView').hidden = !!p;
  if (!p) startAdding(); else stopAdding();
  $('scanList').hidden = true;
  $('pName').value = p?.name ?? '';
  editShape = shapePicker(p?.shape ?? '', () => guessFor($('pName').value, p?.model));
  $('pShapes').replaceChildren(h('span', {}, t('Forme de la console')), editShape.node);
  $('pOs').value = p?.os ?? 'auto';
  $('pMode').value = p?.mode ?? 'ssh';
  $('pHost').value = p?.host ?? '';
  $('pPort').value = p?.port ?? 22;
  $('pUser').value = p?.user ?? '';
  $('pPassword').value = '';
  $('pPassword').placeholder = p?.hasPassword ? '●●●●●●●● ' + t('(enregistré)') : t('À saisir');
  $('pKey').value = p?.keyFile ?? '';
  $('pRoot').value = p?.sshRoot ?? '';
  $('pReload').value = p?.reloadCommand ?? '';
  $('pLocal').value = p?.localRoot ?? '';
  updateModeFields();
  renderProfileList();
  updatePasswordHint();
}

function updateModeFields() {
  const mode = $('pMode').value;
  $('sshFields').hidden = mode === 'local';
  $('localFields').hidden = mode !== 'local';
  // Le FTP n'a ni clé, ni moyen de relancer le menu de la console.
  $('pKeyRow').hidden = $('pReloadRow').hidden = mode === 'ftp';
}

/** Le port habituel suit le type de connexion, sauf s'il a été changé à la main. */
function changeMode() {
  const port = $('pPort');
  if ($('pMode').value === 'ftp' && Number(port.value) === 22) port.value = FTP_PORTS[0];
  if ($('pMode').value === 'ssh' && FTP_PORTS.includes(Number(port.value))) port.value = 22;
  updateModeFields();
  updatePasswordHint();
}

/** Enregistre tout l'écran d'un coup, pour qu'aucun champ saisi ne soit perdu. */
async function saveAll() {
  S.state = await api('/api/settings', {
    json: { sgdbKey: $('sgdbKey').value || null, maxImageWidth: Number($('maxWidth').value) || 0, checkUpdates: $('checkUpdates').checked },
  });
  if (editing) {
    S.state = await api('/api/profiles', {
      json: {
        id: editing, name: $('pName').value || 'Console', os: $('pOs').value, mode: $('pMode').value,
        host: $('pHost').value, port: Number($('pPort').value) || 22, user: $('pUser').value,
        password: $('pPassword').value || null, sshRoot: $('pRoot').value,
        localRoot: $('pLocal').value, reloadCommand: $('pReload').value, keyFile: $('pKey').value,
        shape: editShape.value(),
      },
    });
    consolesChanged = true;
    fillSettings();
  } else {
    $('sgdbKey').value = '';
  }
  renderProfiles();
}

async function withFeedback(action) {
  try {
    const message = await action();
    if (message) toast(message);
  } catch (error) { toast(error.message, true); }
}

/* --- Événements --- */

$('profile').addEventListener('change', (e) => {
  if (!confirmDiscard()) { e.target.value = S.profileId; return; }
  openConsole(e.target.value);
});
$('refresh').addEventListener('click', () => { if (confirmDiscard()) { S.pending = {}; loadSystems(); } });
$('reload').addEventListener('click', () => withFeedback(async () => (await api('/api/reload/' + S.profileId, {})).message));
$('filter').addEventListener('input', () => { $('games').scrollTop = 0; renderGames(); });
// Flèches haut et bas : d'une ligne à l'autre, dans la liste des systèmes comme dans celle des jeux.
for (const id of ['systems', 'games']) $(id).addEventListener('keydown', (e) => {
  const next = { ArrowDown: 'nextElementSibling', ArrowUp: 'previousElementSibling' }[e.key];
  const row = next && e.target.closest('.item')?.[next];
  if (!row?.matches('button')) return;
  e.preventDefault();
  row.focus();
});
$('missing').addEventListener('change', renderGames);
$('showHidden').addEventListener('change', renderGames);
$('hideScripts').addEventListener('click', () => {
  const scripts = S.games.filter((g) => g.folder && !g.hidden);
  const preview = scripts.slice(0, 15).map((g) => '• ' + g.path).join('\n');
  const more = scripts.length > 15 ? '\n' + t('… et {n} autre(s)', { n: scripts.length - 15 }) : '';
  if (confirm(t('Masquer ces {n} scripts sur la console ? Aucun fichier n’est supprimé.', { n: scripts.length }) + `\n\n${preview}${more}`)) {
    setHidden(scripts.map((g) => g.path), true, S.game?.path);
  }
});
$('toggleHidden').addEventListener('click', () => {
  if (!confirmDiscard()) return;
  S.pending = {};
  updateSaveBar();
  setHidden([S.game.path], !S.game.hidden, S.game.path);
});
$('searchForm').addEventListener('submit', (e) => { e.preventDefault(); runSearch(); });
$('cancel').addEventListener('click', () => { S.pending = {}; fillInfo(); afterPendingChange(); });
$('desc').addEventListener('input', onInfoInput);
$('date').addEventListener('input', onInfoInput);
$('clearDate').addEventListener('click', () => { $('date').value = ''; onInfoInput(); });
$('save').addEventListener('click', () => save());
$('saveNext').addEventListener('click', () => save(true));
$('infoBox').addEventListener('toggle', ensureInfo);
$('moreCandidates').addEventListener('click', () => { S.limit += PAGE; renderCandidates(); });
$('imageStyle').replaceChildren(...IMAGE_STYLES.map((s) => h('option', { value: s.id }, t(s.label))));
$('imageStyle').value = S.style;
$('imageStyle').addEventListener('change', (e) => { setImageStyle(e.target.value); renderCandidates(); });

$('google').addEventListener('click', () => withFeedback(async () => {
  await api('/api/google', { json: { query: `${$('query').value} game logo artwork` } });
  return t('Copie une image dans le navigateur, puis reviens ici et fais Ctrl+V.');
}));
$('addUrl').addEventListener('click', () => withFeedback(async () => {
  const url = $('customUrl').value.trim();
  if (!url) return null;
  const { key } = await api('/api/custom-url', { json: { url } });
  $('customUrl').value = '';
  addCustom(key);
  return null;
}));
$('customVideo').addEventListener('change', (e) => {
  if (e.target.files[0]) uploadVideo(e.target.files[0]);
  e.target.value = '';
});
$('prepareVideo').addEventListener('click', prepareVideo);
$('useCurrentTime').addEventListener('click', () => {
  $('videoStart').value = formatTime($('videoPreview').currentTime);
  $('videoPreview').pause();
});
$('customFile').addEventListener('change', (e) => {
  if (e.target.files[0]) uploadBlob(e.target.files[0]);
  e.target.value = '';
});
document.addEventListener('paste', (e) => {
  if (!S.game || document.querySelector('dialog[open]')) return;
  const item = [...e.clipboardData.items].find((i) => i.type.startsWith('image/'));
  if (item) { e.preventDefault(); uploadBlob(item.getAsFile()); }
});

$('rename').addEventListener('click', () => {
  const nameOnly = S.system.nameOnly;
  const extension = S.game.file.match(/\.[^.]+$/)?.[0] ?? '';
  $('renameHelp').textContent = nameOnly
    ? t('Sur ce système, le fichier doit garder son nom exact (« {file} ») pour que le jeu démarre : seul le nom affiché sur la console change.', { file: S.game.file })
    : S.game.isPort
      ? t('Renomme le fichier « {file} » (l’extension {ext} est conservée) et met à jour la liste des jeux et PortMaster.', { file: S.game.file, ext: extension })
      : t('Renomme le fichier « {file} » (l’extension {ext} est conservée), ses images et ses sauvegardes, et met à jour la liste des jeux.', { file: S.game.file, ext: extension });
  $('renameInput').value = nameOnly ? S.game.name : S.game.file.replace(/\.[^.]+$/, '');
  $('renameDialog').showModal();
  $('renameInput').select();
});
$('renameDialog').addEventListener('close', () => {
  if ($('renameDialog').returnValue === 'ok') rename($('renameInput').value);
});

function showTab(name) {
  document.querySelectorAll('#settings .tab').forEach((t) => t.classList.toggle('on', t.dataset.tab === name));
  document.querySelectorAll('#settings .pane').forEach((p) => { p.hidden = p.dataset.pane !== name; });
}
document.querySelectorAll('#settings .tab').forEach((t) => t.addEventListener('click', () => showTab(t.dataset.tab)));

$('openSettings').addEventListener('click', async () => {
  fillSettings();
  showTab('consoles');
  loadCacheInfo();
  loadFfmpeg();
  loadWebview();
  loadUpdate();
  renderLook();
  $('settings').showModal();
  const drives = await api('/api/drives').catch(() => []);
  $('drives').replaceChildren(...drives.map((d) => h('option', { value: d })));
});
$('settings').addEventListener('close', () => {
  if ($('settings').open) return;   // rouverts avant que cet évènement n'arrive : ne pas interrompre un ajout en cours
  stopAdding();
  if (consolesChanged) loadSystems();
  consolesChanged = false;
});
$('pMode').addEventListener('change', changeMode);
$('pName').addEventListener('input', () => editShape?.refresh());
$('pOs').addEventListener('change', (e) => applyPreset(e.target.value));
$('pDetect').addEventListener('click', () => withFeedback(detectOs));
$('pScan').addEventListener('click', () => withFeedback(scanNetwork));
$('pNew').addEventListener('click', () => withFeedback(async () => {
  await saveAll();
  fillProfile(null);
  return null;
}));

/** Une console encore « à détecter » l'est au moment d'enregistrer ou de tester. */
const needsDetection = () => $('pOs').value === 'auto' && $('pMode').value !== 'local' && $('pHost').value.trim();
$('pDelete').addEventListener('click', () => withFeedback(async () => {
  if (!editing || !confirm(t('Supprimer la console « {name} » de RetroScrap ? Rien n’est effacé sur la console.', { name: $('pName').value }))) return null;
  S.state = await api('/api/profiles/' + editing, { method: 'DELETE' });
  editing = null;
  consolesChanged = true;
  fillSettings();
  renderProfiles();
  return t('Console supprimée.');
}));
$('pTest').addEventListener('click', () => withFeedback(async () => {
  const detected = needsDetection() ? await detectOs() + ' ' : '';
  await saveAll();
  return detected + (await api('/api/connect/' + editing, {})).message;
}));
$('pInstallKey').addEventListener('click', () => withFeedback(async () => {
  $('pInstallKey').disabled = true;
  try {
    await saveAll();
    const { message, state } = await api(`/api/profiles/${editing}/key`, {});
    S.state = state;
    fillProfile(S.state.profiles.find((p) => p.id === editing));
    return message;
  } finally { $('pInstallKey').disabled = false; }
}));
$('saveSettings').addEventListener('click', () => withFeedback(async () => {
  // Une console saisie à la main puis validée avec ce bouton est ajoutée aussi.
  if (!editing && $('mHost').value.trim()) { await saveAll(); return addManually(); }
  const detected = needsDetection() ? await detectOs() : '';
  await saveAll();
  $('settings').close();
  return detected || t('Paramètres enregistrés.');
}));
$('testSgdb').addEventListener('click', () => withFeedback(async () => {
  await saveAll();
  return (await api('/api/test/sgdb', {})).message;
}));

/* --- Démarrage --- */

async function start() {
  translateDom();
  fillLanguages();
  S.state = await api('/api/state');
  $('pOs').replaceChildren(
    h('option', { value: 'auto' }, '🔍 ' + t('À détecter automatiquement')),
    ...S.state.osPresets.map((p) => h('option', { value: p.id }, osName(p.id))),
  );
  $('lrSystem').replaceChildren(
    h('option', { value: '' }, t('Libretro : aucun système')),
    ...S.state.libretroSystems.map((name) => h('option', { value: name }, name)),
  );
  renderProfiles();
  startUpdates();
  // Premier lancement : on ouvre directement l'ajout d'une console.
  if (!S.state.profiles.length) $('openSettings').click();
  document.dispatchEvent(new Event('started'));
}
// Les fichiers suivants (shapes.js, update.js…) doivent être chargés avant de commencer.
document.addEventListener('DOMContentLoaded', () => start().catch((error) => setStatus(error.message, 'bad')));

/* --- Cache --- */

const megabytes = (bytes) => bytes >= 1 << 30 ? `${(bytes / (1 << 30)).toFixed(1)} ${t('Go')}` : `${Math.round(bytes / (1 << 20))} ${t('Mo')}`;

function showCacheInfo(usage) {
  $('cacheInfo').textContent =
    colon(t('Images'), `${megabytes(usage.images)} / ${megabytes(usage.imageLimit)}`) + ' · ' + colon(t('Vidéos'), `${megabytes(usage.videos)} / ${megabytes(usage.videoLimit)}`)
    + ' — ' + t('les fichiers les moins utilisés sont supprimés automatiquement au-delà.');
}

async function loadCacheInfo() {
  try { showCacheInfo(await api('/api/cache')); } catch { $('cacheInfo').textContent = ''; }
}

$('clearCache').addEventListener('click', () => withFeedback(async () => {
  if (!confirm(t('Vider le cache ? Les images et vidéos déjà téléchargées ou préparées seront supprimées du PC (rien n’est effacé sur les consoles).'))) return null;
  showCacheInfo(await api('/api/cache/clear', {}));
  S.libraryVideos = null;
  return t('Cache vidé.');
}));

/* --- Envoi de jeux par glisser-déposer --- */

const JUNK_FILES = new Set(['thumbs.db', 'desktop.ini', '.ds_store']);
const isJunk = (name) => JUNK_FILES.has(name.toLowerCase()) || name.startsWith('._') || name === '__MACOSX';
let upload = null;   // envoi en cours

function readDirectory(reader) {
  return new Promise((resolve, reject) => reader.readEntries(resolve, reject));
}

/** Liste les fichiers d'un élément déposé, dossiers compris, avec leur chemin relatif. */
async function collectEntry(entry, prefix, out) {
  if (isJunk(entry.name)) return;
  const rel = prefix ? `${prefix}/${entry.name}` : entry.name;
  if (entry.isFile) {
    out.push({ rel, file: await new Promise((resolve, reject) => entry.file(resolve, reject)) });
    return;
  }
  const reader = entry.createReader();
  for (let batch = await readDirectory(reader); batch.length; batch = await readDirectory(reader)) {
    for (const child of batch) await collectEntry(child, rel, out);
  }
}

/** « 45 s », « 3 min 20 s », « 1 h 05 min ». */
function formatDuration(seconds) {
  seconds = Math.max(1, Math.round(seconds));
  if (seconds < 60) return `${seconds} s`;
  const minutes = Math.floor(seconds / 60);
  if (minutes < 60) return `${minutes} min ${String(seconds % 60).padStart(2, '0')} s`;
  return `${Math.floor(minutes / 60)} h ${String(minutes % 60).padStart(2, '0')} min`;
}

const STALLED = 6;             // secondes sans réponse avant de le dire
const SMALL_FILE = 2_000_000;  // en dessous, plusieurs fichiers partent en même temps
const stalledText = (seconds) => t('La console ne répond plus : reprise automatique dès son retour ({time}).', { time: formatDuration(seconds) });

function showUpload() {
  const box = $('uploadBox');
  if (!upload) { box.hidden = true; return; }
  const host = $('files').open ? $('filesUploadSlot') : document.body;
  if (box.parentNode !== host) host.append(box);
  box.classList.toggle('inline', host !== document.body);
  const { files, total, active, pause } = upload;
  const jobs = [...active];
  const done = upload.sentBytes + jobs.reduce((n, job) => n + job.done, 0);
  const idle = jobs.length ? Math.min(...jobs.map((job) => job.idle)) : 0;

  // Débit des 20 dernières secondes utiles : une coupure ou un passage lent ne fausse pas l'estimation.
  const now = Date.now();
  if (idle < STALLED && !pause) upload.moving += (now - upload.tick) / 1000;
  upload.tick = now;
  const samples = upload.samples;
  samples.push({ at: upload.moving, done });
  while (samples.length > 2 && upload.moving - samples[1].at > 20) samples.shift();
  const span = upload.moving - samples[0].at;
  const speed = span > 0 ? Math.max(0, done - samples[0].done) / span : 0;
  const eta = upload.moving >= 2 && speed > 0 ? ' · ' + t('reste environ {time}', { time: formatDuration((total - done) / speed) }) : '';

  box.hidden = false;
  box.classList.toggle('waiting', !!pause || idle >= STALLED);
  $('uploadResume').hidden = !pause;
  $('uploadText').textContent = t('Envoi vers {target} · fichier {i}/{n} : {file}', { target: upload.label, i: Math.min(upload.sentCount + 1, files.length), n: files.length, file: jobs[0]?.item.rel ?? '' });
  $('uploadInfo').textContent = pause ? t('En pause : la console ne répond plus. Ce qui est envoyé est gardé : rallume-la ou rapproche-la du Wi-Fi, puis clique sur Reprendre.')
    : idle >= STALLED ? stalledText(idle)
    : `${megabytes(done)} / ${megabytes(total)} · ${megabytes(speed)}/s${eta}`;
  $('uploadBar').style.width = `${total ? Math.min(100, (done / total) * 100) : 100}%`;
}

/* --- Téléchargements : annoncés dans l'application, en bas à droite (voir Downloads.cs) --- */

const webview = window.chrome?.webview;   // absent quand la page est ouverte dans un navigateur ordinaire
const downloads = new Map();
let tellDownload = (action, id) => webview.postMessage({ action, id });

/** L'encart d'un téléchargement : mis à jour sur place, pour ne pas clignoter ni perdre un clic pendant la progression. */
function downloadCard(d) {
  const running = d.state === 'running';
  if (d.cardState !== d.state) {
    const send = (action) => () => tellDownload(action, d.id);
    const close = () => { downloads.delete(d.id); renderDownloads(); };
    const card = h('div', { class: `download ${d.state}${d.card ? '' : ' fresh'}` },
      h('b', {}, `${running ? '⬇' : d.state === 'done' ? '✅' : '⚠'} ${d.name}`),
      running ? h('div', { class: 'upload-track' }, d.bar = h('div')) : null,
      h('div', { class: 'upload-row' },
        d.info = h('span', { class: 'muted' }, d.state === 'done' ? t('Enregistré dans tes Téléchargements') : t('Téléchargement interrompu. Recommence.')),
        running ? h('button', { type: 'button', class: 'ghost small', onclick: send('cancel') }, t('Annuler')) : null,
        d.state === 'done' ? h('button', { type: 'button', class: 'small', onclick: send('show') }, t('Ouvrir le dossier')) : null,
        running ? null : h('button', { type: 'button', class: 'ghost small', title: t('Fermer'), onclick: close }, '✕')));
    card.addEventListener('animationend', () => card.classList.remove('fresh'));
    d.card = card;
    d.cardState = d.state;
  }
  if (running) {
    d.info.textContent = `${fileSize(d.received)}${d.total > 0 ? ' / ' + fileSize(d.total) : ''}`;
    d.bar.style.width = `${d.total > 0 ? Math.min(100, (d.received / d.total) * 100) : 0}%`;
  }
  return d.card;
}

function renderDownloads() {
  const box = $('downloads');
  const host = topLayerHost();
  if (box.parentNode !== host) host.append(box);
  const cards = [...downloads.values()].filter((d) => d.shown).map(downloadCard);
  box.hidden = !cards.length;
  // Au-dessus de l'encart d'envoi quand les deux sont affichés.
  const other = $('uploadBox');
  box.style.bottom = `${18 + (!other.hidden && !other.classList.contains('inline') ? other.offsetHeight + 10 : 0)}px`;
  if (cards.length !== box.children.length || cards.some((card, i) => box.children[i] !== card)) box.replaceChildren(...cards);
}

webview?.addEventListener('message', ({ data }) => { if (data?.type === 'download') downloadNews(data); });
function downloadNews(data) {
  const known = downloads.get(data.id);
  const download = Object.assign(known ?? {}, data);
  if (!known) {
    downloads.set(data.id, download);
    // Un petit fichier arrive aussitôt : inutile de faire clignoter sa progression.
    setTimeout(() => { download.shown = true; if (downloads.has(data.id)) renderDownloads(); }, 400);
  }
  if (data.state === 'cancelled') downloads.delete(data.id);
  if (data.state === 'done') {
    setTimeout(function hide() {
      if ($('downloads').matches(':hover')) { setTimeout(hide, 2000); return; }
      downloads.delete(data.id);
      renderDownloads();
    }, 10_000);
  }
  renderDownloads();
}
// La notification suit la fenêtre du dessus : dans une fenêtre fermée elle serait invisible, derrière une autre, non cliquable.
for (const event of ['close', 'toggle']) document.addEventListener(event, () => { if (downloads.size) renderDownloads(); }, true);

const transferState = (ids) => api('/api/transfers?' + q({ ids: ids.join(',') })).catch(() => ({}));

/** Demande au serveur ce que la console a vraiment reçu (et non ce que l'application a lu sur le disque). */
async function pollUpload() {
  const run = upload;
  if (!run) return;
  const jobs = [...run.active];
  const states = jobs.length ? await transferState(jobs.map((job) => job.id)) : {};
  if (upload !== run) return;
  for (const job of jobs) {
    const state = states[job.id];
    if (!state || !run.active.has(job) || run.pause) continue;
    Object.assign(job, { done: state.done, idle: state.idle, resumes: state.resumes });
  }
  showUpload();
  // Un gros fichier met longtemps à arriver : la place restante baisse pendant ce temps.
  if (!run.pause && jobs.some((job) => job.idle < STALLED) && Date.now() - SPACE.at > 10_000) spaceChanged();
}

function sendFile(job, url) {
  return new Promise((resolve, reject) => {
    const fail = (message, code) => reject(Object.assign(new Error(message), { code }));
    const xhr = new XMLHttpRequest();
    job.xhr = xhr;
    job.idle = 0;
    xhr.open('POST', `${url}&${q({ transfer: job.id, ...(job.done ? { offset: job.done } : {}) })}`);
    xhr.setRequestHeader('X-Lang', LANG);
    xhr.onload = () => {
      if (xhr.status < 300) return resolve();
      let answer = {};
      try { answer = JSON.parse(xhr.responseText); } catch { /* réponse vide */ }
      fail(answer.error ?? t('Erreur {n}', { n: xhr.status }), answer.code);
    };
    xhr.onerror = async () => {
      // Le serveur a pu refuser le fichier avant de l'avoir lu en entier : la raison est gardée dans le suivi.
      const state = (await transferState([job.id]))[job.id];
      fail(state?.error ?? t('Connexion interrompue pendant l’envoi.'), state?.code);
    };
    xhr.onabort = () => fail(t('Envoi annulé.'), 'cancelled');
    xhr.send(job.done ? job.item.file.slice(job.done) : job.item.file);
  });
}

/**
 * Envoie un fichier jusqu'au bout. Le serveur attend longtemps le retour de la console ; ensuite, on propose de reprendre.
 * Dans tous les cas on repart de ce qui est sûrement sur la carte, jamais de zéro.
 */
async function sendWhole(run, job, url) {
  for (let restarts = 0; ;) {
    try { return await sendFile(job, url); }
    catch (error) {
      if (run.failure) throw error;
      if (!['restart', 'connection-lost', 'unreachable'].includes(error.code)) throw error;
      job.done = (await transferState([job.id]))[job.id]?.done ?? 0;
      if (error.code === 'restart' && restarts++ < 20) continue;
      if (run.failure) { discardTransfer(job); throw error; }
      run.pause ??= Promise.withResolvers();
      showUpload();
      try { await run.pause.promise; }
      catch (reason) { discardTransfer(job); throw reason; }
    }
  }
}

/** Efface de la console le début d'un fichier qu'on ne terminera pas. */
const discardTransfer = (job) => api('/api/transfers/discard?' + q({ id: job.id }), { method: 'POST' }).catch(() => {});

/** Envoie les fichiers dans l'ordre, avec l'encart de progression ; les petits partent à plusieurs, les gros un par un. */
async function transferFiles(files, label, urlFor, lanes) {
  const run = upload = {
    files, label, total: files.reduce((n, f) => n + f.file.size, 0),
    active: new Set(), sentCount: 0, sentBytes: 0, resumes: 0, pause: null, failure: null,
    moving: 0, tick: Date.now(), samples: [{ at: 0, done: 0 }],
  };
  const stop = (error) => {
    if (run.failure) return;
    run.failure = error;
    run.pause?.reject(error);
    for (const job of run.active) job.xhr?.abort();
  };
  run.cancel = () => stop(Object.assign(new Error(t('Envoi annulé.')), { code: 'cancelled' }));
  const timer = setInterval(pollUpload, 700);
  const tasks = new Set();
  let next = 0;
  while (!run.failure && (next < files.length || tasks.size)) {
    const item = files[next];
    const small = item && item.file.size <= SMALL_FILE && [...run.active].every((job) => job.item.file.size <= SMALL_FILE);
    if (!item || (tasks.size && !(small && tasks.size < lanes)) || run.pause) { await Promise.race(tasks); continue; }
    next++;
    const job = { id: crypto.randomUUID(), item, done: 0, idle: 0, resumes: 0, xhr: null };
    run.active.add(job);
    showUpload();
    const task = sendWhole(run, job, urlFor(item))
      .then(() => { run.sentCount++; run.sentBytes += item.file.size; spaceChanged(); }, stop)
      .finally(() => { run.active.delete(job); run.resumes = Math.max(run.resumes, job.resumes); tasks.delete(task); });
    tasks.add(task);
  }
  await Promise.all(tasks);
  clearInterval(timer);
  upload = null;
  showUpload();
  return { sentCount: run.sentCount, failure: run.failure };
}

/** Une console supporte bien plusieurs petits fichiers à la fois en Wi-Fi ; une carte SD, non. */
const uploadLanes = (profileId) => ({ ssh: 3, ftp: 2 })[S.state.profiles.find((p) => p.id === profileId)?.mode] ?? 1;

async function uploadGames(entries) {
  if (upload) { toast(t('Un envoi est déjà en cours.'), true); return; }
  if (!S.system) { toast(t('Choisis d’abord un système à gauche.'), true); return; }
  const target = { profile: S.profileId, system: S.system.id };
  const isPorts = S.system.id.toLowerCase() === 'ports';

  let files = [];
  try {
    for (const entry of entries) await collectEntry(entry, '', files);
  } catch (error) { toast(t('Lecture des fichiers impossible : {error}', { error: error.message }), true); return; }
  if (!files.length) { toast(t('Aucun fichier à envoyer.'), true); return; }

  // Une sauvegarde lâchée sur la liste : elle est sans doute pour le jeu ouvert, ce n'est pas une ROM.
  if (S.game && !isPorts && files.every((f) => SAVE_NAME.test(f.rel)) &&
    confirm(t('Cela ressemble à une sauvegarde. L’importer pour « {name} » ?', { name: S.game.name }) + '\n\n'
      + t('Annuler = copier le fichier tel quel dans {system}.', { system: S.system.id }))) {
    await openSaves();
    await stageSaves(files);
    return;
  }

  const topScripts = files.filter((f) => !f.rel.includes('/') && f.rel.toLowerCase().endsWith('.sh'));
  if (isPorts && !topScripts.length &&
    !confirm(t('Aucun fichier .sh n’est déposé à la racine : sans lui, le port n’apparaîtra pas dans la liste de la console.\n\nEnvoyer quand même ?'))) return;
  if (!isPorts && files.some((f) => f.rel.toLowerCase().endsWith('.sh')) &&
    !confirm(t('Ces fichiers ressemblent à un port PortMaster, mais le système choisi est « {system} ».\n\nEnvoyer quand même dans {system} ?', { system: S.system.id }))) return;

  try {
    const { existing, sizes, free } = await api('/api/upload/check', { json: { ...target, paths: files.map((f) => f.rel) } });
    if (existing.length) {
      const list = existing.slice(0, 8).join('\n') + (existing.length > 8 ? '\n' + t('… et {n} autre(s)', { n: existing.length - 8 }) : '');
      if (!confirm(t('{n} fichier(s) {existe|existent} déjà sur la console :', { n: existing.length }) + `\n\n${list}\n\n` + t('OK = les remplacer · Annuler = ne pas les envoyer'))) {
        const skip = new Set(existing);
        files = files.filter((f) => !skip.has(f.rel));
        if (!files.length) { toast(t('Rien de nouveau à envoyer.')); return; }
      }
    }
    if (!roomFor(files, free, (f) => sizes[f.rel])) return;
  } catch (error) { toast(error.message, true); return; }

  const system = S.system;
  const { sentCount, failure } = await transferFiles(files, system.id, (item) => '/api/upload?' + q({ ...target, path: item.rel }), uploadLanes(target.profile));

  const reloadHint = profile()?.mode === 'ssh' ? ' ' + t('Pense à « Recharger la console » pour les voir dessus.') : '';
  if (failure) toast(`${failure.message} ` + t('({sent}/{n} fichier(s) envoyé(s))', { sent: sentCount, n: files.length }), true);
  else toast(t('{n} fichier(s) envoyé(s) dans {system}.', { n: sentCount, system: system.id }) + reloadHint);
  if (sentCount && S.system === system && target.profile === S.profileId) {
    await loadGames(S.game?.path);
    system.count = S.games.filter((g) => !g.hidden).length;
    renderSystems();
  }
}

{
  const zone = document.querySelector('.col.games');
  const hasFiles = (e) => [...(e.dataTransfer?.types ?? [])].includes('Files');
  let depth = 0;
  // Un fichier lâché ailleurs ne doit pas remplacer la page de l'application.
  window.addEventListener('dragover', (e) => { if (hasFiles(e)) e.preventDefault(); });
  window.addEventListener('drop', (e) => { if (hasFiles(e)) e.preventDefault(); });
  zone.addEventListener('dragenter', (e) => {
    if (!hasFiles(e)) return;
    depth++;
    $('dropHint').textContent = S.system
      ? t('Déposer dans « {system} »', { system: SYSTEM_NAMES[S.system.id.toLowerCase()] ?? S.system.id })
        + (S.system.id.toLowerCase() === 'ports' ? ' — ' + t('le fichier .sh et son dossier') : '')
      : t('Choisis d’abord un système à gauche.');
    zone.classList.add('dropping');
  });
  zone.addEventListener('dragleave', () => { if (--depth <= 0) { depth = 0; zone.classList.remove('dropping'); } });
  zone.addEventListener('dragover', (e) => {
    if (!hasFiles(e)) return;
    e.preventDefault();
    e.dataTransfer.dropEffect = S.system && !upload ? 'copy' : 'none';
  });
  zone.addEventListener('drop', (e) => {
    if (!hasFiles(e)) return;
    e.preventDefault();
    depth = 0;
    zone.classList.remove('dropping');
    const entries = [...e.dataTransfer.items].map((item) => item.webkitGetAsEntry?.()).filter(Boolean);
    uploadGames(entries);
  });
  $('uploadCancel').addEventListener('click', () => upload?.cancel());
  $('uploadResume').addEventListener('click', () => {
    const pause = upload?.pause;
    if (!pause) return;
    upload.pause = null;
    pause.resolve();
    showUpload();
  });
  window.addEventListener('beforeunload', (e) => { if (upload) e.preventDefault(); });
}

/* --- Suppression d'un jeu --- */

let deleteTarget = null;

function fileLines(title, items) {
  if (!items.length) return null;
  const shown = items.slice(0, 6);
  return h('div', {}, h('b', {}, title),
    h('ul', {}, ...shown.map((p) => h('li', {}, p.split('/').pop() || p)),
      items.length > shown.length ? h('li', { class: 'muted' }, t('… et {n} autre(s)', { n: items.length - shown.length })) : null));
}

$('delete').addEventListener('click', async () => {
  if (!S.game || !confirmDiscard()) return;
  const target = { profile: S.profileId, system: S.system.id, game: S.game.path };
  try {
    const plan = await api('/api/delete/preview', { json: target });
    deleteTarget = { ...target, name: S.game.name, plan };
    $('deleteList').replaceChildren(
      fileLines(plan.files.length > 1 ? t('Fichiers du jeu') : t('Fichier du jeu'), plan.files),
      fileLines(t('Images et vidéo'), plan.media.map((file) => file.replace(/^cocoon:/, ''))));
    $('deleteFoldersRow').hidden = !plan.folders.length;
    $('deleteFoldersText').textContent = t('Supprimer aussi le dossier du port : {folders}', { folders: plan.folders.join(', ') });
    $('deleteFolders').checked = true;
    $('deleteSavesRow').hidden = !plan.saves.length;
    $('deleteSavesText').textContent = t('Supprimer aussi les sauvegardes ({n} fichier(s))', { n: plan.saves.length });
    $('deleteSaves').checked = false;
    $('deleteDialog').querySelector('h2').textContent = t('Supprimer « {name} »', { name: S.game.name });
    $('deleteDialog').showModal();
  } catch (error) { toast(error.message, true); }
});

$('deleteDialog').addEventListener('close', async () => {
  const target = deleteTarget;
  deleteTarget = null;
  if ($('deleteDialog').returnValue !== 'ok' || !target) return;
  try {
    const done = await api('/api/delete', {
      json: { ...target, folders: $('deleteFolders').checked, saves: $('deleteSaves').checked },
    });
    const count = done.files.length + done.media.length + done.saves.length;
    toast(done.folders.length
      ? t('« {name} » supprimé ({n} fichier(s) et le dossier {folders}).', { name: target.name, n: count, folders: done.folders.join(', ') })
      : t('« {name} » supprimé ({n} fichier(s)).', { name: target.name, n: count }));
    if (S.profileId === target.profile && S.system?.id === target.system) {
      clearGame();
      await loadGames();
      S.system.count = S.games.filter((g) => !g.hidden).length;
      renderSystems();
    }
  } catch (error) { toast(error.message, true); }
});

/* --- Explorateur de fichiers --- */

const FX = { profile: null, roms: '', path: '', entries: [], selected: new Set(), anchor: null, changed: false, viewing: null };
const TEXT_EXT = /\.(sh|txt|cfg|conf|ini|json|xml|log|md|py|lua|gptk|cue|m3u|gdi|yml|yaml|csv|bat|nfo|info|port)$/i;
const IMAGE_EXT = /\.(png|jpe?g|gif|webp|bmp|svg)$/i;
const MEDIA_EXT = /\.(mp4|webm|mkv|mov|mp3|ogg|wav|flac|m4a)$/i;

const joinPath = (...parts) => parts.filter(Boolean).join('/');
const fxUrl = (route, params) => `/api/files/${route}?` + q({ profile: FX.profile, ...params });

function fileIcon(entry) {
  if (entry.isDir) return '📁';
  if (/\.sh$/i.test(entry.name)) return '⚙️';
  if (TEXT_EXT.test(entry.name)) return '📝';
  if (IMAGE_EXT.test(entry.name)) return '🖼️';
  if (MEDIA_EXT.test(entry.name)) return '🎬';
  if (/\.(zip|7z|rar|squashfs|tar|gz|xz)$/i.test(entry.name)) return '📦';
  return '📄';
}

const fileDate = (iso) => {
  const d = new Date(iso);
  return d.getFullYear() < 1980 ? '' : d.toLocaleString(LOCALE, { dateStyle: 'short', timeStyle: 'short' });
};
const fileSize = (bytes) => bytes < 1024 ? `${bytes} ${t('o')}` : bytes < 1 << 20 ? `${(bytes / 1024).toFixed(0)} ${t('Ko')}` : megabytes(bytes);

/** « Chargement… », seulement si la lecture se voit : un dossier lu tout de suite remplace l'ancien d'un coup. */
const loadingSoon = () => setTimeout(() => $('filesList').replaceChildren(h('div', { class: 'loading' }, t('Chargement…'))), 200);

async function openFiles(path) {
  if (!S.profileId) return;
  const p = profile();
  if (FX.profile !== S.profileId) {
    FX.profile = S.profileId;
    FX.path = null;
  }
  $('filesConsole').textContent = '— ' + p.name;
  if (FX.path === null) { FX.entries = []; $('filesCrumbs').replaceChildren(); $('filesList').replaceChildren(); }   // la liste de la console précédente
  $('filesList').inert = true;
  if (!$('files').open) $('files').showModal();
  const slow = loadingSoon();
  try {
    const info = await api(fxUrl('info'));
    FX.roms = info.roms;
  } catch (error) { toast(error.message, true); $('files').close(); return; }
  finally { clearTimeout(slow); }
  await fxGo(path ?? FX.path ?? FX.roms);
}

async function fxGo(path) {
  FX.path = path;
  FX.selected.clear();
  FX.anchor = null;
  renderCrumbs();
  const list = $('filesList');
  list.inert = true;   // l'ancienne liste ne répond plus
  const slow = loadingSoon();
  let entries = [], failed = null;
  try { entries = await api(fxUrl('list', { path })); } catch (error) { failed = error; }
  clearTimeout(slow);
  if (FX.path !== path) return;   // un autre dossier a été ouvert entre-temps
  list.inert = false;
  FX.entries = entries;
  if (failed) list.replaceChildren(h('div', { class: 'error-box' }, failed.message)); else renderFiles();
  list.focus();
}

function renderCrumbs() {
  const parts = FX.path ? FX.path.split('/') : [];
  const crumbs = [h('button', { class: 'crumb', type: 'button', onclick: () => fxGo('') }, '💾 ' + t('Carte'))];
  parts.forEach((part, i) => {
    const target = parts.slice(0, i + 1).join('/');
    crumbs.push(h('span', { class: 'sep' }, '›'), h('button', { class: 'crumb', type: 'button', onclick: () => fxGo(target) }, part));
  });
  $('filesCrumbs').replaceChildren(...crumbs);
  $('filesUp').disabled = !FX.path;
}

function renderFiles() {
  const rows = FX.entries.map((entry) => h('div', {
    class: 'frow',
    onclick: (e) => fxSelect(entry, e),
    ondblclick: () => fxOpen(entry),
  },
    h('span', { class: 'ficon' }, fileIcon(entry)),
    h('span', { class: 'fname', title: entry.name }, entry.name),
    h('span', { class: 'fsize' }, entry.isDir ? '' : fileSize(entry.size)),
    h('span', { class: 'fdate' }, fileDate(entry.modified))));
  $('filesList').replaceChildren(...(rows.length ? rows : [h('div', { class: 'empty-folder muted' }, t('Dossier vide'))]));
  renderSelection();
}

function renderSelection() {
  FX.entries.forEach((entry, i) => $('filesList').children[i]?.classList.toggle('selected', FX.selected.has(entry.name)));
  const dirs = FX.entries.filter((e) => e.isDir).length;
  const total = FX.entries.filter((e) => !e.isDir).reduce((n, e) => n + e.size, 0);
  $('filesInfo').textContent = t('{dirs} dossier(s), {files} fichier(s), {size}', { dirs, files: FX.entries.length - dirs, size: fileSize(total) })
    + (FX.selected.size ? ' — ' + t('{n} sélectionné(s)', { n: FX.selected.size }) : '');
  const one = FX.selected.size === 1 ? FX.entries.find((e) => FX.selected.has(e.name)) : null;
  $('filesOpen').disabled = !one;
  $('filesDownload').disabled = !one || one.isDir;
  $('filesRename').disabled = !one;
  $('filesDelete').disabled = !FX.selected.size;
}

function fxSelect(entry, event) {
  const names = FX.entries.map((e) => e.name);
  if (event.shiftKey && FX.anchor !== null) {
    const [a, b] = [names.indexOf(FX.anchor), names.indexOf(entry.name)].sort((x, y) => x - y);
    if (!event.ctrlKey) FX.selected.clear();
    names.slice(a, b + 1).forEach((n) => FX.selected.add(n));
  } else if (event.ctrlKey) {
    if (FX.selected.has(entry.name)) FX.selected.delete(entry.name); else FX.selected.add(entry.name);
    FX.anchor = entry.name;
  } else {
    FX.selected = new Set([entry.name]);
    FX.anchor = entry.name;
  }
  renderSelection();
}

const fxSelectedEntries = () => FX.entries.filter((e) => FX.selected.has(e.name));

async function fxOpen(entry) {
  if (!entry) return;
  const path = joinPath(FX.path, entry.name);
  if (entry.isDir) { await fxGo(path); return; }

  const body = $('viewerBody');
  $('viewerTitle').textContent = entry.name;
  $('viewerInfo').textContent = fileSize(entry.size);
  $('viewerSave').hidden = true;
  $('viewerSave').disabled = true;
  FX.viewing = null;
  const raw = fxUrl('raw', { path });
  if (IMAGE_EXT.test(entry.name)) {
    body.replaceChildren(h('img', { src: raw, alt: entry.name }));
  } else if (MEDIA_EXT.test(entry.name)) {
    body.replaceChildren(h(/\.(mp3|ogg|wav|flac|m4a)$/i.test(entry.name) ? 'audio' : 'video', { src: raw, controls: true }));
  } else if (entry.size > 2 * 1024 * 1024 && !TEXT_EXT.test(entry.name)) {
    body.replaceChildren(h('p', { class: 'muted' }, t('Ce fichier ne peut pas être affiché ici. Utilise « Télécharger » pour le copier sur le PC.')));
  } else {
    body.replaceChildren(h('div', { class: 'loading' }, t('Chargement…')));
    try {
      const { text } = await api(fxUrl('text', { path }));
      const area = h('textarea', { class: 'viewer-text', spellcheck: false });
      area.value = text;
      area.addEventListener('input', () => { $('viewerSave').disabled = area.value === text; });
      body.replaceChildren(area);
      FX.viewing = { path, area };
      $('viewerSave').hidden = false;
    } catch (error) {
      body.replaceChildren(h('p', { class: 'muted' }, error.message));
    }
  }
  $('viewer').showModal();
}

$('viewer').addEventListener('close', async () => {
  const viewing = FX.viewing;
  FX.viewing = null;
  $('viewerBody').querySelectorAll('video, audio').forEach((m) => m.pause());
  if ($('viewer').returnValue !== 'save' || !viewing) return;
  try {
    await api('/api/files/text', { json: { profile: FX.profile, path: viewing.path, text: viewing.area.value } });
    FX.changed = true;
    toast(t('Fichier enregistré sur la console.'));
    await fxGo(FX.path);
  } catch (error) { toast(error.message, true); }
});

function fxDownload(entry) {
  const link = h('a', { href: fxUrl('raw', { path: joinPath(FX.path, entry.name), download: 1 }), download: entry.name });
  document.body.append(link);
  link.click();
  link.remove();
}

async function fxRename(entry) {
  const name = prompt(t('Nouveau nom pour « {name} » :', { name: entry.name }), entry.name);
  if (!name || name.trim() === entry.name) return;
  try {
    await api('/api/files/rename', { json: { profile: FX.profile, path: joinPath(FX.path, entry.name), name } });
    FX.changed = true;
    await fxGo(FX.path);
    FX.selected = new Set([name.trim()]);
    renderFiles();
  } catch (error) { toast(error.message, true); }
}

async function fxDelete(entries) {
  if (!entries.length) return;
  const dirs = entries.filter((e) => e.isDir).length;
  const list = entries.slice(0, 8).map((e) => `${e.isDir ? '📁' : '•'} ${e.name}`).join('\n') + (entries.length > 8 ? '\n' + t('… et {n} autre(s)', { n: entries.length - 8 }) : '');
  const warning = dirs ? '\n\n' + t('Les dossiers sont supprimés avec tout leur contenu.') : '';
  if (!confirm(t('Supprimer définitivement {n} élément(s) de la console ?', { n: entries.length }) + `\n\n${list}${warning}\n\n` + t('Cette action ne peut pas être annulée.'))) return;
  try {
    const { deleted } = await api('/api/files/delete', { json: { profile: FX.profile, paths: entries.map((e) => joinPath(FX.path, e.name)) } });
    FX.changed = true;
    toast(t('{n} élément(s) supprimé(s).', { n: deleted }));
  } catch (error) { toast(error.message, true); }
  await fxGo(FX.path);
}

async function fxMkdir() {
  const name = prompt(t('Nom du nouveau dossier :'));
  if (!name?.trim()) return;
  try {
    await api('/api/files/mkdir', { json: { profile: FX.profile, path: FX.path, name } });
    FX.changed = true;
    await fxGo(FX.path);
  } catch (error) { toast(error.message, true); }
}

/** Envoie des fichiers ({ rel, file }) dans le dossier ouvert de l'explorateur. */
async function fxUpload(files) {
  if (upload) { toast(t('Un envoi est déjà en cours.'), true); return; }
  files = files.filter((f) => !f.rel.split('/').some(isJunk));
  if (!files.length) { toast(t('Aucun fichier à envoyer.'), true); return; }
  const folder = FX.path;
  try {
    const { existing, sizes, free } = await api('/api/files/check', { json: { profile: FX.profile, paths: files.map((f) => joinPath(folder, f.rel)) } });
    if (existing.length) {
      const names = existing.map((p) => p.slice(folder ? folder.length + 1 : 0));
      const list = names.slice(0, 8).join('\n') + (names.length > 8 ? '\n' + t('… et {n} autre(s)', { n: names.length - 8 }) : '');
      if (!confirm(t('{n} élément(s) {existe|existent} déjà :', { n: names.length }) + `\n\n${list}\n\n` + t('OK = les remplacer · Annuler = ne pas les envoyer'))) {
        const skip = new Set(names);
        files = files.filter((f) => !skip.has(f.rel));
        if (!files.length) { toast(t('Rien de nouveau à envoyer.')); return; }
      }
    }
    if (!roomFor(files, free, (f) => sizes[joinPath(folder, f.rel)])) return;
  } catch (error) { toast(error.message, true); return; }

  const { sentCount, failure } = await transferFiles(files, folder || t('la carte'),
    (item) => fxUrl('upload', { path: joinPath(folder, item.rel) }), uploadLanes(FX.profile));
  if (sentCount) FX.changed = true;
  if (failure) toast(`${failure.message} ` + t('({sent}/{n} fichier(s) envoyé(s))', { sent: sentCount, n: files.length }), true);
  else toast(t('{n} fichier(s) envoyé(s).', { n: sentCount }));
  if ($('files').open && FX.path === folder) await fxGo(folder);
}

{
  const dialog = $('files');
  $('openFiles').addEventListener('click', () => openFiles());
  $('gameFiles').addEventListener('click', async () => {
    if (!S.game) return;
    try {
      const folders = await api('/api/game-folders?' + q({ profile: S.profileId, system: S.system.id, game: S.game.path }));
      const info = await api('/api/files/info?' + q({ profile: S.profileId }));
      await openFiles(joinPath(info.roms, folders[0]));
    } catch (error) { toast(error.message, true); }
  });
  $('filesClose').addEventListener('click', () => dialog.close());
  dialog.addEventListener('close', () => {
    if (FX.changed) S.version = Date.now();   // les images de la console ont pu changer
    if (FX.changed && S.system && FX.profile === S.profileId) loadGames(S.game?.path);
    FX.changed = false;
  });
  $('filesUp').addEventListener('click', () => fxGo(FX.path.split('/').slice(0, -1).join('/')));
  $('filesRefresh').addEventListener('click', () => fxGo(FX.path));
  $('filesMkdir').addEventListener('click', fxMkdir);
  $('filesOpen').addEventListener('click', () => fxOpen(fxSelectedEntries()[0]));
  $('filesDownload').addEventListener('click', () => fxDownload(fxSelectedEntries()[0]));
  $('filesRename').addEventListener('click', () => fxRename(fxSelectedEntries()[0]));
  $('filesDelete').addEventListener('click', () => fxDelete(fxSelectedEntries()));
  for (const id of ['filesAdd', 'filesAddDir']) {
    $(id).addEventListener('change', (e) => {
      const files = [...e.target.files].map((file) => ({ rel: file.webkitRelativePath || file.name, file }));
      e.target.value = '';
      fxUpload(files);
    });
  }
  $('filesList').addEventListener('keydown', (e) => {
    const selected = fxSelectedEntries();
    if (e.key === 'Delete' && selected.length) fxDelete(selected);
    else if (e.key === 'F2' && selected.length === 1) fxRename(selected[0]);
    else if (e.key === 'Enter' && selected.length === 1) fxOpen(selected[0]);
    else if (e.key === 'Backspace' && FX.path) $('filesUp').click();
    else if (e.key === 'a' && e.ctrlKey) { FX.selected = new Set(FX.entries.map((x) => x.name)); renderSelection(); }
    else return;
    e.preventDefault();
  });

  // Glisser-déposer depuis l'Explorateur Windows, dans le dossier ouvert.
  const hasFiles = (e) => [...(e.dataTransfer?.types ?? [])].includes('Files');
  let depth = 0;
  dialog.addEventListener('dragenter', (e) => { if (hasFiles(e)) { depth++; dialog.classList.add('dropping'); } });
  dialog.addEventListener('dragleave', () => { if (--depth <= 0) { depth = 0; dialog.classList.remove('dropping'); } });
  dialog.addEventListener('dragover', (e) => { if (hasFiles(e)) { e.preventDefault(); e.dataTransfer.dropEffect = upload ? 'none' : 'copy'; } });
  dialog.addEventListener('drop', async (e) => {
    if (!hasFiles(e)) return;
    e.preventDefault();
    depth = 0;
    dialog.classList.remove('dropping');
    const entries = [...e.dataTransfer.items].map((item) => item.webkitGetAsEntry?.()).filter(Boolean);
    const files = [];
    try { for (const entry of entries) await collectEntry(entry, '', files); } catch (error) { toast(error.message, true); return; }
    fxUpload(files);
  });
}

/* --- FFmpeg (extraits vidéo) --- */

let ffmpegState = null;
let ffmpegPoll = null;

async function loadFfmpeg() {
  try { ffmpegState = await api('/api/ffmpeg'); } catch { ffmpegState = null; }
  renderFfmpeg();
  return ffmpegState;
}

function renderFfmpeg() {
  const s = ffmpegState;
  const busy = s && ['download', 'verify', 'extract'].includes(s.install.step);
  for (const [id, inVideo] of [['ffmpegVideoBox', true], ['ffmpegAutoBox', true], ['ffmpegSettingsBox', false]]) {
    const box = $(id);
    if (!s) { box.hidden = true; continue; }
    // Dans le panneau vidéo, l'encart ne sert que s'il manque quelque chose.
    box.hidden = (inVideo && s.found && !busy) || (id === 'ffmpegAutoBox' && !autoOn('video'));
    const parts = [];
    if (busy) {
      const { step, done, total } = s.install;
      const label = step === 'download'
        ? t('Téléchargement de FFmpeg… {done} / {total}', { done: megabytes(done), total: total ? megabytes(total) : '?' })
        : step === 'verify' ? t('Vérification du fichier…') : t('Installation…');
      parts.push(h('div', {}, label), h('div', { class: 'upload-track' },
        h('div', { class: 'ffmpeg-bar', style: `width:${step === 'download' && total ? Math.round((done / total) * 100) : 100}%` })));
    } else if (s.found) {
      parts.push(h('div', {}, '✅ ' + t('FFmpeg {version} est prêt.', { version: s.version ?? '' })),
        h('div', { class: 'muted small-text', title: s.path }, s.path));
    } else {
      parts.push(
        h('div', {}, '🎬 ' + t('Les vidéos ont besoin de FFmpeg, un outil gratuit. RetroScrap peut télécharger la version officielle pour toi (environ 120 Mo, depuis gyan.dev).')),
        s.install.step === 'failed' ? h('div', { class: 'notice' }, s.install.error) : null,
        h('div', { class: 'row' },
          h('button', { class: 'primary small', type: 'button', onclick: installFfmpeg },
            s.install.step === 'failed' ? t('Réessayer') : t('Installer FFmpeg')),
          h('a', { href: s.homePage, target: '_blank', rel: 'noopener', class: 'muted' }, t('ou l’installer moi-même')),
          h('button', { class: 'ghost small', type: 'button', title: t('Après une installation manuelle, ou si FFmpeg est déjà sur le PC'), onclick: recheckFfmpeg }, t('Vérifier à nouveau'))));
    }
    box.replaceChildren(...parts.filter(Boolean));
  }
}

async function installFfmpeg() {
  try { ffmpegState = await api('/api/ffmpeg/install', {}); } catch (error) { toast(error.message, true); return; }
  renderFfmpeg();
  clearInterval(ffmpegPoll);
  ffmpegPoll = setInterval(async () => {
    const s = await loadFfmpeg();
    if (!s || !['download', 'verify', 'extract'].includes(s.install.step)) {
      clearInterval(ffmpegPoll);
      if (s?.found) toast(t('FFmpeg est installé : tu peux préparer des vidéos.'));
      if (!$('autoForm').hidden) renderAutoForm();
    }
  }, 700);
}

async function recheckFfmpeg() {
  try { ffmpegState = await api('/api/ffmpeg/recheck', {}); } catch (error) { toast(error.message, true); return; }
  renderFfmpeg();
  toast(ffmpegState.found ? t('FFmpeg {version} est prêt.', { version: ffmpegState.version ?? '' }) : t('FFmpeg est toujours introuvable.'), !ffmpegState.found);
}

/* --- WebView2 : ne manque que si l'application s'est ouverte dans un navigateur ordinaire --- */

let webviewPoll = null;

async function loadWebview() {
  const s = onAndroid() ? null : await api('/api/webview').catch(() => null);
  const box = $('webviewBox');
  if (!s) { box.replaceChildren(); return s; }
  const busy = ['download', 'verify', 'install'].includes(s.install.step);
  if (s.found && !busy) box.replaceChildren(h('div', {}, '✅ ' + t('WebView2 {version} est prêt.', { version: s.version })), webview ? '' : h('div', { class: 'muted small-text' }, t('Ferme puis rouvre RetroScrap pour l’utiliser dans sa propre fenêtre.')));
  else if (busy) box.replaceChildren(h('div', {}, s.install.step === 'download' ? t('Téléchargement depuis Microsoft…') : s.install.step === 'verify' ? t('Vérification du fichier…') : t('Installation… (une à deux minutes, selon la connexion)')),
    h('div', { class: 'upload-track' }, h('div', { class: 'ffmpeg-bar', style: 'width:100%' })));
  else box.replaceChildren(...[
    h('div', {}, t('Ce composant gratuit de Microsoft manque sur ce PC. Sans lui, RetroScrap s’ouvre dans ton navigateur.')),
    s.install.step === 'failed' ? h('div', { class: 'notice' }, s.install.error) : null,
    h('div', { class: 'row' },
      h('button', { class: 'primary small', type: 'button', onclick: installWebview }, t('Installer WebView2')),
      h('a', { href: s.homePage, target: '_blank', rel: 'noopener', class: 'muted' }, t('Page officielle')))].filter(Boolean));
  if (!busy) clearInterval(webviewPoll);
  return s;
}

async function installWebview() {
  try { await api('/api/webview/install', {}); } catch (error) { toast(error.message, true); return; }
  clearInterval(webviewPoll);
  webviewPoll = setInterval(loadWebview, 1000);
  loadWebview();
}

$('openLog').addEventListener('click', () => api('/api/log/open', {}).catch((error) => toast(error.message, true)));
