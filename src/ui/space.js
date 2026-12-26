'use strict';
// Place restante sur la carte des jeux et batterie de la console, toujours visibles dans la barre du haut.
const SPACE = { profile: null, at: 0, timer: null, turn: null, missed: 0 };

/** « 36 Go », « 9,4 Go », « 850 Mo » : la précision compte seulement quand il reste peu de place (ou pour comparer deux tailles : exact). */
function roomText(bytes, exact = false) {
  const [value, unit] = bytes >= 1 << 30 ? [bytes / (1 << 30), t('Go')] : [bytes / (1 << 20), t('Mo')];
  const digits = (value < 10 || exact) && unit === t('Go') ? 1 : 0;
  return `${value.toLocaleString(LOCALE, { minimumFractionDigits: digits, maximumFractionDigits: digits })} ${unit}`;
}

/** Autre console choisie : l'ancienne jauge ne doit pas rester. */
function clearSpace() {
  clearTimeout(SPACE.timer);
  Object.assign(SPACE, { profile: null, at: 0, timer: null, turn: null, missed: 0 });
  $('space').hidden = $('battery').hidden = true;
}

/** Une console qui ne répond pas garde sa dernière place connue, qui ne bouge pas toute seule ; sa batterie, elle, se vide : elle disparaît. */
async function loadSpace() {
  clearTimeout(SPACE.timer);
  SPACE.timer = null;
  const wanted = S.profileId;
  if (!wanted) return;
  const turn = SPACE.turn = {};
  SPACE.at = Date.now();
  const room = await api('/api/storage?' + q({ profile: wanted })).catch(() => null);
  if (SPACE.turn !== turn || S.profileId !== wanted) return;
  if (!room) {
    if (++SPACE.missed >= MISSES) $('battery').hidden = true;
    return;
  }
  SPACE.profile = wanted;
  SPACE.missed = 0;
  if (room.total) showSpace(room);
  showBattery(room.battery);
}

function showSpace({ free, total }) {
  const used = Math.min(100, Math.max(0, ((total - free) / total) * 100));
  // Orange sous 10 % (8 Go au plus : sur une grande carte, 10 % laissent encore de quoi faire) ; rouge sous 3 % (1 Go au plus).
  const level = free < Math.min(total * 0.03, 1 << 30) ? 'full' : free < Math.max(Math.min(total * 0.1, 8 * (1 << 30)), 1 << 29) ? 'low' : '';
  const box = $('space');
  box.className = 'space ' + level;
  box.title = (level === 'full' ? t('Carte presque pleine.') + ' ' : '')
    + t('Carte des jeux : {used} utilisés sur {total} ({percent} %)', { used: roomText(total - free), total: roomText(total), percent: Math.round(used) });
  box.setAttribute('aria-valuenow', Math.round(used));
  box.setAttribute('aria-valuetext', box.title);
  $('spaceText').replaceChildren(h('b', {}, t('{free} libres', { free: roomText(free) })), h('span', { class: 'of' }, ' / ' + roomText(total)));
  $('spaceBar').style.width = used + '%';
  box.hidden = false;
}

/** Absente quand la carte SD est lue sur le PC, ou si la console n'annonce pas de batterie. */
function showBattery(battery) {
  const box = $('battery');
  box.hidden = !battery;
  if (!battery) return;
  const { level, charging } = battery;
  box.className = 'battery ' + (charging ? 'charging' : level <= 10 ? 'empty' : level <= 20 ? 'low' : '');
  box.title = charging ? t('Batterie de la console : {level} %, en charge', { level }) : t('Batterie de la console : {level} %', { level });
  box.setAttribute('aria-label', box.title);
  $('batteryText').textContent = t('{level} %', { level });
  $('batteryBar').setAttribute('width', Math.max(1.5, 17.2 * level / 100));
}

/** Après une copie, une suppression… Plusieurs changements de suite ne donnent qu'une lecture. */
function spaceChanged() {
  if (!SPACE.timer) SPACE.timer = setTimeout(loadSpace, Math.max(600, SPACE.at + 4000 - Date.now()));
}

/**
 * Vrai si tous ces fichiers tiennent sur la carte ; sinon, le dit avant d'avoir rien copié.
 * Un fichier remplacé n'est effacé qu'une fois le nouveau arrivé en entier : il faut un moment la place des deux.
 */
function roomFor(files, free, replacedSize) {
  if (free === null || free === undefined) return true;
  let used = 0;
  let need = 0;
  for (const f of files) {
    need = Math.max(need, used + f.file.size);
    used += f.file.size - (replacedSize(f) ?? 0);
  }
  if (need <= free) return true;
  // Jamais « Il manque : 0 Mo ».
  const missing = Math.max(need - free, 1 << 20);
  alert(t('Pas assez de place sur la carte : rien n’a été copié.') + '\n\n'
    + [[t('Place nécessaire'), need], [t('Place libre'), free], [t('Il manque'), missing]].map(([label, bytes]) => colon(label, roomText(bytes, true))).join('\n')
    + '\n\n' + t('Supprime des jeux dont tu ne te sers plus, ou envoie moins de fichiers à la fois.'));
  loadSpace();
  return false;
}

// Actions qui écrivent ou effacent sur la console.
const SPACE_ACTIONS = /^\/api\/(?:apply|delete|rename|files\/(?:text|delete)|saves\/(?:import|restore|delete)|transfers\/discard)(?:\?|$)/;

// De retour dans RetroScrap : la console a pu changer entre-temps.
window.addEventListener('focus', () => { if (SPACE.profile && Date.now() - SPACE.at > 30_000) loadSpace(); });
// La batterie descend toute seule. Une console éteinte n'est plus relancée : le retour dans la fenêtre ou une action réessaiera.
const MISSES = 3;
setInterval(() => { if (SPACE.profile && !document.hidden && SPACE.missed < MISSES && Date.now() - SPACE.at > 30_000) loadSpace(); }, 60_000);
