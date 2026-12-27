'use strict';
// Analyse des erreurs : pourquoi un jeu plante ou ne se lance pas (journaux de la console, fichiers de jeux).
const DG = { target: null, data: null, turn: null };

const DIAG_ICON = { bad: '⛔', maybe: '⚠️', info: 'ℹ️', ok: '✅' };
const diagDate = (date) => new Date(date).toLocaleString(LOCALE, { dateStyle: 'medium', timeStyle: 'short' });

/** Ouvre la fenêtre sans rien lire : c'est l'utilisateur qui lance l'analyse. @param game Sans jeu : toute la console. */
function openDiag(game = null) {
  if (!S.profileId) return;
  DG.target = game ? { profile: S.profileId, system: S.system.id, game: game.path, name: game.name } : { profile: S.profileId };
  DG.turn = DG.data = null;
  $('diagOf').textContent = '— ' + (game?.name ?? profile().name);
  $('diagInfo').textContent = '';
  $('diagAll').hidden = $('diagAgain').hidden = $('diagCopy').hidden = true;
  $('diagList').replaceChildren(h('div', { class: 'save-empty' },
    h('b', {}, game ? t('Chercher pourquoi ce jeu plante') : t('Chercher les jeux qui plantent')),
    h('p', {}, game ? t('RetroScrap lit le journal de ce jeu et vérifie son fichier.') : t('RetroScrap lit les journaux de la console et vérifie ses images de disque.')),
    h('button', { class: 'primary diag-start', type: 'button', onclick: runDiag }, t('Lancer l’analyse'))));
  if (!$('diagDialog').open) $('diagDialog').showModal();
}

async function runDiag() {
  const { name, ...target } = DG.target;
  const turn = DG.turn = {};
  DG.data = null;
  $('diagOf').textContent = '— ' + (name ?? profile().name);
  $('diagInfo').textContent = '';
  $('diagAll').hidden = !name;
  $('diagAgain').hidden = $('diagCopy').hidden = false;
  $('diagCopy').disabled = $('diagAgain').disabled = true;
  $('diagList').replaceChildren(h('div', { class: 'loading' }, name ? t('Lecture du journal et du fichier du jeu…') : t('Lecture des journaux de la console…')));
  try {
    const data = await api('/api/diag?' + q(target));
    if (DG.turn !== turn) return;
    DG.data = data;
    renderDiag();
    $('diagCopy').disabled = false;
  } catch (error) {
    if (DG.turn === turn) $('diagList').replaceChildren(h('div', { class: 'error-box' }, error.message));
  } finally {
    if (DG.turn === turn) $('diagAgain').disabled = false;
  }
}

const diagProblems = () => DG.data.findings.filter((f) => f.level === 'bad' || f.level === 'maybe');

function renderDiag() {
  const { findings, last, ports, files, import: imported } = DG.data;
  const single = DG.target.name !== undefined;
  const problems = diagProblems();
  const parts = [];
  if (!single) {
    parts.push(problems.length > 1 ? t('{n} problèmes trouvés.', { n: problems.length }) : problems.length ? t('Un problème trouvé.') : t('Aucun plantage trouvé.'));
    parts.push(t('Vérifié : {ports} journaux de ports et {files} images de disque.', { ports, files }));
  }
  if (last) parts.push(t('Dernier jeu lancé : {name}, {date}.', { name: last.name, date: diagDate(last.date) }));
  $('diagInfo').textContent = parts.join(' ');

  const list = $('diagList');
  if (single) {
    const logged = findings.some((f) => f.lines.length);
    const rows = findings.map((f) => diagRow(f, true));
    if (!logged) {
      rows.push(h('div', { class: 'save-empty' }, h('b', {}, problems.length || !files ? t('Aucun journal pour ce jeu.') : t('Son fichier semble bon, et il n’y a aucun journal pour ce jeu.')),
        t('Lance-le sur la console, laisse-le planter, puis clique sur « Relancer l’analyse ».')));
    }
    if (imported && !problems.some((f) => f.source === 'file')) rows.push(importHint(imported));
    list.replaceChildren(...rows);
    return;
  }

  const calm = (level, title) => {
    const group = findings.filter((f) => f.level === level);
    return group.length ? h('details', { class: 'save-links' }, h('summary', {}, title + ' (' + group.length + ')'), ...group.map((f) => diagRow(f))) : null;
  };
  list.replaceChildren(...[
    ...(problems.length ? problems.map((f) => diagRow(f)) : [h('div', { class: 'save-empty' }, h('b', {}, '✅ ' + t('Aucun plantage trouvé.')), t('Si un jeu ne se lance pas, essaie-le sur la console, puis relance l’analyse.'))]),
    calm('info', t('Sans gravité')), calm('ok', t('Rien d’anormal'))].filter(Boolean));
}

