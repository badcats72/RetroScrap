'use strict';
// Application Android : une interface pensée pour le doigt, posée sur les mêmes éléments que celle du PC (voir mobile.css).
// Écran étroit : un écran à la fois (systèmes, jeux, fiche). Écran large : systèmes et jeux côte à côte, fiche sur deux colonnes.
// Console à deux écrans : cette page reste en bas, sous les pouces ; stage.js montre en haut ce qui est choisi ici.

const ICONS = {
  back: '<path d="M15 5l-7 7 7 7"/>',
  next: '<path d="M9 5l7 7-7 7"/>',
  more: '<circle cx="12" cy="5.5" r="1" class="fill"/><circle cx="12" cy="12" r="1" class="fill"/><circle cx="12" cy="18.5" r="1" class="fill"/>',
  games: '<path d="M7.5 7h9a5 5 0 0 1 4.9 4l.9 4.6a2.4 2.4 0 0 1-4.3 1.8L16 15H8l-2 2.4a2.4 2.4 0 0 1-4.3-1.8l.9-4.6A5 5 0 0 1 7.5 7z"/><path d="M8.2 9.6v3M6.7 11.1h3M15.2 12.3v.01M17.2 10.2v.01"/>',
  auto: '<path d="M11 3.5l1.9 5.1L18 10.5l-5.1 1.9L11 17.5l-1.9-5.1L4 10.5l5.1-1.9z"/><path d="M18.5 15l.8 2.2 2.2.8-2.2.8-.8 2.2-.8-2.2-2.2-.8 2.2-.8z"/>',
  files: '<path d="M3 7.5A2.5 2.5 0 0 1 5.5 5h3.6l2.2 2.5h7.2A2.5 2.5 0 0 1 21 10v6.5a2.5 2.5 0 0 1-2.5 2.5h-13A2.5 2.5 0 0 1 3 16.5z"/>',
  diag: '<path d="M3 12h4l2.2-6 4 12 2.3-6H21"/>',
  settings: '<path d="M4 7h8M18 7h2M4 17h2M12 17h8"/><circle cx="15" cy="7" r="2.6"/><circle cx="9" cy="17" r="2.6"/>',
  edit: '<path d="M4 20l1-4.5L16.2 4.3a1.8 1.8 0 0 1 2.6 0l.9.9a1.8 1.8 0 0 1 0 2.6L8.5 19z"/><path d="M14.5 6l3.5 3.5"/>',
  save: '<path d="M5 4h11l4 4v10.5a1.5 1.5 0 0 1-1.5 1.5h-13A1.5 1.5 0 0 1 4 18.5V5a1 1 0 0 1 1-1z"/><path d="M8 4v5h7V4M8 20v-6h8v6"/>',
  trash: '<path d="M4.5 7h15M9.5 7V4.5h5V7M6.5 7l.8 12.5h9.4L17.5 7M10 10.5v5.5M14 10.5v5.5"/>',
  eye: '<path d="M2.5 12S6 5.5 12 5.5 21.5 12 21.5 12 18 18.5 12 18.5 2.5 12 2.5 12z"/><circle cx="12" cy="12" r="2.8"/>',
  hidden: '<path d="M2.5 12S6 5.5 12 5.5 21.5 12 21.5 12 18 18.5 12 18.5 2.5 12 2.5 12z"/><circle cx="12" cy="12" r="2.8"/><path d="M4.5 20l15-16"/>',
  refresh: '<path d="M19.5 12a7.5 7.5 0 1 1-2.3-5.4"/><path d="M19.8 3.5v4h-4"/>',
  tiles: '<rect x="4" y="4" width="6.5" height="6.5" rx="1.5"/><rect x="13.5" y="4" width="6.5" height="6.5" rx="1.5"/><rect x="4" y="13.5" width="6.5" height="6.5" rx="1.5"/><rect x="13.5" y="13.5" width="6.5" height="6.5" rx="1.5"/>',
  small: [5, 12, 19].map((y) => [5, 12, 19].map((x) => `<rect x="${x - 2}" y="${y - 2}" width="4" height="4" rx="1"/>`).join('')).join(''),
  rows: '<path d="M9 6h11M9 12h11M9 18h11M4.5 6v.01M4.5 12v.01M4.5 18v.01"/>',
};
function icon(name) {
  const node = h('i', { class: 'ic' });
  node.innerHTML = `<svg viewBox="0 0 24 24" aria-hidden="true">${ICONS[name]}</svg>`;
  return node;
}

/**
 * Petits écrans très denses (960×720 sur 4 pouces, par exemple) : Android leur donne parfois 320 points de haut, trop peu pour une fiche.
 * La page demande alors au moins 560×440 points couchée (340 de large debout) ; tout est réduit d'autant.
 */
function fitScreen() {
  const { width, height } = screen;
  const scale = width > height ? Math.max(1, 440 / height, 560 / width) : Math.max(1, 340 / width);
  document.querySelector('meta[name=viewport]').content = scale === 1 ? 'width=device-width, initial-scale=1' : `width=${Math.round(width * scale)}`;
}
fitScreen();
screen.orientation?.addEventListener('change', fitScreen);

