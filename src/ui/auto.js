'use strict';

/* --- Scrap automatique : réglages, avancement et bilan --- */

const COCOON_MEDIA = [
  { id: 'icon', icon: 'thumbnail', label: 'Icône' },
  { id: 'logo', icon: 'marquee', label: 'Logo' },
  { id: 'image', icon: 'image', label: 'Capture' },
  { id: 'banner', icon: 'fanart', label: 'Bannière' },
];
const autoMedia = () => (isCocoon() ? COCOON_MEDIA : AUTO_MEDIA.filter((m) => m.id !== 'video' || !onAndroid()));   // pas de FFmpeg sur Android
const autoOn = (id) => AUTO.media[id] && autoMedia().some((m) => m.id === id);

const AUTO_MEDIA = [
  { id: 'image', icon: 'image', label: 'Image' },
  { id: 'logo', icon: 'marquee', label: 'Logo' },
  { id: 'video', icon: 'video', label: 'Vidéo', note: 'plus long' },
  { id: 'desc', icon: 'desc', label: 'Description' },
];

// Petits dessins pour reconnaître chaque type d'image d'un coup d'œil.
const STYLE_ART = {
  screenshot: '<rect x="4" y="6" width="56" height="36" rx="3"/><path d="M4 34h16l6-8 8 5 7-9 8 8h11" /><rect class="fill" x="17" y="17" width="6" height="9" rx="1"/><circle class="fill" cx="46" cy="15" r="3"/><path d="M8 11h9"/>',
  title: '<rect x="4" y="6" width="56" height="36" rx="3"/><path class="thick" d="M15 19h34"/><path d="M21 26h22"/><path class="fill" d="M24 32l0 5 4-2.5z"/><path d="M31 34.5h10"/>',
  boxart: '<rect x="19" y="3" width="28" height="42" rx="2"/><path d="M24 3v42"/><path class="thick" d="M29 11h13"/><circle cx="35.5" cy="27" r="7"/><path class="fill" d="M33.5 23.5v7l5.5-3.5z"/>',
  artwork: '<rect x="2" y="10" width="60" height="28" rx="3"/><path d="M2 32l14-11 11 9 9-6 12 9"/><circle class="fill" cx="49" cy="18" r="3.5"/>',
};

const AUTO = {
  state: null,            // dernier état reçu du serveur
  since: 0,               // résultats déjà reçus
  results: new Map(),     // « système|jeu » → dernier résultat
  poll: null,
  tab: 'all',
  media: { image: true, logo: true, video: false, desc: true, icon: true, banner: true },
  iconStyle: 'artwork',   // Cocoon : le type d'image préféré vaut pour l'icône, l'image principale là-bas
  fallback: true,
  systems: new Set(),
  seen: true,             // le bilan a été vu : la pastille peut disparaître
};
try { Object.assign(AUTO.media, JSON.parse(localStorage.getItem('autoMedia') ?? '{}')); } catch { /* stockage indisponible */ }
try { AUTO.fallback = localStorage.getItem('autoFallback') !== 'no'; } catch { /* stockage indisponible */ }
try { AUTO.iconStyle = localStorage.getItem('iconStyle') ?? AUTO.iconStyle; } catch { /* stockage indisponible */ }
if (!IMAGE_STYLES.some((s) => s.id === AUTO.iconStyle)) AUTO.iconStyle = 'artwork';

const autoActive = () => ['list', 'run', 'info'].includes(AUTO.state?.phase);

/* --- Réglages --- */

function openAuto() {
  if (!S.system) { toast(t('Choisis d’abord un système à gauche.'), true); return; }
  // Un scrap en cours, ou un bilan pas encore vu : on le montre au lieu du formulaire.
  if (autoActive() || !AUTO.seen) showAutoRun(); else showAutoForm();
  if (!$('autoDialog').open) $('autoDialog').showModal();
  if (!ffmpegState) loadFfmpeg();
}

function showAutoForm() {
  AUTO.systems = new Set([S.system.id]);
  $('autoForm').hidden = false;
  $('autoRun').hidden = true;
  for (const id of ['autoReload', 'autoAgain', 'autoStop', 'autoBack']) $(id).hidden = true;
  $('autoStart').hidden = false;
  $('autoFallback').checked = AUTO.fallback;
  $('autoKeyHint').hidden = S.state.settings.hasSgdbKey;
  renderAutoForm();
}

/** Bouton à bascule des réglages (média, type d'image, système). */
const toggle = (on, className, onclick, ...children) =>
  h('button', { type: 'button', class: className + (on ? ' on' : ''), 'aria-pressed': String(on), onclick }, ...children);

