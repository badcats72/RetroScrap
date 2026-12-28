'use strict';
// Boutons de la console ou d'une manette (envoyés par Screens.cs). Un cadre montre l'élément visé ; il ne prend pas la main sur lui :
// passer sur un champ de texte n'ouvre donc pas le clavier, il faut appuyer sur A.
// Flèches : se déplacer · A : ouvrir · B : retour · L1 / R1 : onglet, ou jeu précédent / suivant · X : menu · Y : recherche · Start : enregistrer.
// A et B, X et Y s'échangent dans les Paramètres : Screens.cs envoie donc ce qu'il faut faire (« ok », « back »…), pas la lettre.

const PAD = { on: false, el: null, target: null, auto: true, guided: false, key: '', rect: null, scope: '', memory: new Map(), tapped: -Infinity, moved: 0, waiting: false };

const PAD_ITEMS = 'button, select, textarea, summary, a[href], label, input, [role=button], .frow, video[controls]';
const PAD_FIRST = {
  games: '.item.active, .item', both: '#systems .item.active, #systems .item', game: '.slot.active, .slot', files: '.frow', settings: '.tab.on',
  autoDialog: '#autoMedia button, #autoMedia label, #autoBack', diagDialog: '.diag-start, #diagAgain', deleteDialog: 'button[value=cancel]', intro: '#addStep .primary, #addStep button, .intro-actions .primary, .intro-page .primary',
};

const PAD_BOXES = '.scroll, .game, .g-side, .g-main, .pane, .auto-body, .auto-list, .files-list, .intro-page, .saves-plan, .viewer-body, #savesList, #savesFindList, #diagList, dialog';

const padDialog = () => [...document.querySelectorAll('dialog[open]')].pop();

/** Où le cadre peut aller : la fenêtre ouverte, sinon ce que montre l'écran. Au menu principal, rien que les systèmes. */
function padScope() {
  const dialog = padDialog();
  // Chaque dossier garde sa place : en remontant, on se retrouve sur celui d'où l'on sort.
  if (dialog) return { name: dialog.id === 'files' ? 'files:' + FX.path : dialog.id || 'dialog', boxes: [dialog], dialog };
  const view = document.body.dataset.view;
  const filters = document.querySelector('.filters');
  if (view === 'pick') return { name: 'pick', boxes: [$('picker')] };
  if (view === 'systems') return { name: 'systems', boxes: [$('systems')] };
  if (view === 'game') return { name: 'game:' + S.game?.path, boxes: [$('game'), document.querySelector('.savebar')] };
  if (view === 'both') return { name: 'both', boxes: [$('systems'), $('games'), filters] };
  return { name: 'games:' + S.system?.id, boxes: [$('games'), filters] };
}

/** Une case à cocher ou un choix de fichier se vise par son étiquette ; une étiquette de champ, par le champ. */
function padUsable(el) {
  if (el.disabled || el.tabIndex < 0 && el.matches('[role=button]')) return false;
  if (el.matches('label')) { if (!el.querySelector('input[type=checkbox], input[type=radio], input[type=file]') || el.querySelector('input:disabled')) return false; }
  else if (el.matches('input[type=checkbox], input[type=radio], input[type=file]') && el.closest('label')) return false;
  const rect = el.getBoundingClientRect();
  return rect.width > 0 && rect.height > 0 && (el.checkVisibility?.({ checkOpacity: false, checkVisibilityCSS: true }) ?? true);
}
/** L'encart d'un téléchargement est posé par-dessus la page, ou dans la fenêtre ouverte. */
const padItems = (scope) => [...scope.boxes, scope.dialog ? null : $('downloads')].filter(Boolean).flatMap((box) => [...box.querySelectorAll(PAD_ITEMS)]).filter(padUsable);

const padKeyOf = (el) => el.id || el.title || el.textContent.trim().slice(0, 60);
const padMiddle = (r) => [r.left + r.width / 2, r.top + r.height / 2];