const MOBILE = { systems: true, opening: false, base: Date.now(), versions: new Map(), list: null, dual: false, hovered: null, game: null, timer: null, infos: new Map(), warming: null };
try { MOBILE.list = localStorage.getItem('games') ?? (localStorage.getItem('list') === 'rows' ? 'rows' : null); } catch { /* stockage indisponible */ }
const narrow = matchMedia('(max-width: 699px)');

/* --- Les éléments du PC, rangés autrement --- */

const headTitle = h('b', {});
const headSub = h('span', {});
const head = h('div', { class: 'm-title' }, headTitle, headSub, $('profile'));
const backButton = h('button', { id: 'goBack', type: 'button', class: 'm-icon', 'aria-label': t('Retour'), onclick: () => goBack() }, icon('back'));
const menuButton = h('button', { type: 'button', class: 'm-icon', 'aria-label': t('Plus d’actions'), onclick: () => openMenu() }, icon('more'));
const previousButton = h('button', { type: 'button', class: 'm-icon', 'aria-label': t('Jeu précédent'), onclick: () => step(-1) }, icon('back'));
const nextButton = h('button', { type: 'button', class: 'm-icon', 'aria-label': t('Jeu suivant'), onclick: () => step(1) }, icon('next'));
const listButton = h('button', { type: 'button', class: 'm-icon', onclick: () => { const kinds = Object.keys(LISTS); setList(kinds[(kinds.indexOf(listKind()) + 1) % kinds.length]); } });
document.querySelector('.top').append(backButton, h('img', { class: 'm-logo', src: '/icon.png', alt: '' }), head, $('autoPill'), previousButton, nextButton, listButton, menuButton);

document.querySelector('.systems').prepend(h('div', { id: 'home' }, $('updatePill'), $('status'), $('space'), $('battery')));

const NAV = [
  ['games', 'Jeux', () => showSystems()],
  ['auto', 'Scrap auto', () => $('openAuto').click()],
  ['files', 'Fichiers', () => $('openFiles').click()],
  ['diag', 'Analyser', () => $('openDiag').click()],
  ['settings', 'Paramètres', () => $('openSettings').click()],
];
document.querySelector('.layout').after(h('nav', { id: 'nav', 'aria-label': 'RetroScrap' },
  ...NAV.map(([id, label]) => h('button', { type: 'button', 'data-tab': id, onclick: () => navTo(id) }, icon(id), h('span', {}, t(label))))));

// Ces fenêtres s'ouvrent à côté de la barre d'onglets, qui reste visible et utilisable : show(), et non showModal() qui bloquerait le reste.
const TABS = { auto: 'autoDialog', files: 'files', diag: 'diagDialog', settings: 'settings' };
for (const id of [...Object.values(TABS), 'savesDialog']) {
  $(id).classList.add('beside');
  $(id).showModal = HTMLDialogElement.prototype.show;
  new MutationObserver(markTab).observe($(id), { attributes: true, attributeFilter: ['open'] });
}

const openTab = () => Object.keys(TABS).findLast((id) => $(TABS[id]).open) ?? 'games';
function markTab() {
  const open = openTab();
  for (const button of $('nav').querySelectorAll('button')) {
    button.classList.toggle('on', button.dataset.tab === open);
    button.setAttribute('aria-current', button.dataset.tab === open ? 'page' : 'false');
  }
}
markTab();

/** Clavier affiché : la barre d'onglets lui laisse la place, il en reste si peu. */
{
  let width = 0, height = 0;
  const typing = () => {
    if (innerWidth !== width) { width = innerWidth; height = 0; }
    height = Math.max(height, innerHeight);
    document.body.classList.toggle('typing', innerHeight < height * .8 && !!document.activeElement?.matches('input, textarea'));
  };
  for (const type of ['resize', 'focusin', 'focusout']) addEventListener(type, () => setTimeout(typing, 0));
}

/** Une fenêtre occupée (copie en cours…) peut refuser de se fermer. */
const mayClose = (dialog) => dialog.dispatchEvent(new Event('cancel', { cancelable: true }));
function closeDialog(dialog) {
  if (mayClose(dialog)) dialog.close();
  return !dialog.open;
}

/** Change d'onglet. « Jeux » ramène d'abord là où l'on était, puis à la liste des systèmes. */
function navTo(id) {
  const open = [...document.querySelectorAll('dialog[open]')].reverse();
  if (id !== 'games' && openTab() === id) return;
  if (!open.every(mayClose)) return;
  // La nouvelle fenêtre s'ouvre avant que l'ancienne se ferme, dans la même image : sinon, les jeux passent un instant entre les deux.
  if (id !== 'games' || !open.length) NAV.find(([name]) => name === id)[2]();
  for (const dialog of open) dialog.close();
}

// Fiche : à gauche (ou en haut) les cases du jeu, à droite (ou dessous) ce qu'on peut y mettre. Son nom est dans la barre du haut.
{
  const game = $('game');
  const actions = game.querySelector('.game-head .row');
  actions.classList.add('m-actions');
  const slots = $('slots').closest('.block');
  const search = $('searchForm').closest('.block');
  const results = $('candidates').closest('.block');
  const side = h('div', { class: 'g-side' }, game.querySelector('.game-title'), actions, slots, $('infoBox'));
  const main = h('div', { class: 'g-main' }, search, $('videoPanel'), results);
  game.replaceChildren(side, main);
  document.querySelector('.search-options').append($('styleRow'));   // le type d'image préféré se choisit une fois : inutile de le garder sous les yeux
}

