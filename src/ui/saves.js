'use strict';

/* --- Sauvegardes d'un jeu : import, export, copies de sécurité --- */

const SV = {
  target: null,      // { profile, system, game } et nom affiché
  data: null,        // dernier état reçu
  stage: null,       // fichiers reçus, en attente de confirmation
  picking: '',       // dossier affiché dans le sélecteur
  found: null,       // résultats de la recherche sur Internet
  turn: null,        // recherche en cours : une réponse en retard est ignorée
  taken: null,       // sauvegarde choisie dans ces résultats : { item, flip, canFlip }
  busy: false,
};

const SAVE_NAME = /\.(srm|sav|dsv|rtc|mcr|eep|mpk|fla|sra|brm|state(\d+|\.auto)?)$/i;

const svJson = (extra) => ({ json: { profile: SV.target.profile, system: SV.target.system, game: SV.target.game, ...extra } });
const svRaw = (path) => '/api/files/raw?' + q({ profile: SV.target.profile, path });
/** Chemin court : sans « roms/ports/ », que l'utilisateur connaît déjà. */
const svShort = (path) => path.replace(/^(roms\/)?ports\//i, '');

async function openSaves() {
  if (!S.game || !S.system) return;
  SV.target = { profile: S.profileId, system: S.system.id, game: S.game.path, name: S.game.name };
  SV.data = SV.found = SV.turn = null;
  discardStage();
  $('savesGame').textContent = '— ' + S.game.name;
  svShow('main');
  if (!$('savesDialog').open) $('savesDialog').showModal();
  await loadSaves();
}

/** Une seule vue à la fois : liste, recherche sur Internet, confirmation d'import, ou choix d'un dossier. */
function svShow(view) {
  $('savesMain').hidden = view !== 'main';
  $('savesFind').hidden = view !== 'find';
  $('savesPlan').hidden = view !== 'plan';
  $('savesPick').hidden = view !== 'pick';
}

async function loadSaves() {
  const target = SV.target;
  if (!target) return;
  $('savesList').replaceChildren(h('div', { class: 'loading' }, t('Recherche des sauvegardes…')));
  $('savesBackupsBox').hidden = true;
  $('savesRunning').hidden = true;
  $('savesExportAll').disabled = true;
  try {
    const data = await api('/api/saves?' + q({ profile: target.profile, system: target.system, game: target.game }));
    if (SV.target !== target) return;
    SV.data = data;
    renderSaves();
  } catch (error) {
    if (SV.target === target) $('savesList').replaceChildren(h('div', { class: 'error-box' }, error.message));
  }
}

function saveLabel(item) {
  switch (item.kind) {
    case 'battery': return t('Sauvegarde du jeu');
    case 'clock': return t('Horloge du jeu');
    case 'state': return item.slot === 'auto' ? t('Sauvegarde instantanée automatique')
      : item.slot ? t('Sauvegarde instantanée n° {n}', { n: item.slot }) : t('Sauvegarde instantanée');
    case 'psp': return item.title || t('Sauvegarde du jeu');
    case 'folder': return t('Dossier de sauvegardes');
    case 'config': return t('Réglages et sauvegardes');
    case 'custom': return t('Dossier choisi à la main');
    case 'shared': return t('Carte mémoire commune à tous les jeux');
    default: return item.name;
  }
}

const SAVE_ICONS = { battery: '💾', clock: '🕒', state: '📸', psp: '💾', folder: '📁', config: '📁', custom: '📁', shared: '🗂️', file: '💾' };
const isFolderKind = (kind) => ['folder', 'config', 'custom'].includes(kind);

function saveRow(item) {
  const where = isFolderKind(item.kind) ? svShort(item.id) : item.kind === 'file' ? svShort(item.folder) : item.name;
  const details = [where, item.files > 1 && item.kind !== 'state' ? t('{n} fichiers', { n: item.files }) : null, fileSize(item.size), fileDate(item.modified)];
  return h('div', { class: 'save-row' },
    h('span', { class: 'save-icon' }, item.thumb ? h('img', { src: svRaw(item.thumb), alt: '', loading: 'lazy', onerror: (e) => e.target.replaceWith(SAVE_ICONS[item.kind]) }) : SAVE_ICONS[item.kind] ?? '💾'),
    h('div', { class: 'save-text' },
      h('b', {}, saveLabel(item)),
      h('span', { class: 'muted', title: item.id }, details.filter(Boolean).join(' · '))),
    isFolderKind(item.kind) ? h('button', { class: 'ghost small', type: 'button', onclick: () => openFiles(item.id) }, t('Voir les fichiers')) : null,
    h('button', { class: 'ghost small', type: 'button', onclick: () => exportSaves([item]) }, t('Exporter')),
    item.deletable ? h('button', { class: 'ghost small danger', type: 'button', title: t('Supprimer'), 'aria-label': t('Supprimer'), onclick: () => deleteSave(item) }, '🗑') : null);
}

function renderSaves() {
  const { items, backups, canImport, running, isPort } = SV.data;
  $('savesRunning').hidden = !running;
  $('savesExportAll').disabled = !items.length;
  $('savesExportAll').hidden = items.length < 2;
  $('savesImportRow').hidden = !canImport;
  $('savesFindOpen').hidden = isPort;   // chaque port a son format : aucune collection publique
  $('savesCustom').hidden = !SV.data.custom;
  $('savesCustomPath').textContent = colon(t('Dossier choisi à la main'), svShort(SV.data.custom ?? ''));
  $('savesDirLabel').hidden = !isPort && !SV.data.custom && !/^psp/i.test(SV.target.system);
  $('savesElsewhere').hidden = !canImport;
  $('savesList').replaceChildren(...(items.length ? items.map(saveRow) : [
    h('div', { class: 'save-empty' }, canImport
      ? t(isPort ? 'Ce jeu n’a pas encore de sauvegarde sur la console. Tu peux en importer une.' : 'Ce jeu n’a pas encore de sauvegarde sur la console. Tu peux en importer une, ou en chercher une sur Internet.')
      : t('RetroScrap n’a pas trouvé où ce jeu range ses sauvegardes. Lance-le et sauvegarde une fois, ou indique son dossier.'),
    canImport ? null : h('button', { class: 'primary', type: 'button', onclick: () => pickFolder(SV.data.start) }, t('Choisir le dossier…')))]));

  $('savesBackupsBox').hidden = !backups.length;
  $('savesBackupsTitle').textContent = t('Copies de sécurité sur ce PC ({n})', { n: backups.length });
  const reasons = { import: t('avant un import'), delete: t('avant une suppression'), restore: t('avant une restauration') };
  $('savesBackups').replaceChildren(...backups.map((b) => h('div', { class: 'save-row' },
    h('span', { class: 'save-icon' }, '🛟'),
    h('div', { class: 'save-text' },
      h('b', {}, new Date(b.date).toLocaleString(LOCALE, { dateStyle: 'medium', timeStyle: 'short' })),
      h('span', { class: 'muted', title: b.files.join('\n') }, [reasons[b.reason], b.files.length > 1 ? t('{n} fichiers', { n: b.files.length }) : b.files[0], fileSize(b.size)].filter(Boolean).join(' · '))),
    h('button', { class: 'ghost small', type: 'button', onclick: () => restoreSave(b) }, t('Remettre sur la console')),
    h('button', { class: 'ghost small', type: 'button', onclick: () => exportBackup(b) }, t('Exporter')))));
}

/** Bloque les boutons pendant une opération et montre l'avancement si elle dure. */
async function svRun(action) {
  if (SV.busy) return undefined;
  SV.busy = true;
  const dialog = $('savesDialog');
  dialog.classList.add('busy');
  $('savesClose').disabled = true;   // fermer effacerait les fichiers en cours d'envoi
  const timer = setInterval(async () => {
    try {
      const p = await api('/api/saves/progress');
      if (!SV.busy || !p.active) return;
      const names = { export: t('Copie vers le PC…'), backup: t('Copie de sécurité…'), import: t('Écriture sur la console…'), restore: t('Écriture sur la console…') };
      $('savesProgress').hidden = false;
      $('savesProgressText').textContent = p.idle >= STALLED ? stalledText(p.idle) : `${names[p.phase] ?? ''} ${fileSize(p.done)} / ${fileSize(p.total)}`;
      $('savesProgress').classList.toggle('waiting', p.idle >= STALLED);
      $('savesProgressBar').style.width = `${p.total ? Math.min(100, (p.done / p.total) * 100) : 0}%`;
    } catch { /* l'opération elle-même signalera l'erreur */ }
  }, 500);
  try {
    return await action();
  } catch (error) {
    toast(error.message, true);
    return undefined;
  } finally {
    clearInterval(timer);
    SV.busy = false;
    dialog.classList.remove('busy');
    $('savesClose').disabled = false;
    $('savesProgress').hidden = true;
  }
}

/* --- Export --- */

function svDownload(file) {
  const link = h('a', { href: '/api/saves/download?' + q({ token: file.token }), download: file.name });
  document.body.append(link);
  link.click();
  link.remove();
  if (!webview) toast(t('« {name} » exporté dans tes Téléchargements.', { name: file.name }));   // sinon : voir renderDownloads
}

async function exportSaves(items) {
  const size = items.reduce((sum, i) => sum + i.size, 0);
  if (size > 300 * 1024 * 1024 && !confirm(t('Ce dossier fait {size} : il contient sans doute le jeu lui-même, pas seulement ses sauvegardes. Exporter quand même ?', { size: fileSize(size) }))) return;
  await svRun(async () => svDownload(await api('/api/saves/export', svJson({ ids: items.map((i) => i.id) }))));
}
const exportBackup = (backup) => svRun(async () => svDownload(await api('/api/saves/export-backup', svJson({ id: backup.id }))));

/* --- Suppression, restauration --- */

async function deleteSave(item) {
  if (!confirm(t('Supprimer cette sauvegarde de la console ?') + `\n\n${saveLabel(item)}\n${item.name}\n\n` + t('Une copie est d’abord gardée sur ce PC : tu pourras la remettre.'))) return;
  const done = await svRun(() => api('/api/saves/delete', svJson({ ids: [item.id] })));
  if (done) toast(t('Sauvegarde supprimée. Une copie est gardée sur ce PC.'));
  await loadSaves();
}

async function restoreSave(backup) {
  const date = new Date(backup.date).toLocaleString(LOCALE, { dateStyle: 'medium', timeStyle: 'short' });
  if (!confirm(t('Remettre sur la console la sauvegarde du {date} ?', { date }) + '\n\n' + t('Celle qui s’y trouve maintenant est d’abord copiée sur ce PC.')
    + (SV.data.running ? '\n\n⚠ ' + t('Un jeu est lancé sur la console : quitte-le d’abord.') : ''))) return;
  const done = await svRun(() => api('/api/saves/restore', svJson({ id: backup.id })));
  if (done) toast(t('Sauvegarde remise sur la console.'));
  await loadSaves();
}

/* --- Import : envoi, aperçu, confirmation --- */

function discardStage() {
  if (SV.stage) api('/api/saves/discard?' + q({ stage: SV.stage }), {}).catch(() => {});
  SV.stage = SV.taken = null;
}

/** Prépare l'import de fichiers ({ rel, file }) : rien n'est écrit sur la console à ce stade. */
async function stageSaves(files) {
  files = files.filter((f) => !f.rel.split('/').some(isJunk));
  if (!files.length) { toast(t('Aucun fichier à importer.'), true); return; }
  if (!SV.data?.canImport) { toast(t('Indique d’abord le dossier des sauvegardes de ce jeu.'), true); return; }
  discardStage();
  const stage = crypto.randomUUID().replaceAll('-', '');
  const plan = await svRun(async () => {
    for (const { rel, file } of files) await api('/api/saves/stage?' + q({ stage, path: rel }), { body: file });
    return api('/api/saves/plan', svJson({ stage }));
  });
  SV.stage = stage;
  SV.flip = false;
  if (plan) renderPlan(plan); else discardStage();
}

/** L'autre sens des octets, quand il a fallu le deviner : pour une sauvegarde trouvée ici, ou pour un fichier glissé. */
function flipOf(plan) {
  if (SV.taken) return { can: SV.taken.canFlip, on: SV.taken.flip, go: () => takeSave(SV.taken.item, !SV.taken.flip) };
  return { can: plan.canFlip, on: SV.flip, go: () => { SV.flip = !SV.flip; replan(plan.into); } };
}

function renderPlan(plan) {
  const { lines, warnings, skipped, setAside, targets, into, running } = plan;
  const replaced = lines.filter((l) => l.replaces);
  const shown = lines.slice(0, 30);
  const line = (l) => h('div', { class: 'plan-line' },
    h('div', { class: 'plan-names' },
      h('span', { title: l.source }, l.source.split('/').pop()),
      h('span', { class: 'muted' }, '→'),
      h('b', { title: `${l.folder}/${l.target}` }, l.target)),
    h('span', { class: l.replaces ? 'plan-tag replace' : 'plan-tag' }, l.replaces ? t('remplace') : t('nouveau')),
    h('span', { class: 'muted plan-size' }, l.replaces && l.oldSize !== l.size ? `${fileSize(l.oldSize)} → ${fileSize(l.size)}` : fileSize(l.size)));

  const latest = replaced.map((l) => l.oldDate).sort().pop();
  const flip = flipOf(plan);
  $('savesPlanBody').replaceChildren(...[
    SV.taken ? h('div', { class: 'plan-found' }, h('b', {}, SV.taken.item.note || SV.taken.item.game),
      h('span', { class: 'muted' }, [stageText(SV.taken.item), colon(t('Trouvée sur'), SV.taken.item.source), authorText(SV.taken.item), regionText(SV.taken.item)].filter(Boolean).join(' · '))) : null,
    h('p', {}, lines.length === 1 ? (replaced.length
      ? t('Ce fichier remplacera celui de la console ({date}).', { date: fileDate(latest) || t('date inconnue') })
      : t('Ce fichier sera ajouté sur la console. Rien n’est remplacé.'))
      : replaced.length ? t('{n} fichiers à copier, dont {r} qui remplacent ceux de la console ({date}).', { n: lines.length, r: replaced.length, date: fileDate(latest) || t('date inconnue') })
      : t('{n} fichiers à copier. Rien n’est remplacé.', { n: lines.length })),
    targets.length > 1 ? h('label', { class: 'plan-into' }, t('Ranger dans'),
      h('select', { onchange: (e) => replan(e.target.value) }, ...targets.map((f) => h('option', { value: f, selected: f === into }, svShort(f))))) : null,
    h('div', { class: 'plan-lines' }, ...shown.map(line),
      lines.length > shown.length ? h('div', { class: 'muted' }, t('… et {n} autre(s)', { n: lines.length - shown.length })) : null),
    h('div', { class: 'muted' }, colon(t('Dossier sur la console'), [...new Set(lines.map((l) => l.folder))].slice(0, 3).join(', '))),
    running ? h('div', { class: 'saves-warning' }, '⚠ ' + t('Un jeu est lancé sur la console. Quitte-le avant d’importer : en se fermant, il réécrirait son ancienne sauvegarde.')) : null,
    SV.taken?.item.fit === 'other' ? h('div', { class: 'saves-warning' }, '⚠ ' + t('Cette sauvegarde vient d’une autre version du jeu ({region}) : il ne la reconnaîtra peut-être pas.', { region: regionText(SV.taken.item) })) : null,
    ...warnings.map((w) => h('div', { class: 'saves-warning' }, '⚠ ' + w)),
    flip.can ? h('div', { class: 'saves-note' }, flip.on
      ? t('C’est l’autre variante de cette sauvegarde.') : t('Si le jeu ne reconnaît pas cette sauvegarde, reviens ici et choisis :'), ' ',
      h('button', { class: 'link', type: 'button', onclick: flip.go }, flip.on ? t('Revenir à la première') : t('essayer l’autre variante'))) : null,
    setAside.length ? h('div', { class: 'saves-note' }, t('La sauvegarde instantanée automatique sera mise de côté : sinon, la console reprendrait l’ancienne partie au lancement.')) : null,
    replaced.length || setAside.length ? h('div', { class: 'saves-note' }, '🛟 ' + t('Ce qui est remplacé est d’abord copié sur ce PC : tu pourras le remettre.')) : null,
    skipped.length ? h('div', { class: 'muted' }, colon(t('Ignoré'), skipped.slice(0, 5).map((s) => s.split('/').pop()).join(', ') + (skipped.length > 5 ? '…' : ''))) : null,
  ].filter(Boolean));
  $('savesConfirm').textContent = running ? t('Importer quand même') : t('Importer');
  svShow('plan');
}

async function replan(into) {
  const plan = await svRun(() => api('/api/saves/plan', svJson({ stage: SV.stage, into, flip: SV.flip })));
  if (plan) renderPlan(plan);
}

async function confirmImport() {
  const done = await svRun(() => api('/api/saves/import?' + q({ stage: SV.stage }), {}));
  if (!done) return;   // le message d'erreur est affiché, l'aperçu reste ouvert pour réessayer
  SV.stage = null;
  svShow('main');
  toast(t('Sauvegarde importée. Relance le jeu sur la console pour la retrouver.'));
  await loadSaves();
}

/* --- Recherche d'une sauvegarde publiée par d'autres joueurs --- */

const FIND_PAGE = 40;
const regionText = (item) => item.region.map((r) => ({ us: 'USA', eu: t('Europe'), jp: t('Japon') })[r]).join(', ');

function openFind() {
  svShow('find');
  if (!SV.found) runFind('');
}

/** Sans nom tapé, le serveur part du nom du fichier et du titre affiché. */
async function runFind(name) {
  const { target } = SV;
  const turn = SV.turn = {};
  const list = $('savesFindList');
  $('savesFindName').value = name || cleanTitle(target.name);
  $('savesFindInfo').textContent = '';
  updateFindLink();
  list.replaceChildren(h('div', { class: 'loading' }, t('Recherche dans les collections publiques…')));
  const slow = setTimeout(() => list.append(h('div', { class: 'save-empty muted' }, t('La première recherche est plus longue : le sommaire des collections (7 Mo) est gardé ensuite sur ce PC.'))), 4000);
  try {
    const found = await api('/api/saves/find?' + q({ profile: target.profile, system: target.system, game: target.game, title: target.name, ...(name ? { name } : {}) }));
    if (SV.turn !== turn) return;
    SV.found = found;
    renderFind(FIND_PAGE);
  } catch (error) {
    if (SV.turn === turn) list.replaceChildren(h('div', { class: 'error-box' }, error.message));
  } finally {
    clearTimeout(slow);
  }
}

const cleanTitle = (name) => name.replace(/\s*[([][^)\]]*[)\]]/g, '').trim() || name;