function renderAutoForm() {
  $('autoMedia').replaceChildren(...autoMedia().map((m) => toggle(AUTO.media[m.id], 'pick', () => {
    AUTO.media[m.id] = !AUTO.media[m.id];
    renderAutoForm();
  }, statusIcon(m.icon, true), h('span', {}, t(m.label)), m.note ? h('small', {}, t(m.note)) : null)));

  const cocoon = isCocoon();
  $('autoStyleBox').hidden = !(cocoon ? AUTO.media.icon : AUTO.media.image);
  $('autoStyleTitle').textContent = cocoon ? t('Quel type d’image préfères-tu pour l’icône ?') : t('Quel type d\'image préfères-tu ?');
  $('autoStyles').replaceChildren(...IMAGE_STYLES.map((s) => {
    const art = h('span', { class: 'art' });
    art.innerHTML = `<svg viewBox="0 0 64 48" aria-hidden="true">${STYLE_ART[s.id]}</svg>`;
    return toggle((cocoon ? AUTO.iconStyle : S.style) === s.id, 'style-card', () => {
      if (cocoon) { AUTO.iconStyle = s.id; try { localStorage.setItem('iconStyle', s.id); } catch { /* stockage indisponible */ } }
      else { setImageStyle(s.id); renderCandidates(); }
      renderAutoForm();
    },
      art, h('b', {}, t(s.label)), h('small', {}, t(s.hint)));
  }));

  const systems = autoSystems();
  const chips = systems.map((s) => {
    const chip = toggle(AUTO.systems.has(s.id), 'sys-chip', () => {
      if (AUTO.systems.has(s.id)) AUTO.systems.delete(s.id); else AUTO.systems.add(s.id);
      renderAutoForm();
    }, h('img', { src: logoUrl(s.id), alt: '' }), h('span', {}, shortName(s)), h('small', {}, String(s.count)));
    chip.title = SYSTEM_NAMES[s.id.toLowerCase()] ?? s.name;
    return chip;
  });
  $('autoSystems').replaceChildren(...chips);
  $('autoAll').textContent = systems.every((s) => AUTO.systems.has(s.id)) ? t('Tout décocher') : t('Tout cocher');
  $('autoAll').hidden = systems.length < 2;

  renderFfmpeg();
  const nothing = !autoMedia().some((m) => AUTO.media[m.id]) || !AUTO.systems.size;
  $('autoStart').disabled = nothing || (autoOn('video') && ffmpegState?.found === false);
  const games = systems.filter((s) => AUTO.systems.has(s.id)).reduce((n, s) => n + s.count, 0);
  $('autoSummary').textContent = nothing ? t('Choisis au moins un élément et un système.')
    : t('{games} jeu(x) à vérifier dans {systems} système(s)', { games, systems: AUTO.systems.size });
}

/** Ce que l'on peut cocher : les systèmes affichés qui ont des jeux, et celui que l'on regarde. */
const autoSystems = () => S.systems.filter((s) => s.count > 0 && (systemVisible(s) || s === S.system));

async function startAuto() {
  AUTO.fallback = $('autoFallback').checked;
  try {
    localStorage.setItem('autoMedia', JSON.stringify(AUTO.media));
    localStorage.setItem('autoFallback', AUTO.fallback ? 'yes' : 'no');
  } catch { /* stockage indisponible */ }
  $('autoStart').disabled = true;
  try {
    const state = await api('/api/auto/start', {
      json: {
        profile: S.profileId, systems: [...AUTO.systems], ...Object.fromEntries(Object.keys(AUTO.media).map((id) => [id, !!autoOn(id)])),
        style: isCocoon() ? 'screenshot' : S.style, fallback: !isCocoon() && AUTO.fallback, iconStyle: AUTO.iconStyle, iconFallback: AUTO.fallback,
      },
    });
    AUTO.since = 0;
    AUTO.results.clear();
    AUTO.tab = 'all';
    AUTO.seen = false;
    receiveAuto(state);
    showAutoRun();
    pollAuto();
  } catch (error) {
    if (error.code === 'ffmpeg-missing') await loadFfmpeg();
    toast(error.message, true);
    $('autoStart').disabled = false;
  }
}

/* --- Avancement --- */

function pollAuto() {
  clearTimeout(AUTO.poll);
  AUTO.poll = setTimeout(async () => {
    try { receiveAuto(await api('/api/auto?' + q({ since: AUTO.since }))); } catch { /* on réessaie au prochain passage */ }
    if (autoActive()) pollAuto(); else finishAuto();
  }, 700);
}