/** « ✎ Renommer… » devient une icône, avec son nom en tout petit dessous. L'œil dit si le jeu est dans la liste de la console : vert, ou rouge et barré. */
const ACTIONS = { rename: ['edit', 'Renommer'], gameSaves: ['save', 'Sauvegardes'], gameFiles: ['files', 'Fichiers'], gameDiag: ['diag', 'Analyser'], delete: ['trash', 'Supprimer'] };
function dressActions() {
  const dress = (id, name, word, does = word) => {
    const button = $(id);
    button.title = does;
    button.setAttribute('aria-label', does);
    button.replaceChildren(icon(name), h('span', {}, word));
  };
  for (const [id, [name, word]] of Object.entries(ACTIONS)) dress(id, name, t(word).split(' ')[0], t(word));   // un seul mot : « Partidas guardadas » ne tiendrait pas
  const hidden = !!S.game?.hidden;
  $('toggleHidden').classList.toggle('off', hidden);
  dress('toggleHidden', hidden ? 'hidden' : 'eye', hidden ? t('Masqué') : t('Affiché'), hidden ? t('Réafficher sur la console') : t('Masquer sur la console'));
}

/* --- Listes --- */

/** L'image qui représente un jeu dans la liste : sa pochette, ou son logo quand il n'y a pas d'écran du haut pour le montrer. */
const artRoles = () => {
  const list = isCocoon() ? ['thumbnail', 'image', 'marquee', 'fanart'] : ['image', 'marquee'];
  return MOBILE.dual ? list : ['marquee', ...list.filter((role) => role !== 'marquee')];
};
const thumbUrl = (game, role, width, system = S.system) => '/api/console-image?' + q({
  profile: S.profileId, system: system.id, path: game.images[role], w: width, v: MOBILE.versions.get(game.path) ?? MOBILE.base });

function gameArt(game) {
  const role = artRoles().find((id) => game.images[id]);
  const none = () => h('img', { class: 'sys', src: logoUrl(S.system.id), alt: '' });
  return h('span', { class: 'art' + (role ? ` art-${role}` : ' none') }, !role ? none()
    : h('img', { loading: 'lazy', decoding: 'async', alt: '', src: thumbUrl(game, role, MOBILE.dual ? 320 : 480), onerror: (e) => { e.target.parentNode.className = 'art none'; e.target.replaceWith(none()); } }));
}

const pcRow = gameRow;
gameRow = function (game) {
  const row = pcRow(game);
  row.prepend(gameArt(game));
  return row;
};
const pcReplace = replaceGame;
replaceGame = function (game) { MOBILE.versions.set(game.path, Date.now()); pcReplace(game); };

/* Affichage des jeux, au choix. D'office : de petites images sur deux écrans (le jeu visé est en grand au-dessus), une liste sur un seul. */
const LISTS = { small: ['small', 'Petites images'], large: ['tiles', 'Grandes images'], rows: ['rows', 'Liste'] };
const listKind = () => (LISTS[MOBILE.list] ? MOBILE.list : MOBILE.dual ? 'small' : 'rows');

function showList() {
  const kind = listKind();
  document.body.dataset.list = kind === 'rows' ? 'rows' : 'tiles';
  document.body.dataset.tiles = kind;
  const [name, label] = LISTS[kind];
  listButton.replaceChildren(icon(name));
  listButton.title = t('Affichage : {name}', { name: t(label) });
  listButton.setAttribute('aria-label', listButton.title);
  fitTiles();
  sizeRest();
  fillRows();
}

function setList(kind) {
  MOBILE.list = kind;
  try { localStorage.setItem('games', kind); } catch { /* stockage indisponible */ }
  showList();
  ($('games').querySelector('.pad-on') ?? $('games').querySelector('.item.active'))?.scrollIntoView({ block: 'nearest' });
}

/** Petites images : assez de colonnes pour que deux rangées tiennent entières, quelle que soit la hauteur de l'écran. */
function fitTiles() {
  const box = $('games');
  if (listKind() !== 'small' || !box.clientHeight) return;
  const [side, gap, text] = [28, 8, 38];   // marges de la liste, écart entre les cases, nom et icônes sous l'image
  const width = box.clientWidth - side + gap;
  const columns = Math.floor(width / ((MOBILE.dual ? 84 : 104) + gap));
  const tallest = (box.clientHeight - 24) / 2 - text;
  const needed = MOBILE.dual ? Math.ceil(width / (tallest + gap)) : 0;
  box.style.setProperty('--columns', Math.max(3, Math.min(Math.max(columns, needed), Math.floor(width / (60 + gap)))));
}
new ResizeObserver(fitTiles).observe($('games'));

const pcGames = renderGames;
renderGames = function () {
  pcGames();
  if (S.system) infoOf(S.system).games = S.games;
  updateView();
  if (S.system) measure(S.system);
};
const pcLoadGames = loadGames;
loadGames = function (keepPath) { MOBILE.infos.delete(S.system.id); return pcLoadGames(keepPath); };