function updateFindLink() {
  $('savesFindWeb').href = 'https://www.google.com/search?' + q({ q: `"${$('savesFindName').value.trim()}" ${SV.target.system} save file 100%` });
}

/** Avancement annoncé par celui qui a publié la sauvegarde. */
const stageText = (item) => ({ full: t('{n} %', { n: item.percent }), percent: t('{n} %', { n: item.percent }), done: t('Jeu terminé'), unlocked: t('Contenu débloqué') })[item.stage];
const authorText = (item) => [item.author && item.author !== item.source ? t('par {author}', { author: item.author }) : null, item.date ? new Date(item.date).toLocaleDateString(LOCALE, { dateStyle: 'medium' }) : null].filter(Boolean).join(' · ');

/** Une ligne de résultat : ce que c'est, pour quel jeu, et d'où ça vient. Un clic sur le texte le montre en entier. */
function resultRow({ icon, title, details, origin, tags, action }) {
  const row = h('div', { class: 'save-row found' },
    h('span', { class: 'save-icon' }, icon),
    h('div', { class: 'save-text' },
      h('b', { title, onclick: () => row.classList.toggle('open') }, title),
      details ? h('span', { class: 'muted' }, details) : null,
      h('span', { class: 'muted' }, ...origin)),
    tags.length ? h('span', { class: 'save-tags' }, ...tags) : null,
    action);
  return row;
}