function receiveAuto(state) {
  AUTO.state = state;
  for (const result of state.results) {
    AUTO.since = Math.max(AUTO.since, result.index + 1);
    const key = result.system + '|' + result.game;
    AUTO.results.delete(key);          // un jeu qui revient (description) repasse en tête
    AUTO.results.set(key, result);
    if (result.updated && state.profile === S.profileId && S.system?.id === result.system) updateListedGame(result.updated);
  }
  if (state.results.length && state.profile === S.profileId) { renderAutoCount(); spaceChanged(); }
  renderAutoPill();
  if ($('autoDialog').open && !$('autoRun').hidden) renderAutoRun(state.results.length > 0);
}

/** Met à jour la liste, et le jeu ouvert si l'utilisateur n'y a rien modifié. */
function updateListedGame(game) {
  const untouched = S.game?.path === game.path && pendingCount() === 0;
  replaceGame(game);
  refreshRow(game);
  if (!untouched) return;
  S.game = game;
  S.version = Date.now();
  renderSlots();
  fillInfo();
}

function finishAuto() {
  const s = AUTO.state;
  if (!s || s.phase === 'idle') return;
  if ($('autoDialog').open) { AUTO.seen = true; renderAutoRun(true); }
  else toast(s.phase === 'failed' ? s.error : t('Scrap auto terminé : {n} jeu(x) complété(s).', { n: s.complete }), s.phase === 'failed');
  renderAutoPill();
}

function renderAutoPill() {
  const s = AUTO.state;
  const pill = $('autoPill');
  pill.hidden = !s || s.phase === 'idle' || (!autoActive() && AUTO.seen);
  if (pill.hidden) return;
  pill.classList.toggle('active', autoActive());
  pill.textContent = '✨ ' + (s.phase === 'list' ? t('Recherche des jeux…')
    : s.phase === 'run' ? `${s.done} / ${s.total}`
    : s.phase === 'info' ? t('Descriptions {done} / {total}', { done: s.infoDone, total: s.infoTotal })
    : s.phase === 'failed' ? t('Interrompu') : t('Terminé'));
}

function showAutoRun() {
  $('autoForm').hidden = true;
  $('autoRun').hidden = false;
  $('autoStart').hidden = true;
  if (!autoActive()) AUTO.seen = true;
  renderAutoPill();
  renderAutoRun(true);
}

/** Jeux auxquels il manque encore quelque chose : à finir à la main. */
const autoLeft = () => [...AUTO.results.values()].filter((r) => r.missing.length || r.error);

function renderAutoRun(withList) {
  const s = AUTO.state;
  if (!s) return;
  const active = autoActive();
  const percent = s.phase === 'list' ? 0 : s.phase === 'info' ? (s.infoTotal ? (s.infoDone / s.infoTotal) * 100 : 100) : s.total ? (s.done / s.total) * 100 : 100;
  const titles = {
    list: t('Recherche des jeux incomplets…'),
    run: t('{done} jeu(x) sur {total}', { done: s.done, total: s.total }),
    info: t('Images terminées. Dernières descriptions : {done} / {total}', { done: s.infoDone, total: s.infoTotal }),
    done: s.total ? t('Terminé : {n} jeu(x) complété(s)', { n: s.complete }) : t('Rien à faire : aucun jeu incomplet.'),
    stopped: t('Arrêté : {n} jeu(x) complété(s)', { n: s.complete }),
    failed: t('Interrompu'),
  };
  $('autoTitle').textContent = s.stopping ? t('Arrêt en cours…') : titles[s.phase] ?? '';
  $('autoBar').style.width = percent + '%';
  $('autoBar').classList.toggle('waiting', s.phase === 'list');
  $('autoEta').textContent = s.phase === 'run' && s.done >= 3 && s.seconds > 3
    ? t('reste environ {time}', { time: formatDuration((s.seconds / s.done) * (s.total - s.done)) })
    : !active && s.total ? t('en {time}', { time: formatDuration(s.seconds) }) : '';
  $('autoNow').textContent = active ? s.current.slice(0, 3).join(' · ')
    : s.phase === 'failed' ? s.error : '';
  $('autoNow').classList.toggle('bad', s.phase === 'failed');

  const notices = [...s.notices];
  if (s.phase === 'info') notices.unshift(t('Wikipédia limite le nombre de demandes : cette étape est plus lente. Tu peux l’arrêter, tout le reste est déjà enregistré.'));
  $('autoNotices').replaceChildren(...notices.map((text) => h('div', { class: 'auto-notice' }, 'ℹ️ ' + text)));

  $('autoStop').hidden = !active;
  $('autoStop').disabled = !!s.stopping;
  $('autoBack').hidden = !active;
  $('autoAgain').hidden = active;
  $('autoReload').hidden = active || profile()?.mode !== 'ssh' || s.complete + s.partial === 0;
  $('autoSummary').textContent = s.total && s.phase !== 'list'
    ? t('{complete} complets · {partial} en partie · {empty} introuvables', { complete: s.complete, partial: s.partial, empty: s.empty }) : '';

  if (!withList) return;
  const left = autoLeft();
  $('autoTabs').hidden = !AUTO.results.size;
  $('autoTabs').replaceChildren(...[['all', t('Tous ({n})', { n: AUTO.results.size })], ['left', t('À finir à la main ({n})', { n: left.length })]]
    .map(([id, label]) => h('button', { type: 'button', class: AUTO.tab === id ? 'on' : '', onclick: () => { AUTO.tab = id; renderAutoRun(true); } }, label)));
  // Les derniers arrivés en haut ; au-delà de 200 lignes, la liste n'apprendrait plus rien.
  const rows = (AUTO.tab === 'left' ? left : [...AUTO.results.values()]).reverse().slice(0, 200).map(autoRow);
  $('autoList').replaceChildren(...(rows.length ? rows
    : [h('div', { class: 'loading' }, active ? t('Les jeux apparaîtront ici au fur et à mesure.') : AUTO.tab === 'left' ? t('Plus rien à compléter à la main. 🎉') : '')]));
}