const pcSystems = loadSystems;
loadSystems = async function () {
  MOBILE.base = Date.now();
  MOBILE.versions.clear();
  MOBILE.infos.clear();
  MOBILE.opening = MOBILE.systems = true;   // on arrive sur les systèmes, même si le premier est déjà chargé
  updateView();
  try { await pcSystems(); } finally { MOBILE.opening = false; updateView(); }
  warm();
};

/* --- Navigation --- */

const systemName = (system) => SYSTEM_NAMES[system.id.toLowerCase()] ?? system.name;
const viewName = () => (!S.profileId ? 'pick' : S.game ? 'game' : MOBILE.systems || !S.system ? 'systems' : 'games');

/** Ce que l'on sait d'un système : ses jeux, et la place qu'il prend sur la carte (absente en FTP). */
function infoOf(system) {
  if (!MOBILE.infos.has(system.id)) MOBILE.infos.set(system.id, {});
  return MOBILE.infos.get(system.id);
}

async function measure(system) {
  const info = infoOf(system);
  if ('size' in info || profile()?.mode === 'ftp') return;
  info.size = null;
  try { info.size = (await api('/api/systems/size?' + q({ profile: S.profileId, system: system.id }))).size; } catch { return; }   // sans gravité : la taille n'est pas affichée
  if (MOBILE.infos.get(system.id) === info) updateView();
}

function facts(system) {
  const { games, size } = infoOf(system);
  const counted = games?.filter(gameOf(system)) ?? [];
  const missing = counted.filter(isIncomplete).length;
  return [t('{n} jeu(x)', { n: games ? counted.length : system.count }), missing ? t('{n} incomplet(s)', { n: missing }) : '', size ? fileSize(size) : ''].filter(Boolean);
}
const gamesSummary = () => facts(S.system).join(' · ');

/** Les jeux d'un système que l'on n'a pas encore ouvert. */
async function readGames(system) {
  const info = infoOf(system);
  if (info.games) return info;
  info.reading ??= api('/api/games?' + q({ profile: S.profileId, system: system.id }));
  try { info.games ??= await info.reading; } catch { info.games ??= []; }
  return info;
}

/** Ses pochettes, pour l'écran du haut. */
const coversOf = (system, games) => games.map((g) => [g, artRoles().find((id) => g.images[id])]).filter(([, role]) => role)
  .slice(0, 24).map(([g, role]) => thumbUrl(g, role, 320, system));

const wait = (ms) => new Promise((done) => setTimeout(done, ms));
const fetchPicture = (src) => new Promise((done) => { const picture = new Image(); picture.onload = picture.onerror = done; picture.src = src; });

/**
 * Prépare d'avance ce que montrera le survol, système par système, en partant de celui que l'on regarde : les pochettes sont
 * réduites une fois pour toutes par le serveur, qui les garde. Pas pour une console en Wi-Fi : ce serait tout télécharger.
 */
async function warm() {
  const turn = MOBILE.warming = {};
  if (profile()?.mode !== 'local') return;
  const left = new Set(S.systems.filter(systemVisible));
  while (left.size) {
    await wait(S.game || document.hidden ? 1000 : 30);   // une fiche ouverte a besoin de toute la console
    if (MOBILE.warming !== turn) return;
    if (S.game || document.hidden) continue;
    const at = Math.max(0, S.systems.indexOf(MOBILE.hovered));
    const away = (system) => Math.abs(S.systems.indexOf(system) - at);
    const system = [...left].reduce((best, other) => (away(other) < away(best) ? other : best));
    left.delete(system);
    const { games } = await readGames(system);
    if (MOBILE.warming !== turn) return;
    if (MOBILE.hovered === system) updateView();
    const covers = MOBILE.dual ? coversOf(system, games.filter((g) => !g.hidden)) : [];
    while (covers.length) await Promise.all(covers.splice(0, 3).map(fetchPicture));
  }
}

/**
 * Système ou jeu sous le cadre des boutons (pad.js). Un jeu se montre sur l'écran du haut. Un système aussi, avec ses infos ;
 * sur un seul écran elles s'écrivent sous le titre, et un écran large ouvre ses jeux à côté.
 */
function hover(system, game = null) {
  if (MOBILE.hovered === system && MOBILE.game === game) return;
  MOBILE.hovered = system;
  MOBILE.game = game;
  clearTimeout(MOBILE.timer);
  updateView();
  if (game && MOBILE.dual) MOBILE.timer = setTimeout(() => {
    // Les voisins d'avance : on les verra sans attendre.
    const list = visibleGames();
    const at = list.indexOf(game);
    const columns = getComputedStyle($('games')).gridTemplateColumns.split(' ').length;
    for (const by of [1, -1, columns, -columns]) if (list[at + by]) fetchPicture(stagePictures(list[at + by]).big);
  }, 120);
  if (!system) return;
  MOBILE.timer = setTimeout(async () => {   // seulement si l'on s'y arrête
    if (!narrow.matches) { if (S.system !== system) selectSystem(system); return; }
    const info = await readGames(system);
    if (MOBILE.infos.get(system.id) !== info) return;
    updateView();
    measure(system);
  }, infoOf(system).games ? 250 : 120);
}