const stageTag = (item) => (item.stage ? h('span', { class: item.stage === 'percent' && item.percent < 80 ? 'plan-tag replace' : 'plan-tag' }, stageText(item)) : null);

function foundRow(item) {
  const by = authorText(item);
  const tags = [
    stageTag(item),
    item.fit === 'same' ? h('span', { class: 'plan-tag' }, t('même version')) : item.fit === 'region' ? h('span', { class: 'plan-tag' }, t('même région'))
      : item.fit === 'other' ? h('span', { class: 'plan-tag replace' }, t('autre région')) : null].filter(Boolean);
  return resultRow({
    icon: '💾', tags, title: item.note || item.game,
    details: [!item.note ? t('sans description') : item.note !== item.game ? item.game : null, regionText(item) || t('région inconnue'), item.files > 1 ? t('{n} fichiers', { n: item.files }) : null, fileSize(item.size)].filter(Boolean).join(' · '),
    origin: [h('a', { href: item.page, target: '_blank', rel: 'noopener', title: t('Voir la page d’origine') + '\n' + item.file }, item.source + ' ↗'), by ? ' · ' + by : ''],
    action: h('button', { class: 'primary small', type: 'button', onclick: () => takeSave(item) }, t('Choisir')),
  });
}

/** Sauvegardes d'un site qui refuse les téléchargements automatiques : à prendre dans le navigateur, puis à glisser ici. */
function linksBox(links, open) {
  const row = (item) => resultRow({
    icon: '🌐', title: item.title, tags: [stageTag(item)].filter(Boolean), details: item.note,
    origin: [[item.site, regionText(item), new Date(item.date).toLocaleDateString(LOCALE, { dateStyle: 'medium' })].filter(Boolean).join(' · ')],
    action: h('a', { class: 'ghost small button', href: item.page, target: '_blank', rel: 'noopener' }, t('Ouvrir la page') + ' ↗'),
  });
  return h('details', { class: 'save-links', open },
    h('summary', {}, links.length > 1 ? t('{n} sauvegardes à télécharger toi-même sur {site}', { n: links.length, site: links[0].site }) : t('Une sauvegarde à télécharger toi-même sur {site}', { site: links[0].site })),
    h('p', { class: 'muted' }, t('Ce site refuse les téléchargements automatiques. Ouvre la page, clique sur « Download », puis glisse le fichier ici : RetroScrap le convertit si besoin.')),
    ...links.slice(0, 40).map(row));
}