/** L'élément visé, retrouvé si la liste vient d'être redessinée ou si l'écran a changé. */
function padFind() {
  const scope = padScope();
  if (scope.dialog?.querySelector('.files-list[inert]')) { padShow(null); return null; }   // un dossier se lit : ses lignes arrivent
  if (scope.name === PAD.scope && PAD.el?.isConnected && padUsable(PAD.el) && !(PAD.auto && scope.name === 'intro')) return PAD.el;
  if (scope.name !== PAD.scope) Object.assign(PAD, { scope: scope.name, key: PAD.memory.get(scope.name) ?? '', rect: null });
  // Une longue liste n'a pas encore toutes ses lignes : il lui faut celle d'où l'on vient.
  if (!scope.dialog && PAD.key && !gameRows.has(PAD.key) && LIST.games.some((g) => g.path === PAD.key)) showRow(PAD.key);
  const items = padItems(scope);
  if (!items.length) { padShow(null); return null; }
  // Ajout guidé d'une console : l'étape suivante a remplacé celle où l'on était.
  const step = PAD.guided ? items.filter((el) => el.closest('#addStep')) : [];
  if (PAD.guided && !step.length && scope.dialog?.querySelector('#addStep .loading')) { padShow(null); return null; }
  let found = step.find((el) => el.matches('.primary')) ?? step[0];
  if (!found && PAD.key && !(PAD.auto && scope.name === 'intro')) found = items.find((el) => padKeyOf(el) === PAD.key);
  // Une ligne supprimée ou remplacée : la plus proche de l'endroit où l'on était.
  if (!found && PAD.rect && scope.name !== 'intro') {
    const [x, y] = padMiddle(PAD.rect);
    const away = (el) => { const [a, b] = padMiddle(el.getBoundingClientRect()); return Math.hypot(a - x, b - y); };
    found = items.reduce((best, el) => { const d = away(el); return !best || d < best.d ? { el, d } : best; }, null).el;
  }
  const first = PAD_FIRST[scope.name.split(':')[0]] ?? '.item.active, .item, .primary';
  PAD.auto = !found;   // posé d'office : dans l'introduction, il suit l'étape suivante tant qu'on ne l'a pas déplacé
  for (const wanted of found ? [] : first.split(', ')) { found = items.find((el) => el.matches(wanted)); if (found) break; }
  // La liste arrive : on attend sa première ligne au lieu de se poser sur un bouton voisin.
  if (!found && !PAD.rect && scope.boxes.some((box) => box?.querySelector('.loading'))) { padShow(null); return null; }
  padShow(found ?? items[0]);
  return PAD.el;
}

function padShow(el, calm = false) {
  if (PAD.el !== el) PAD.el?.classList.remove('pad-on');
  PAD.el = el;
  if (el && PAD.on) {
    el.classList.add('pad-on');
    el.scrollIntoView({ block: 'nearest', inline: 'nearest', behavior: calm ? 'smooth' : 'instant' });
    PAD.key = padKeyOf(el);
    PAD.rect = el.getBoundingClientRect();
    PAD.guided = !!el.closest('#addStep');
    PAD.memory.set(PAD.scope, PAD.key);
  }
  for (const name of PAD.memory.keys()) if ($(name.split(':')[0])?.matches('dialog:not([open])')) PAD.memory.delete(name);   // une fenêtre rouverte repart du début
  const over = (list) => PAD.on && el?.matches(`#${list} .item`) ? el.title : undefined;
  hover(S.systems.find((s) => s.id === over('systems')) ?? null, S.games.find((g) => g.path === over('games')) ?? null);
}

function padMode(on) {
  if (PAD.on === on) return false;
  PAD.on = on;
  document.body.classList.toggle('pad', on);
  if (on) document.activeElement?.blur();
  if (on) padFind(); else padShow(null);
  if (on && PAD.el) padShow(PAD.el);
  return true;
}