function updateView() {
  if (!S.state) return;
  const view = viewName();
  const both = !narrow.matches && (view === 'systems' || view === 'games');
  document.body.dataset.view = both ? 'both' : view;
  const onConsole = view === 'systems' || both;
  headTitle.textContent = view === 'pick' ? 'RetroScrap' : onConsole ? profile().name : view === 'game' ? S.game.name : systemName(S.system);
  headSub.textContent = view === 'pick' ? '' : view === 'systems' && !both && MOBILE.hovered && !MOBILE.dual ? [systemName(MOBILE.hovered), ...facts(MOBILE.hovered)].join(' · ')
    : view === 'game' ? `${systemName(S.system)} · ${S.game.file}`
    : view === 'games' ? gamesSummary() : both && S.system ? `${systemName(S.system)} · ${gamesSummary()}` : t('{n} système(s)', { n: S.systems.filter(systemVisible).length });
  head.classList.toggle('picks', onConsole && S.state.profiles.length > 1);
  backButton.hidden = !(view === 'game' || (view === 'games' && !both));
  menuButton.hidden = view === 'pick' || view === 'game';
  listButton.hidden = !(view === 'games' || both);
  previousButton.hidden = nextButton.hidden = view !== 'game';
  if (view === 'game') {
    const list = visibleGames();
    const at = list.findIndex((g) => g.path === S.game.path);
    previousButton.disabled = at <= 0;
    nextButton.disabled = at < 0 || at >= list.length - 1;
  }
  $('showHidden').closest('label').hidden = isCocoon();
  tellStage();
}

/** Jeu précédent ou suivant de la liste, sans repasser par elle. */
function step(by) {
  const list = visibleGames();
  const next = list[list.findIndex((g) => g.path === S.game?.path) + by];
  if (next) selectGame(next);
}

function showSystems() {
  if (S.game) { if (!confirmDiscard()) return; clearGame(); }
  MOBILE.systems = true;
  updateView();
}

/** Bouton Retour de l'écran et d'Android. Renvoie false s'il n'y a plus rien à fermer : l'application passe alors en arrière-plan. */
function goBack() {
  const dialog = [...document.querySelectorAll('dialog[open]')].pop();
  if (dialog?.id === 'intro') return introBack();
  if (dialog?.id === 'files' && FX.selected.size) {
    FX.selected.clear();
    renderSelection();
    return true;
  }
  if (dialog?.id === 'files' && FX.path && FX.path !== FX.roms) {
    fxGo(FX.path.split('/').slice(0, -1).join('/'));
    return true;
  }
  if (dialog) {
    closeDialog(dialog);
    return true;
  }
  if (S.game) {
    const { path } = S.game;
    if (!confirmDiscard()) return true;
    clearGame();
    markActiveRow();
    // On retrouve la liste au dernier jeu ouvert, même si l'on y est arrivé par « suivant ».
    for (const scope of ['games:' + S.system.id, 'both']) PAD.memory.set(scope, path);
    showRow(path);
    return true;
  }
  if (padBack()) return true;
  if (!narrow.matches || !S.system || MOBILE.systems || !S.profileId) return false;
  MOBILE.systems = true;
  updateView();
  return true;
}

/** L'application passe en arrière-plan : faut-il garder cette page ouverte dessous ? (Screens.cs) */
const busy = () => pendingCount() > 0 || !!upload || autoActive() || [...downloads.values()].some((d) => d.state === 'running');

/* --- Téléchargements : l'application enregistre elle-même le fichier (Downloads.cs) ; il est annoncé comme sur PC --- */

let downloadTimer = null;
async function followDownloads() {
  const list = await api('/api/device/downloads').catch(() => []);
  list.forEach(downloadNews);
  clearTimeout(downloadTimer);
  if (list.some((d) => d.state === 'running')) downloadTimer = setTimeout(followDownloads, 400);
}
const saveFile = (address, name) => api('/api/device/downloads?' + q({ address, name }), { method: 'POST' })
  .then(followDownloads).catch((error) => toast(error.message, true));
tellDownload = (action, id) => api(`/api/device/downloads/${action}?` + q({ id }), { method: 'POST' })
  .then(followDownloads).catch((error) => toast(error.message, true));
fxDownload = (entry) => saveFile(fxUrl('raw', { path: joinPath(FX.path, entry.name), download: 1 }), entry.name);
svDownload = (file) => saveFile('/api/saves/download?' + q({ token: file.token }), file.name);
followDownloads();   // la page a pu être rouverte sur l'autre écran pendant un téléchargement

document.addEventListener('viewchange', () => {
  if (!MOBILE.opening) MOBILE.systems = false;
  if (S.game) for (const box of document.querySelectorAll('.g-side, .g-main')) box.scrollTop = 0;
  updateView();
});
narrow.addEventListener('change', updateView);

/* --- Menu « ⋮ » : une feuille qui monte du bas --- */

const menu = h('dialog', { id: 'menu', class: 'sheet', onclick: (e) => { if (e.target === menu) menu.close(); } });
document.body.append(menu);