function renderFind(shown) {
  const { supported, results = [], links = [], names = [], down = [], left, none } = SV.found;
  const list = $('savesFindList');
  if (!supported) {
    list.replaceChildren(h('div', { class: 'save-empty' }, t('Aucune collection publique n’existe pour ce système. Cherche avec Google, puis glisse ici le fichier téléchargé.')));
    return;
  }
  if (none) {
    list.replaceChildren(h('div', { class: 'save-empty' }, h('b', {}, t('Ce jeu n’enregistre rien.')),
      t('D’après la ROM, sa cartouche n’a pas de mémoire de sauvegarde : il donne des mots de passe, ou se joue d’une traite. Il n’y a donc pas de sauvegarde à importer.')));
    return;
  }
  if (!results.length && !links.length && ['GitHub', 'Archive.org'].every((name) => down.includes(name))) {
    list.replaceChildren(h('div', { class: 'error-box' }, t('Les collections ne répondent pas : vérifie la connexion Internet de ce PC, puis relance la recherche.')));
    return;
  }
  const others = names.slice(1, 4).filter((n) => n.toLowerCase() !== names[0].toLowerCase());
  $('savesFindInfo').textContent = [
    results.length > 1 ? t('{n} sauvegardes trouvées, les plus adaptées à ton jeu en premier.', { n: results.length + (left || 0) }) : results.length ? t('Une sauvegarde trouvée.') : '',
    others.length ? colon(t('Aussi cherché sous'), others.join(', ')) + '.' : '',
    down.length ? '⚠ ' + t('Sans réponse pour le moment : {names}. Réessaie plus tard pour plus de résultats.', { names: down.join(', ') }) : '',
  ].filter(Boolean).join(' ');
  list.replaceChildren(links.length ? linksBox(links, !results.length) : '', ...(results.length ? results.slice(0, shown).map(foundRow) : links.length ? [] : [
    h('div', { class: 'save-empty' }, t('Rien trouvé pour ce nom. Essaie le titre anglais ou un nom plus court, ou cherche avec Google puis glisse ici le fichier téléchargé.'))]),
  results.length > shown ? h('button', { class: 'ghost', type: 'button', onclick: () => renderFind(shown + 60) }, t('Afficher la suite ({n})', { n: results.length - shown })) : '');
}