/** L'élément suivant dans cette direction. De côté, on reste sur la même ligne ; au bout, on passe à la ligne d'après. */
function padNext(dir, items) {
  const from = PAD.el.getBoundingClientRect();
  const [fx, fy] = padMiddle(from);
  const sideways = dir === 'left' || dir === 'right';
  let best = null;
  let least = Infinity;
  for (const el of items) {
    if (el === PAD.el || el.contains(PAD.el) || PAD.el.contains(el)) continue;
    const r = el.getBoundingClientRect();
    const gap = { left: from.left - r.right, right: r.left - from.right, up: from.top - r.bottom, down: r.top - from.bottom }[dir];
    if (gap < -6) continue;
    const aside = sideways ? Math.max(r.top, from.top) - Math.min(r.bottom, from.bottom) : Math.max(r.left, from.left) - Math.min(r.right, from.right);
    if (sideways && aside > -4) continue;
    const [x, y] = padMiddle(r);
    const cost = Math.max(0, gap) + (aside > 0 ? 200 + aside * 3 : 0) + Math.abs(sideways ? y - fy : x - fx) * .3;
    if (cost < least) { least = cost; best = el; }
  }
  if (!best && sideways && PAD.el.matches('#systems .item, #games .item')) {
    const near = PAD.el[dir === 'left' ? 'previousElementSibling' : 'nextElementSibling'];
    if (near && items.includes(near)) best = near;
  }
  // Il recouvre les dernières lignes : aucune direction n'y mènerait. On y va depuis le bord droit ou le bas.
  if (!best && (dir === 'right' || dir === 'down') && !PAD.el.closest('#downloads')) best = items.find((el) => el.closest('#downloads'));
  return best;
}

/** Un long texte n'a rien à viser : on le fait défiler avant de sauter par-dessus. */
function padScroll(dir, best, scope) {
  const sign = dir === 'down' ? 1 : -1;
  const from = PAD.el.getBoundingClientRect();
  const boxes = scope.boxes.filter(Boolean).flatMap((box) => [box, ...box.querySelectorAll(PAD_BOXES)]).filter((box) => box.matches(PAD_BOXES)
    && box.clientHeight && (sign > 0 ? box.scrollHeight - box.clientHeight - box.scrollTop : box.scrollTop) > 8 && !['visible', 'hidden'].includes(getComputedStyle(box).overflowY));
  const between = (box) => { const r = box.getBoundingClientRect(); return sign > 0 ? r.top >= from.bottom - 6 : r.bottom <= from.top + 6; };
  const box = boxes.findLast((b) => b.contains(PAD.el)) ?? boxes.find(between);
  if (!box) return false;
  const view = box.getBoundingClientRect();
  if (best && box.contains(best)) {
    const r = best.getBoundingClientRect();
    if ((sign > 0 ? r.top - view.bottom : view.top - r.bottom) < view.height * .6) return false;
  }
  box.scrollBy({ top: sign * view.height * .6, behavior: 'smooth' });
  return true;
}

function padMove(dir) {
  const el = padFind();
  if (!el) return;
  document.activeElement?.blur();   // on quitte le champ où l'on vient d'écrire
  // Une réglette : à gauche et à droite, sa valeur.
  if (el.matches('input[type=range]') && (dir === 'left' || dir === 'right')) {
    el[dir === 'left' ? 'stepDown' : 'stepUp']();
    for (const type of ['input', 'change']) el.dispatchEvent(new Event(type, { bubbles: true }));
    return;
  }
  const scope = padScope();
  const best = padNext(dir, padItems(scope));
  if ((dir === 'up' || dir === 'down') && padScroll(dir, best, scope)) return;
  const calm = performance.now() - PAD.moved > 200;   // bouton gardé enfoncé : sans glisser, pour suivre
  PAD.moved = performance.now();
  if (best) { PAD.auto = false; padShow(best, calm); }
}

/** Où toucher cet élément, en parts de la page ; vide s'il est caché par un autre, et alors on l'active directement. */
function padTap(el) {
  if (!el) return '';
  if (el.matches('video')) { if (el.paused) el.play().catch(() => {}); else el.pause(); return ''; }
  // Un défilement encore en cours ferait tomber le contact à côté, ou l'avalerait : on l'arrête d'abord.
  for (let box = el.parentElement; box; box = box.parentElement) if (box.scrollHeight > box.clientHeight) box.scrollTo({ top: box.scrollTop, left: box.scrollLeft, behavior: 'instant' });
  el.scrollIntoView({ block: 'nearest', inline: 'nearest', behavior: 'instant' });
  const r = el.getBoundingClientRect();
  const left = Math.max(0, r.left), top = Math.max(0, r.top);
  const x = (left + Math.min(innerWidth, r.right)) / 2, y = (top + Math.min(innerHeight, r.bottom)) / 2;
  const there = document.elementFromPoint(x, y);
  if (there && el.contains(there)) { PAD.target = el; PAD.tapped = performance.now(); return `${(x / innerWidth).toFixed(4)},${(y / innerHeight).toFixed(4)}`; }
  el.click();
  return '';
}