function openMenu() {
  const items = [
    ['refresh', t('Actualiser'), () => $('refresh').click()],
    ];
  if (!listButton.hidden) for (const [kind, [name, label]] of Object.entries(LISTS)) if (kind !== listKind()) items.push([name, t('Affichage : {name}', { name: t(label) }), () => setList(kind)]);
  if (S.state.profiles.length > 1) items.push(['games', t('Changer de console'), () => { if (confirmDiscard()) openConsole(null); }]);
  if (!$('reload').disabled) items.push(['refresh', $('reload').textContent.replace(/^[^\p{L}]+/u, ''), () => $('reload').click()]);
  if (S.system && document.body.dataset.view !== 'systems') {
    const shown = systemVisible(S.system);
    items.push(['eye', `${shown ? t('Masquer ce système') : t('Afficher ce système')} (${systemName(S.system)})`, () => setSystemVisible(S.system, !shown)]);
    if (!$('hideScripts').hidden) items.push(['eye', $('hideScripts').textContent, () => $('hideScripts').click()]);
  }
  menu.replaceChildren(...items.map(([name, label, go]) => h('button', { type: 'button', onclick: () => { menu.close(); go(); } }, icon(name), label)));
  menu.showModal();
}

// Au doigt, toucher un dossier l'ouvre et toucher un fichier le coche ; un appui long coche aussi un dossier.
const pcSelect = fxSelect;
fxSelect = function (entry) {
  if (entry.isDir && !FX.selected.size) fxOpen(entry); else pcSelect(entry, { ctrlKey: true });
};
$('filesList').addEventListener('contextmenu', (e) => {
  const row = e.target.closest('.frow');
  if (!row) return;
  e.preventDefault();
  pcSelect(FX.entries[[...$('filesList').children].indexOf(row)], { ctrlKey: true });
});

/* --- Fiche --- */

const pcSlot = updateSlot;
updateSlot = function (slot, role) {
  const frame = slot.querySelector('.frame');
  // Sur deux écrans l'image n'est pas montrée ici : inutile de la lire en entier.
  if (MOBILE.dual) { frame.replaceChildren(); frame.dataset.src = roleSrc(role.id) ?? ''; }
  else if (!frame.hasChildNodes()) delete frame.dataset.src;
  pcSlot(slot, role);
};
const pcSlots = renderSlots;
renderSlots = function () {
  pcSlots();
  // Sur deux écrans, une case n'est plus qu'un bouton : une icône, en couleur si l'image existe. L'image est au-dessus.
  roles().forEach((role, i) => {
    const label = $('slots').children[i].querySelector('.label');
    const pending = S.pending[role.id];
    label.querySelector('.si')?.remove();
    label.prepend(statusIcon(role.id, pending === undefined ? !!S.game.images[role.id] : !!pending.key));
  });
  tellStage();
};
const pcHeader = renderHeader;
renderHeader = function () { pcHeader(); dressActions(); };

const pcSpace = showSpace;
showSpace = function (room) { pcSpace(room); tellStage(); };

/* --- Écran du haut (stage.js) --- */

const stage = new BroadcastChannel('retroscrap');
let stageTimer = null;
function tellStage() {
  if (!MOBILE.dual || stageTimer) return;
  stageTimer = setTimeout(() => { stageTimer = null; stage.postMessage(stageState()); }, 30);
}

/** Image actuelle d'une case, ou celle qui vient d'être choisie. */
function roleSrc(role) {
  const pending = S.pending[role];
  return pending === undefined ? currentImageUrl(role) : pending.key ? `/api/proxy?key=${pending.key}` : null;
}

/** Une image du jeu montré en haut, à cette largeur ; celle qui vient d'être choisie si la fiche est ouverte. */
function stagePicture(game, role, width) {
  const pending = game === S.game ? S.pending[role] : undefined;
  if (pending !== undefined) return pending.key ? `/api/proxy?key=${pending.key}` : null;
  return game.images[role] ? thumbUrl(game, role, role === 'video' ? 0 : width) : null;
}

/** La case montrée en grand : celle que l'on modifie, sinon la première qui a une image. */
function stagePictures(game) {
  const active = game === S.game ? S.role : roles().find((r) => game.images[r.id])?.id ?? roles()[0].id;
  return { active, big: stagePicture(game, active, 1200) };
}

function stageState() {
  const { theme, accent } = document.documentElement.dataset;
  const view = viewName();
  const state = { type: 'state', view, theme, accent, hint: t('Touche un jeu sur l’écran du bas.'), swap: t('Échanger les deux écrans') };
  if (view === 'pick' || introOpen()) return { ...state, view: 'pick', hint: introOpen() ? t('Bienvenue !') : t('Choisis une console sur l’écran du bas.') };
  state.console = { name: profile().name, shape: shapeIcon(shapeOf(profile())).innerHTML, room: $('space').hidden ? '' : $('spaceText').textContent };
  const hovered = view === 'systems' ? MOBILE.hovered : null;
  const game = S.game ?? (view === 'systems' && document.body.dataset.view !== 'both' ? null : MOBILE.game);
  const system = hovered ?? (view === 'systems' && !game ? null : S.system);
  if (!system) return state;
  state.system = { id: system.id, name: systemName(system), facts: facts(system) };
  if (!game) {
    if (hovered) state.hint = '';
    const games = hovered ? infoOf(system).games?.filter((g) => !g.hidden) : visibleGames();   // absents tant que la liste n'est pas lue
    return { ...state, covers: games && coversOf(system, games) };
  }
  const open = game === S.game;
  const [text, date] = open ? [$('desc').value, $('date').value] : [game.desc ?? '', game.releaseDate];
  state.game = {
    name: game.name, file: game.file, ...stagePictures(game),
    text: isCocoon() ? '' : text.trim(), date: date ? formatDate(date) : '',
    back: (isCocoon() ? ['fanart', 'image', 'thumbnail'] : ['image']).map((role) => stagePicture(game, role, 320)).find(Boolean) ?? null,
    logo: stagePicture(game, 'marquee', 800),
    roles: roles().map((r) => ({ id: r.id, label: r.label, src: stagePicture(game, r.id, 320), video: r.id === 'video',
      badge: !open || S.pending[r.id] === undefined ? '' : S.pending[r.id].key ? t('Nouvelle') : t('À retirer') })),
    none: t('Aucune image'),
  };
  return state;
}