/** Prépare l'import d'une sauvegarde trouvée : même aperçu que pour un fichier du PC. */
async function takeSave(item, flip = false) {
  if (!SV.data?.canImport) { toast(t('Indique d’abord le dossier des sauvegardes de ce jeu.'), true); return; }
  const taken = await svRun(() => api('/api/saves/take', svJson({ id: item.id, flip })));
  if (!taken) return;
  discardStage();
  SV.stage = taken.stage;
  SV.taken = { item, flip, canFlip: taken.canFlip };
  renderPlan(taken.plan);
}

/* --- Choix du dossier de sauvegardes sur la console --- */

async function pickFolder(path) {
  SV.picking = path;
  svShow('pick');
  const parts = path ? path.split('/') : [];
  $('savesCrumbs').replaceChildren(h('button', { class: 'crumb', type: 'button', onclick: () => pickFolder('') }, '💾 ' + t('Carte')),
    ...parts.flatMap((part, i) => [h('span', { class: 'sep' }, '›'),
      h('button', { class: 'crumb', type: 'button', onclick: () => pickFolder(parts.slice(0, i + 1).join('/')) }, part)]));
  const box = $('savesFolders');
  box.replaceChildren(h('div', { class: 'loading' }, t('Chargement…')));
  try {
    const entries = await api('/api/files/list?' + q({ profile: SV.target.profile, path }));
    if (SV.picking !== path) return;
    const row = (e) => h('div', { class: 'frow' + (e.isDir ? '' : ' off'), onclick: e.isDir ? () => pickFolder(joinPath(path, e.name)) : null },
      h('span', { class: 'ficon' }, fileIcon(e)), h('span', { class: 'fname', title: e.name }, e.name),
      h('span', { class: 'fsize' }, e.isDir ? '' : fileSize(e.size)), h('span', { class: 'fdate' }, fileDate(e.modified)));
    box.replaceChildren(...(entries.length ? entries.map(row) : [h('div', { class: 'empty-folder muted' }, t('Dossier vide'))]));
  } catch (error) {
    if (SV.picking === path) box.replaceChildren(h('div', { class: 'error-box' }, error.message));
  }
}