function autoRow(result) {
  const asked = STATUS_ICONS.filter((i) => result.added.includes(i.id) || result.missing.includes(i.id));
  const name = SYSTEM_NAMES[result.system.toLowerCase()] ?? result.system;
  return h('button', { type: 'button', class: 'auto-row', title: t('Ouvrir ce jeu'), onclick: () => openAutoGame(result) },
    h('span', { class: 'auto-thumb' }, result.thumb ? h('img', { loading: 'lazy', src: '/api/proxy?key=' + result.thumb, alt: '', onerror: (e) => e.target.remove() }) : '—'),
    h('span', { class: 'name' }, result.name, h('small', {}, result.error ? result.error : name)),
    h('span', { class: 'status-icons' }, ...asked.map((i) => statusIcon(i.id, result.added.includes(i.id)))));
}

/** Ouvre un jeu du bilan, en changeant de système si besoin. */
async function openAutoGame(result) {
  $('autoDialog').close();
  if (AUTO.state.profile !== S.profileId) return;
  if (S.system?.id !== result.system) {
    const system = S.systems.find((s) => s.id === result.system);
    if (!system) return;
    await selectSystem(system);
  }
  const game = S.games.find((g) => g.path === result.game);
  if (game) { selectGame(game); showRow(game.path); }
}

/* --- Événements --- */

$('openAuto').addEventListener('click', openAuto);
$('autoPill').addEventListener('click', openAuto);
$('autoStart').addEventListener('click', startAuto);
$('autoClose').addEventListener('click', () => $('autoDialog').close());
$('autoBack').addEventListener('click', () => $('autoDialog').close());
$('autoAgain').addEventListener('click', showAutoForm);
$('autoStop').addEventListener('click', async () => {
  $('autoStop').disabled = true;
  try { AUTO.state = { ...await api('/api/auto/stop', {}), results: [] }; renderAutoRun(false); } catch (error) { toast(error.message, true); }
});
$('autoReload').addEventListener('click', () => withFeedback(async () => (await api('/api/reload/' + S.profileId, {})).message));
$('autoAll').addEventListener('click', () => {
  const all = autoSystems().map((s) => s.id);
  AUTO.systems = new Set(all.every((id) => AUTO.systems.has(id)) ? [] : all);
  renderAutoForm();
});
$('autoAddKey').addEventListener('click', () => {
  $('autoDialog').close();
  $('openSettings').click();
  showTab('sources');
  if (!onAndroid()) $('sgdbKey').focus();
});
window.addEventListener('beforeunload', (e) => { if (autoActive()) e.preventDefault(); });

// L'interface a pu être rechargée (changement de langue…) pendant un scrap : on reprend le suivi.
api('/api/auto?since=0').then((state) => {
  if (state.phase === 'idle') return;
  AUTO.state = state;
  if (autoActive()) { AUTO.seen = false; receiveAuto(state); pollAuto(); }
}).catch(() => { /* pas encore de scrap */ });