function setDual(on) {
  const changed = MOBILE.dual !== on;
  MOBILE.dual = on;
  document.body.classList.toggle('dual', on);
  showList();
  if (changed && S.system) renderGames(); else updateView();   // la liste et la fiche ne montrent pas les mêmes images
  if (changed && S.game) renderSlots();
  if (changed && on && S.systems.length) warm();
}
stage.onmessage = ({ data }) => {
  if (data.type === 'hello') setDual(true);
  else if (data.type === 'bye') setDual(false);
  else if (data.type === 'role' && S.game && roles().some((r) => r.id === data.id)) selectRole(data.id);
};
for (const id of ['desc', 'date']) $(id).addEventListener('input', tellStage);

/* --- Réglages propres à l'appareil --- */

// Les textes du PC, dits pour un appareil que l'on touche.
const SAY = {
  fr: [[/\bce PC\b/g, 'cet appareil'], [/\b([Cc])lique sur\b/g, (_, c) => (c === 'C' ? 'Touche' : 'touche')]],
  en: [[/\bthis PC\b/g, 'this device'], [/\b([Cc])lick\b/g, (_, c) => (c === 'C' ? 'Tap' : 'tap')]],
  de: [[/\bdiesem PC\b/g, 'diesem Gerät'], [/\bdiese[nr] PC\b/g, 'dieses Gerät'], [/\bdieses PCs\b/g, 'dieses Geräts'], [/\b([Kk])licke auf\b/g, (_, c) => (c === 'K' ? 'Tippe auf' : 'tippe auf')]],
  es: [[/\beste PC\b/g, 'este dispositivo'], [/\b([Hh])az clic en\b/g, (_, c) => (c === 'H' ? 'Toca' : 'toca')]],
  pt: [[/\b([nd]?)este PC\b/g, '$1este aparelho'], [/\b([Cc])lique (em|no|na)\b/g, (_, c, word) => (c === 'C' ? 'Toque ' : 'toque ') + word]],
  it: [[/\bquesto PC\b/g, 'questo dispositivo'], [/\b([Ff])ai clic su\b/g, (_, c) => (c === 'F' ? 'Tocca su' : 'tocca su')], [/\b([Ff])ai clic (sulla|sul)\b/g, (_, c, word) => (c === 'F' ? 'Tocca ' : 'tocca ') + word]],
}[LANG] ?? [];
const say = (text) => SAY.reduce((said, [pattern, word]) => said.replace(pattern, word), text);
// On ne glisse pas un fichier sur un écran tactile : il se choisit avec un bouton.
const TOUCH = {
  'Ce site refuse les téléchargements automatiques. Ouvre la page, clique sur « Download », puis glisse le fichier ici : RetroScrap le convertit si besoin.':
    'Ce site refuse les téléchargements automatiques. Ouvre la page, clique sur « Download », puis reviens ici et choisis le fichier avec « Importer une sauvegarde… » : RetroScrap le convertit si besoin.',
  'Aucune collection publique n’existe pour ce système. Cherche avec Google, puis glisse ici le fichier téléchargé.':
    'Aucune collection publique n’existe pour ce système. Cherche avec Google, puis choisis le fichier téléchargé avec « Importer une sauvegarde… ».',
  'Rien trouvé pour ce nom. Essaie le titre anglais ou un nom plus court, ou cherche avec Google puis glisse ici le fichier téléchargé.':
    'Rien trouvé pour ce nom. Essaie le titre anglais ou un nom plus court, ou cherche avec Google puis choisis le fichier téléchargé avec « Importer une sauvegarde… ».',
};
const pcText = t;
t = (key, vars) => say(pcText(TOUCH[key] ?? key, vars));
const pcApi = api;
api = async (...request) => {
  try { return await pcApi(...request); } catch (error) { error.message = say(error.message); throw error; }
};
for (const walk = document.createTreeWalker(document.body, NodeFilter.SHOW_TEXT); walk.nextNode();) {
  const said = say(walk.currentNode.data);
  if (said !== walk.currentNode.data) walk.currentNode.data = said;
}