async function setSaveFolder(path) {
  const done = await svRun(async () => { await api('/api/saves/folder', svJson({ path })); return true; });
  if (!done) return;
  svShow('main');
  await loadSaves();
}

/* --- Branchements --- */

{
  const dialog = $('savesDialog');
  $('gameSaves').addEventListener('click', openSaves);
  $('savesClose').addEventListener('click', () => dialog.close());
  dialog.addEventListener('cancel', (e) => { if (SV.busy) e.preventDefault(); });   // Échap pendant une écriture
  // L'événement arrive en différé : la fenêtre a pu être rouverte entre-temps pour un autre jeu.
  dialog.addEventListener('close', () => { if (!dialog.open) { discardStage(); SV.target = SV.turn = null; } });
  $('savesRefresh').addEventListener('click', loadSaves);
  $('savesExportAll').addEventListener('click', () => exportSaves(SV.data.items));
  $('savesElsewhere').addEventListener('click', () => pickFolder(SV.data.custom ?? SV.data.start));
  $('savesForget').addEventListener('click', () => setSaveFolder(null));
  $('savesPickBack').addEventListener('click', () => svShow('main'));
  $('savesPickOk').addEventListener('click', () => setSaveFolder(SV.picking));
  $('savesPlanBack').addEventListener('click', () => { svShow(SV.taken ? 'find' : 'main'); discardStage(); });
  $('savesFindOpen').addEventListener('click', openFind);
  $('savesFindBack').addEventListener('click', () => svShow('main'));
  $('savesFindName').addEventListener('input', updateFindLink);
  $('savesFindForm').addEventListener('submit', (e) => { e.preventDefault(); runFind($('savesFindName').value.trim()); });
  $('savesConfirm').addEventListener('click', confirmImport);
  for (const id of ['savesFile', 'savesDir']) {
    $(id).addEventListener('change', (e) => {
      const files = [...e.target.files].map((file) => ({ rel: file.webkitRelativePath || file.name, file }));
      e.target.value = '';
      stageSaves(files);
    });
  }

  const hasFiles = (e) => [...(e.dataTransfer?.types ?? [])].includes('Files');
  const ready = () => !SV.busy && !($('savesMain').hidden && $('savesFind').hidden) && SV.data?.canImport;
  let depth = 0;
  dialog.addEventListener('dragenter', (e) => { if (hasFiles(e) && ready()) { depth++; dialog.classList.add('dropping'); } });
  dialog.addEventListener('dragleave', () => { if (--depth <= 0) { depth = 0; dialog.classList.remove('dropping'); } });
  dialog.addEventListener('dragover', (e) => { if (hasFiles(e)) { e.preventDefault(); e.dataTransfer.dropEffect = ready() ? 'copy' : 'none'; } });
  dialog.addEventListener('drop', async (e) => {
    if (!hasFiles(e)) return;
    e.preventDefault();
    depth = 0;
    dialog.classList.remove('dropping');
    if (!ready()) return;
    const entries = [...e.dataTransfer.items].map((item) => item.webkitGetAsEntry?.()).filter(Boolean);
    const files = entries.length ? [] : [...e.dataTransfer.files].map((file) => ({ rel: file.name, file }));
    try { for (const entry of entries) await collectEntry(entry, '', files); } catch (error) { toast(error.message, true); return; }
    stageSaves(files);
  });
}