/** Onglet précédent ou suivant, comme en bas de l'écran. Une fenêtre qui refuse de se fermer garde sa place. */
function padTab(by) {
  const dialog = padDialog();
  if (!dialog && S.game) { step(by); return; }
  if (dialog && !Object.values(TABS).includes(dialog.id)) return;
  const tabs = NAV.map(([id]) => id).filter((id) => id === 'games' || id === 'settings' || S.profileId);
  navTo(tabs[(tabs.indexOf(openTab()) + by + tabs.length) % tabs.length]);
}

function padSearch() {
  const field = [padDialog()?.querySelector('#savesFindName'), !padDialog() && $('filter'), !padDialog() && $('query')].find((el) => el && padUsable(el));
  return padTap(field);
}

/** X : le menu ; sur une case, la vider ; sur un fichier ou un dossier, le cocher. */
function padMenu() {
  const el = PAD.on ? padFind() : null;
  if (el?.matches('.slot')) { const remove = el.querySelector('.remove'); if (remove && padUsable(remove)) remove.click(); return; }
  if (el?.matches('.frow')) { el.dispatchEvent(new MouseEvent('contextmenu', { bubbles: true, cancelable: true })); return; }
  if (menu.open) menu.close(); else if (!padDialog() && !menuButton.hidden) openMenu();
}

/** Appelé par Screens.cs à chaque bouton. Renvoie l'endroit à toucher, ou rien. */
function padKey(button) {
  if (button === 'previous' || button === 'next') { padMode(true); padTab(button === 'next' ? 1 : -1); return ''; }
  if (button === 'search') { padMode(true); return padSearch(); }
  if (button === 'menu') { padMode(true); padMenu(); return ''; }
  if (button === 'save') { padMode(true); if (!padDialog() && !document.querySelector('.savebar').hidden) return padTap($('save')); return ''; }
  if (padMode(true)) return '';   // premier appui après un contact du doigt : montre seulement où l'on est
  if (button === 'ok') return padTap(padFind());
  padMove(button);
  return '';
}

/** Écran large : B ramène des jeux vers les systèmes avant de quitter l'application. */
function padBack() {
  if (!PAD.on || document.body.dataset.view !== 'both' || padDialog() || !PAD.el?.closest('#games, .filters')) return false;
  const system = $('systems').querySelector('.item.active') ?? $('systems').querySelector('.item');
  if (system) padShow(system);
  return !!system;
}

// Le doigt reprend la main : le cadre s'efface.
document.addEventListener('pointerdown', () => {
  const button = performance.now() - PAD.tapped < 4000;   // contact demandé par padTap : il peut tarder sur une console occupée
  PAD.tapped = -Infinity;
  if (!button) { PAD.target = null; padMode(false); }
}, true);
// La page a pu bouger entre le bouton et le contact : jamais un autre élément que celui qui était encadré.
document.addEventListener('click', (e) => {
  const el = PAD.target;
  PAD.target = null;
  if (!el || el.contains(e.target)) return;
  e.stopImmediatePropagation();
  e.preventDefault();
  if (el.isConnected) el.click();
}, true);
// L'écran a changé sous le cadre (liste chargée, fenêtre ouverte ou fermée) : il se replace.
const padWatch = () => {
  if (!PAD.on || PAD.waiting) return;
  PAD.waiting = true;
  requestAnimationFrame(() => { PAD.waiting = false; if (PAD.on) padFind(); });
};
new MutationObserver(padWatch).observe(document.body, { subtree: true, childList: true, attributes: true, attributeFilter: ['open', 'hidden', 'data-view', 'disabled'] });

$('nav').prepend(h('kbd', {}, 'L1'));
$('nav').append(h('kbd', {}, 'R1'));

$('save').before(h('kbd', {}, 'Start'));