// Outils de Windows : rien à installer ici. Il ne reste que les mises à jour de RetroScrap.
for (const id of ['webviewBox', 'ffmpegSettingsBox']) $(id).closest('.ffmpeg-settings').hidden = true;
document.querySelector('[data-pane=tools] .stack > p').hidden = true;
{
  // Android ne montre pas le dossier du journal : il est copié là où on peut le joindre à un message.
  const log = h('button', { type: 'button', class: 'ghost small', title: t('Enregistre le journal des erreurs dans le dossier Download, à joindre si tu signales un problème'),
    onclick: () => saveFile('/api/log/file', 'retroscrap-log.txt') }, t('Journal des erreurs'));
  $('openLog').replaceWith(log);
}
document.querySelector('[data-tab=tools]').textContent = t('Mises à jour');
document.querySelector('.drop-tip').hidden = true;
$('savesElsewhere').previousSibling.textContent = '';
document.querySelector('#savesFind .files-foot').textContent = t('RetroScrap ne les a pas vérifiées. Avant tout remplacement, ta sauvegarde actuelle est copiée sur ce PC.');
// « Du PC » n'a pas de sens ici.
document.querySelector('#pMode option[value=local]').textContent = t('Dans cet appareil');
for (const [id, label] of [['customFile', t('Choisir une image…')], ['customVideo', t('Choisir une vidéo…')]]) $(id).previousSibling.textContent = label;
document.querySelector('.custom .muted').hidden = true;
// Android ne sait pas choisir un dossier entier depuis une page.
for (const id of ['filesAddDir', 'savesDir']) $(id).closest('label').classList.add('never');

/** Les barres d'Android et ses boîtes de question prennent les couleurs et la langue de l'application. */
const paintAndroid = () => {
  const colors = getComputedStyle(document.documentElement);
  const color = (name) => colors.getPropertyValue(name).trim();
  return api('/api/device/look?' + q({ page: color('--bg'), panel: color('--panel-2'), ink: color('--text'), accent: color('--accent'),
    light: document.documentElement.dataset.theme === 'light', cancel: t('Annuler') }), { method: 'POST' }).catch(() => {});
};
const pcLook = setLook;
setLook = async function (kind, id) {
  try { return await pcLook(kind, id); } finally { paintAndroid(); tellStage(); }
};

/* Boutons : ouvrir avec A ou B, menu sur X ou Y. Screens.cs garde le choix et l'applique aussi aux questions d'Android. */
const KEYS = { open: 'A', menu: 'X' };
const OTHER_KEY = { A: 'B', B: 'A', X: 'Y', Y: 'X' };
const keyChoices = h('div', { id: 'keyChoices', role: 'group' });
const keyBox = h('div', { class: 'stack', hidden: true }, h('b', {}, t('Boutons de la console')), keyChoices);

function renderKeys() {
  const cap = (letter, label, main) => h('span', { class: 'key' + (main ? ' main' : '') }, h('i', {}, letter), label);
  const choice = (kind, letter, first, second) => h('button', {
    type: 'button', class: 'look-choice key-choice' + (KEYS[kind] === letter ? ' on' : ''), id: 'key' + letter, 'aria-pressed': String(KEYS[kind] === letter),
    onclick: () => { KEYS[kind] = letter; renderKeys(); api('/api/device/keys?' + q(KEYS), { method: 'POST' }).catch((error) => toast(error.message, true)); },
  }, cap(letter, first, true), cap(OTHER_KEY[letter], second));
  keyChoices.replaceChildren(
    h('div', { class: 'look-choices' }, choice('open', 'A', t('Ouvrir'), t('Retour')), choice('open', 'B', t('Ouvrir'), t('Retour'))),
    h('div', { class: 'look-choices' }, choice('menu', 'X', t('Menu'), t('Rechercher')), choice('menu', 'Y', t('Menu'), t('Rechercher'))));
}

/** Ce qu'Android sait de l'appareil : ses écrans, ses boutons. */
async function readScreens() {
  const screens = await api('/api/device/screens').catch(() => null);
  if (screens?.pad) { Object.assign(KEYS, screens.keys); renderKeys(); keyBox.hidden = false; }
  return screens;
}

async function offerScreens() {
  const screens = await readScreens();
  if (!screens?.available) return;
  const box = h('input', { type: 'checkbox', checked: screens.on, onchange: () => api('/api/device/screens?' + q({ on: box.checked }), { method: 'POST' }) });
  keyBox.after(
    h('b', {}, t('Double écran')),
    h('label', { class: 'check' }, box, ' ' + t('Utiliser les deux écrans')),
    h('p', { class: 'muted' }, t('L’écran du haut montre le jeu en grand, celui du bas sert à tout commander.')),
    ...(screens.on ? [h('button', { type: 'button', onclick: () => api('/api/device/swap', { method: 'POST' }) }, '⇅ ' + t('Échanger les deux écrans'))] : []));
}

document.querySelector('[data-pane=look] .stack').append(keyBox,
  h('button', { type: 'button', onclick: () => { $('settings').close(); introSave('0'); startIntro(); } }, t('Revoir l’introduction')));

showList();
document.addEventListener('started', () => {
  dressActions();
  if (introSaved() !== 'done') {
    $('settings').close();   // ouverts d'office par app.js quand il n'y a pas de console : l'introduction s'en charge
    startIntro();
  } else {
    // Sur sa propre console, inutile de demander laquelle gérer.
    const own = S.state.profiles.filter((p) => p.mode === 'local');
    if (own.length === 1 && !S.profileId) openConsole(own[0].id);
  }
  updateView();
  paintAndroid();
  offerScreens();
  stage.postMessage({ type: 'who' });
});
