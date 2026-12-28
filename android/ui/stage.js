'use strict';
// Écran du haut d'une console à deux écrans : montre en grand ce qui est choisi en bas (voir la fin de mobile.js).
// Cette page ne décide de rien : elle dessine le dernier état reçu.

const view = document.getElementById('view');
const back = document.getElementById('back');
const swap = document.getElementById('swap');
const channel = new BroadcastChannel('retroscrap');
let shown = {};

function h(tag, props = {}, ...children) {
  const node = document.createElement(tag);
  for (const [key, value] of Object.entries(props)) {
    if (key === 'class') node.className = value;
    else if (key.startsWith('on')) node.addEventListener(key.slice(2), value);
    else node.setAttribute(key, value);
  }
  node.append(...children.filter((c) => c !== null && c !== undefined && c !== ''));
  return node;
}
const sysIcon = (id, className) => h('img', { class: className, src: '/sys/' + encodeURIComponent(id.toLowerCase()) + '?v=2', alt: '' });

function drawing(svg) {
  const node = h('i', { class: 'shape' });
  node.innerHTML = svg;
  return node;
}

const welcome = (hint) => [h('div', { class: 'middle' }, h('img', { class: 'logo', src: '/logo.png', alt: 'RetroScrap' }), h('p', {}, hint))];

const consoleView = (s) => [h('div', { class: 'middle' }, drawing(s.console.shape), h('h1', {}, s.console.name), h('p', {}, s.console.room))];

const factsOf = (s) => s.system.facts.map((fact) => h('li', {}, fact));

// Peu de pochettes : une rangée au centre plutôt qu'un mur à trous.
const systemView = (s) => {
  const covers = s.covers ?? [];   // pas encore lues : la place reste libre
  const about = [sysIcon(s.system.id, 'sys'), h('h1', {}, s.system.name), h('ul', { class: 'facts' }, ...factsOf(s)), h('p', { class: 'advice' }, s.hint)];
  if (s.covers && !covers.length) return [h('div', { class: 'middle' }, ...about)];
  return [
    h('div', { class: covers.length < 10 ? 'few' : 'wall' }, ...covers.slice(0, covers.length < 10 ? 3 : 24).map((src, i) => h('img', { src, alt: '', style: `--i:${i}`, onerror: (e) => e.target.remove() }))),
    h('div', { class: 'system' }, ...about),
  ];
};

/** L'image en grand. En attendant qu'elle soit lue, sa version réduite, déjà connue de la liste, tient sa place. */
function bigPicture(small, big, none) {
  const node = h('img', { src: small, alt: '', class: 'quick', decoding: 'sync', onerror: () => node.replaceWith(h('span', {}, none)) });
  const full = new Image();
  full.src = big;
  full.decode().then(() => { node.src = big; node.className = ''; }, () => { node.className = ''; });
  return node;
}

function gameView({ game, system }) {
  const active = game.roles.find((r) => r.id === game.active) ?? game.roles[0];

  return [
    h('section', { class: 'caption' },
      h('p', { class: 'origin' }, sysIcon(system.id, 'sys'), system.name),
      game.logo ? h('img', { class: 'game-logo', src: game.logo, alt: '', onerror: (e) => { e.target.nextElementSibling.className = ''; e.target.remove(); } }) : null,
      h('h1', { class: game.logo ? 'second' : '' }, game.name),
      h('p', {}, game.date),
      h('p', { class: 'text' }, game.text)),
    h('section', { class: 'focus' }, !active.src ? h('span', {}, game.none)
      : active.video ? h('video', { src: active.src, muted: '', loop: '', autoplay: '', playsinline: '' }) : bigPicture(active.src, game.big, game.none)),
    h('section', { class: 'strip' }, ...game.roles.map((role) => h('button', {
      class: (role.id === active.id ? 'on ' : '') + (role.src ? '' : 'missing'), type: 'button',
      onclick: () => channel.postMessage({ type: 'role', id: role.id }),
    }, h('span', {}, role.src ? (role.video ? '▶' : h('img', { src: role.src, alt: '', onerror: (e) => e.target.replaceWith('–') })) : '–'), h('b', {}, role.label), role.badge ? h('em', {}, role.badge) : null))),
  ];
}

function render(s) {
  Object.assign(document.documentElement.dataset, { theme: s.theme, accent: s.accent });
  // Seule la taille du dossier vient d'arriver, par exemple : les pochettes restent en place.
  const facts = JSON.stringify(s.system?.facts);
  const content = JSON.stringify({ ...s, system: { ...s.system, facts: 0 } });
  const known = content === shown.content;
  if (known && facts === shown.facts) return;
  shown = { content, facts };
  if (known) { view.querySelector('.facts')?.replaceChildren(...factsOf(s)); return; }
  // Si l'application s'est trompée d'écran, c'est celui-ci que l'on a sous les pouces : le bouton est donc ici aussi.
  swap.hidden = !!s.game;
  swap.setAttribute('aria-label', s.swap);
  const picture = s.game?.back ?? '';
  back.style.backgroundImage = picture ? `url("${picture}")` : '';
  const kind = s.view === 'pick' ? 'welcome' : s.game ? 'game' : s.system ? 'system' : 'console';
  // L'apparition en fondu ne se rejoue que si l'on change de console, de système ou de jeu.
  const subject = [kind, s.console?.name, s.system?.id, s.game?.file].join('|');
  if (document.body.dataset.subject !== subject) { view.classList.remove('enter'); void view.offsetWidth; view.classList.add('enter'); }
  document.body.dataset.subject = subject;
  document.body.dataset.kind = kind;
  view.replaceChildren(...(kind === 'welcome' ? welcome(s.hint) : kind === 'game' ? gameView(s) : kind === 'system' ? systemView(s) : consoleView(s)));
}

const hello = () => channel.postMessage({ type: document.hidden ? 'bye' : 'hello' });
channel.onmessage = ({ data }) => {
  if (data.type === 'state') render(data);
  else if (data.type === 'who') hello();
};
document.addEventListener('visibilitychange', hello);
swap.addEventListener('click', (e) => { e.stopPropagation(); fetch('/api/device/swap', { method: 'POST' }).catch(() => {}); });
// L'écran du bas a pu être recouvert par une autre application : toucher celui du haut le rappelle.
document.addEventListener('click', () => fetch('/api/device/front', { method: 'POST' }).catch(() => {}));
view.replaceChildren(...welcome(''));
hello();