function diagRow(f, single = false) {
  const system = S.systems.find((s) => s.id === f.system);
  const log = f.lines.length ? h('pre', { class: 'diag-log', hidden: !(single && f.level !== 'ok') }, f.lines.join('\n')) : null;
  const toggle = log ? h('button', { class: 'ghost small', type: 'button', onclick: () => { log.hidden = !log.hidden; label(); } }) : null;
  const label = () => { toggle.textContent = log.hidden ? t('Voir le journal') : t('Masquer le journal'); };
  if (toggle) label();
  const canOpen = !single && system && f.game;
  return h('div', { class: 'diag-row ' + f.level },
    h('span', { class: 'diag-icon', title: f.key }, DIAG_ICON[f.level]),
    h('div', { class: 'diag-body' },
      h('div', { class: 'diag-title' }, h('b', {}, single ? f.title : f.name), single ? null : h('span', { class: 'plan-tag' + (f.level === 'ok' ? '' : ' replace') }, f.title)),
      h('p', {}, f.text),
      f.advice ? h('p', { class: 'diag-advice' }, '👉 ' + f.advice) : null,
      h('p', { class: 'muted' }, [SYSTEM_NAMES[f.system.toLowerCase()] ?? f.system, f.date ? diagDate(f.date) : null, f.source === 'launch' ? t('journal du dernier lancement') : f.file].filter(Boolean).join(' · ')),
      log),
    h('div', { class: 'diag-actions' },
      canOpen ? h('button', { class: 'ghost small', type: 'button', onclick: () => showDiagGame(system, f.game) }, t('Ouvrir le jeu')) : null, toggle));
}

function importHint(date) {
  return h('div', { class: 'diag-row' }, h('span', { class: 'diag-icon' }, '💾'),
    h('div', { class: 'diag-body' }, h('div', { class: 'diag-title' }, h('b', {}, t('Une sauvegarde a été importée pour ce jeu le {date}.', { date: diagDate(date) }))),
      h('p', {}, t('S’il plante depuis, remets l’ancienne : elle est gardée sur ce PC.'))),
    h('div', { class: 'diag-actions' }, h('button', { class: 'ghost small', type: 'button', onclick: () => { $('diagDialog').close(); openSaves(); } }, t('Voir les sauvegardes'))));
}

async function showDiagGame(system, path) {
  $('diagDialog').close();
  try {
    if (S.system?.id !== system.id) await selectSystem(system);
    const game = S.games.find((g) => g.path === path);
    if (game) selectGame(game); else toast(t('Ce jeu n’est pas dans la liste : il est peut-être masqué.'), true);
  } catch (error) { toast(error.message, true); }
}

/** Texte à coller sur un forum. Les extraits arrivent déjà sans adresse ni mot de passe. */
function diagReport() {
  const problems = diagProblems();
  const shown = problems.length ? problems : DG.data.findings.slice(0, DG.target.name === undefined ? 0 : 3);
  return ['RetroScrap ' + DG.data.version + ' · ' + DG.data.os,
    ...(shown.length ? shown.map((f) => ['', '## ' + f.name + ' (' + f.system + ')', f.title + '. ' + f.text, ...(f.advice ? [f.advice] : []), ...(f.lines.length ? ['```', ...f.lines, '```'] : [])].join('\n'))
      : ['', t('Aucun plantage trouvé.')])].join('\n');
}

$('openDiag').addEventListener('click', () => openDiag());
$('gameDiag').addEventListener('click', () => { if (S.game) openDiag(S.game); });
$('diagClose').addEventListener('click', () => $('diagDialog').close());
$('diagAgain').addEventListener('click', runDiag);
$('diagAll').addEventListener('click', () => { DG.target = { profile: S.profileId }; runDiag(); });
$('diagDialog').addEventListener('close', () => { DG.turn = null; });
$('diagCopy').addEventListener('click', async () => {
  try { await navigator.clipboard.writeText(diagReport()); toast(t('Rapport copié.')); }
  catch { toast(t('La copie a été refusée par Windows.'), true); }
});
