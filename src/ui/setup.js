/* --- Ajout guidé d'une console (voir ConsoleSetup.cs) ---
   Recherche sur le réseau → la console choisie est reconnue toute seule → il ne reste qu'à lui donner un nom. */

const AD = { run: 0, sshHelp: null };

/** Comment ouvrir l'accès à la console, et ce qu'il faut savoir du mot de passe, d'après la documentation de chaque système. */
const sshHelp = () => [
  ['knulli', 'Knulli', t('Réglages système → Services → SSH. Utilisateur root, mot de passe linux.')],
  ['batocera', 'Batocera', t('SSH est déjà activé. Utilisateur root, mot de passe linux.')],
  ['rocknix', 'ROCKNIX', t('Réglages réseau → activer SSH. Utilisateur root, mot de passe rocknix (affiché dans les réglages système).')],
  ['amberelec', 'AmberELEC', t('SSH est déjà activé. Utilisateur root, mot de passe amberelec (ou 351elec sur les anciennes versions).')],
  ['darkos', 'ArkOS / dArkOS', t('Options → Enable Remote Services. Utilisateur ark, mot de passe ark.')],
  ['android', 'Android', t('Installe une application « serveur FTP » (WiFi FTP Server, par exemple), démarre-la et laisse-la ouverte. L’identifiant et le mot de passe sont affichés dedans.')],
];

// Mêmes ports que NetworkScan.cs : sert seulement à garder une console éteinte, qu'on ne peut pas interroger.
const FTP_PORTS = [2221, 2121, 3721, 2211, 12345, 21];
/** « AYN-Thor » → « AYN Thor » : nom annoncé sur le réseau, proposé comme nom de la console. */
const niceName = (name) => (name ?? '').replace(/[-_]+/g, ' ').trim();

const helpBox = (open = false) => h('details', { class: 'advanced', open },
  h('summary', {}, t('Comment rendre ma console visible ?')),
  h('dl', { class: 'ssh-help' }, ...sshHelp().flatMap(([, name, text]) => [h('dt', {}, name), h('dd', {}, text)])));

const addStep = (...children) => $('addStep').replaceChildren(...children.filter(Boolean));
const stepButton = (label, onclick, cls = 'ghost') => h('button', { type: 'button', class: cls, onclick }, label);
/** Une réponse qui arrive après un retour en arrière ou la fermeture des Paramètres est ignorée. */
const newRun = () => { const run = ++AD.run; return () => run === AD.run; };

function startAdding() {
  for (const id of ['mName', 'mHost', 'mUser', 'mPassword', 'mKey', 'mPort', 'mRoot']) $(id).value = '';
  $('addManual').open = false;
  $('mForce').hidden = true;
  showStart();
}

function stopAdding() { AD.run++; }

function showStart() {
  AD.run++;
  if (onAndroid()) {
    addStep(
      stepButton('🎮 ' + t('Gérer les jeux de cet appareil'), chooseDevice, 'primary big-action'),
      h('p', { class: 'muted' }, t('RetroScrap peut aussi gérer une autre console, en Wi-Fi :')),
      h('div', { class: 'row' }, stepButton('📡 ' + t('Détecter automatiquement la console sur le réseau'), searchConsoles)));
    return;
  }
  addStep(
    h('p', { class: 'muted' }, t('Allume la console et active son Wi-Fi : RetroScrap la trouve et remplit tout le reste.')),
    stepButton('📡 ' + t('Détecter automatiquement la console sur le réseau'), searchConsoles, 'primary big-action'),
    h('div', { class: 'row' }, stepButton('💾 ' + t('La carte SD est branchée au PC'), chooseCard, 'ghost small')));
}

const waiting = (text) => h('div', { class: 'loading' }, text);

async function searchConsoles() {
  const current = newRun();
  addStep(waiting(t('Recherche sur le réseau… (quelques secondes)')), h('div', { class: 'row' }, stepButton(t('Annuler'), showStart, 'ghost small')));
  let found;
  try { found = await api('/api/scan', {}); } catch (error) {
    if (!current()) return;
    addStep(h('div', { class: 'notice' }, error.message), h('div', { class: 'row' }, stepButton(t('Chercher à nouveau'), searchConsoles, 'primary')), helpBox());
    return;
  }
  if (!current()) return;
  const fresh = found.filter((f) => !f.profileId);
  const consoles = fresh.filter((f) => f.console);
  // Une seule nouvelle console, reconnue à son nom : inutile de demander laquelle.
  if (consoles.length === 1) { identify(consoles[0], found); return; }
  showFound(found);
}

function showFound(found) {
  AD.run++;
  const fresh = found.filter((f) => !f.profileId);
  const saved = found.filter((f) => f.profileId);
  const again = h('div', { class: 'row' }, stepButton('📡 ' + t('Chercher à nouveau'), searchConsoles, fresh.length ? 'ghost' : 'primary'));
  const item = (f, action) => h('button', { type: 'button', class: 'pitem shaped', onclick: action },
    shapeIcon(f.profileId ? shapeOf(S.state.profiles.find((p) => p.id === f.profileId)) : guessFor(f.name)),
    h('b', {}, f.profileName ?? (f.name || t('Appareil sans nom'))),
    h('span', {}, [f.host + (f.port === 22 ? '' : ':' + f.port), f.mode === 'ftp' ? 'FTP' : '', f.os ? osName(f.os) : '',
      f.moved ? t('nouvelle adresse de cette console') : f.profileId ? t('déjà enregistrée') : ''].filter(Boolean).join(' · ')));
  addStep(
    fresh.length
      ? h('p', {}, t('Clique sur ta console :'))
      : h('div', { class: 'notice' }, t('Aucune nouvelle console trouvée. Vérifie bien que la console est allumée, qu’elle est connectée au même réseau que ce PC, et que SSH est activé (ou, sur Android, que son application FTP est ouverte).')),
    fresh.length || saved.length ? h('div', { class: 'scan-list' },
      ...fresh.map((f) => item(f, () => identify(f, found))),
      ...saved.map((f) => item(f, () => openSaved(f)))) : null,
    again,
    helpBox(!fresh.length));
}

/** La même console, retrouvée peut-être à une autre adresse. */
const savedAt = (found, id) => {
  const p = S.state.profiles.find((x) => x.id === id);
  return { ...found, profileId: id, moved: p?.host !== found.host || p?.port !== found.port };
};

/** Console déjà enregistrée : on ouvre sa fiche, avec sa nouvelle adresse si elle en a changé. */
function openSaved(found) {
  withFeedback(async () => {
    fillProfile(S.state.profiles.find((p) => p.id === found.profileId));
    if (!found.moved) return t('Cette console est déjà enregistrée.');
    $('pHost').value = found.host;
    $('pPort').value = found.port;
    await saveAll();
    return t('Nouvelle adresse enregistrée : {ip}.', { ip: found.host });
  });
}

/** Se connecte à la console choisie ; sans mot de passe donné, le serveur essaie ceux d'origine. */
async function identify(found, list, login = {}) {
  const current = newRun();
  addStep(waiting(t('Connexion à {name}…', { name: found.name || found.host })), h('div', { class: 'row' }, stepButton(t('Annuler'), showStart, 'ghost small')));
  try {
    const draft = await api('/api/setup/identify', { json: { host: found.host, port: found.port, os: found.os, ...login } });
    if (!current()) return;
    if (draft.existing) { openSaved(savedAt(found, draft.existing)); return; }
    draft.name ||= niceName(found.name);
    askName(draft, () => (list ? showFound(list) : showStart()));
  } catch (error) {
    if (!current()) return;
    if (error.code === 'login') { askLogin(found, list, error.message, login); return; }
    addStep(h('div', { class: 'notice' }, error.message),
      h('div', { class: 'row' }, stepButton(t('Réessayer'), () => identify(found, list, login), 'primary'), stepButton(t('Retour'), () => (list ? showFound(list) : showStart()))));
  }
}

function askLogin(found, list, message, login) {
  const ftp = found.mode === 'ftp';
  const help = sshHelp().find(([os]) => os === found.os);
  const user = h('input', { value: login.user ?? osPreset(found.os)?.user ?? '', placeholder: ftp ? t('Affiché dans l’application FTP') : t('root (ou ark sur ArkOS)'), autocomplete: 'off' });
  const password = h('input', { type: 'password', placeholder: ftp ? t('Affiché dans l’application FTP') : found.os === 'rocknix' ? t('Affiché dans les réglages système') : t('Ex. : linux sur Knulli'), autocomplete: 'off' });
  const go = () => identify(found, list, { user: user.value, password: password.value });
  for (const field of [user, password]) field.addEventListener('keydown', (e) => { if (e.key === 'Enter') { e.preventDefault(); go(); } });
  addStep(
    h('p', {}, h('b', {}, found.name || found.host), found.name ? h('span', { class: 'muted' }, ' · ' + found.host) : ''),
    h('div', { class: 'notice' }, message),
    help ? h('p', { class: 'muted' }, colon(help[1], help[2])) : null,
    h('div', { class: 'form-grid' }, h('label', {}, t('Utilisateur'), user), h('label', {}, t('Mot de passe'), password)),
    h('div', { class: 'row' }, stepButton(t('Continuer'), go, 'primary'), stepButton(t('Retour'), () => (list ? showFound(list) : showStart()))),
    help ? null : helpBox());
  (ftp && !user.value ? user : password).focus();   // en SSH, utilisateur laissé vide : root puis ark sont essayés
}

/** Dernière étape : tout est rempli, il ne manque que le nom. */
function askName(draft, back) {
  AD.run++;
  const name = h('input', { value: draft.name, placeholder: t('Ex. : RG35XX Plus') });
  const shape = shapePicker('', () => guessFor(name.value, draft.model));
  name.addEventListener('input', shape.refresh);
  // Android : les jeux peuvent être dans la mémoire interne et sur la carte SD.
  const root = draft.roots?.length > 1 ? h('select', {}, ...draft.roots.map((path) => h('option', { value: path }, path)))
    : draft.root ? null : h('input', { placeholder: t('Ex. : {example}', { example: draft.mode === 'ftp' ? '/ROMs' : '/roms' }) });
  const key = draft.hasKey ? null : h('input', { type: 'checkbox' });
  const add = h('button', { type: 'button', class: 'primary' }, t('Ajouter cette console'));
  const go = () => withFeedback(async () => {
    add.disabled = true;
    try { return finishAdding(await api('/api/setup/add', { json: { id: draft.id, name: name.value, root: root?.value, installKey: !!key?.checked, shape: shape.value() } })); }
    finally { add.disabled = false; }
  });
  add.addEventListener('click', go);
  name.addEventListener('keydown', (e) => { if (e.key === 'Enter') { e.preventDefault(); go(); } });
  addStep(
    h('div', { class: 'found-box' },
      h('b', {}, '✅ ' + t('Console trouvée')),
      h('span', { class: 'muted' }, [draft.osName ?? t('Système non reconnu'), draft.host, t('utilisateur {user}', { user: draft.user }), draft.root ? t('jeux dans {path}', { path: draft.root }) : ''].filter(Boolean).join(' · '))),
    h('label', { class: 'big' }, t('Donne-lui un nom'), name),
    h('div', { class: 'field' }, h('span', {}, t('Forme de la console')), shape.node),
    root ? h('label', {}, t('Dossier des ROMs sur la console'), root) : null,
    key ? h('label', { class: 'check' }, key, ' ' + t('Installer une clé SSH sur la console (facultatif : le mot de passe est déjà enregistré)')) : null,
    h('div', { class: 'row' }, add, stepButton(t('Retour'), back)));
  if (!onAndroid()) { name.focus(); name.select(); }   // le nom est déjà proposé : pas de clavier tactile pour rien
}

/** Console enregistrée : on ferme les Paramètres et on l'ouvre. */
function finishAdding({ id, state, note }) {
  S.state = state;
  editing = id;
  S.profileId = id;
  renderProfiles();
  consolesChanged = true;
  $('settings').close();
  if (note) throw new Error(t('Console ajoutée, mais sans clé SSH.') + ' ' + note);
  return t('Console ajoutée.');
}

/* --- L'appareil lui-même (application Android) --- */

const onAndroid = () => S.state?.platform === 'android';

async function chooseDevice() {
  const current = newRun();
  addStep(waiting(t('Recherche des jeux sur cet appareil…')));
  try {
    const device = await api('/api/device');
    if (!current()) return;
    if (device.allowed) { askFolder(device.roots, { name: device.name, os: 'android', example: '/storage/1A2B-3C4D/ROMs' }); return; }
  } catch (error) {
    if (current()) addStep(h('div', { class: 'notice' }, error.message), h('div', { class: 'row' }, stepButton(t('Réessayer'), chooseDevice, 'primary'), stepButton(t('Retour'), showStart)));
    return;
  }
  // L'autorisation se donne dans les réglages d'Android : au retour dans l'application, on continue tout seul.
  const back = () => {
    if (current() && document.hidden) return;   // départ vers les réglages
    document.removeEventListener('visibilitychange', back);
    if (current()) chooseDevice();
  };
  document.addEventListener('visibilitychange', back);
  addStep(
    h('p', {}, t('Pour lire tes jeux et y ajouter des images, RetroScrap a besoin de l’accès aux fichiers. Android va ouvrir la bonne page : active l’autorisation, puis reviens ici.')),
    h('div', { class: 'row' }, stepButton(t('Autoriser l’accès aux fichiers'), () => api('/api/device/allow', { method: 'POST' }), 'primary'), stepButton(t('Retour'), showStart)));
}

/* --- Carte SD dans le PC --- */

async function chooseCard() {
  const current = newRun();
  addStep(waiting(t('Chargement…')));
  const drives = await api('/api/drives').catch(() => []);
  if (current()) askFolder(drives, { name: '', os: 'auto', example: 'E:\\roms' });
}

/** Dossier de jeux et nom de la console : les deux seules choses à savoir quand les fichiers sont ici. */
function askFolder(drives, from) {
  const path = h('input', { value: drives[0] ?? '', placeholder: t('Ex. : {example}', { example: from.example }) });
  const name = h('input', { value: from.name, placeholder: t('Ex. : RG35XX Plus') });
  const shape = shapePicker('', () => guessFor(name.value));
  name.addEventListener('input', shape.refresh);
  const go = () => withFeedback(async () => {
    if (!path.value.trim()) throw new Error(t('Indique le dossier des ROMs sur la carte SD.'));
    return finishAdding(await addProfile({ name: name.value.trim() || t('Carte SD'), os: from.os, mode: 'local', localRoot: path.value, shape: shape.value() }));
  });
  for (const field of [path, name]) field.addEventListener('keydown', (e) => { if (e.key === 'Enter') { e.preventDefault(); go(); } });
  addStep(
    drives.length > 1 ? h('p', {}, t('Plusieurs dossiers de jeux trouvés : choisis celui de la carte.')) : null,
    drives.length > 1 ? h('div', { class: 'scan-list' }, ...drives.map((d) => h('button', { type: 'button', class: 'pitem', onclick: () => { path.value = d; name.focus(); } }, h('b', {}, d)))) : null,
    drives.length ? null : h('div', { class: 'notice' }, t('Aucune carte avec un dossier de jeux trouvée. Branche la carte, ou indique son dossier.')),
    h('label', {}, onAndroid() ? t('Dossier des ROMs') : t('Dossier des ROMs sur la carte SD'), path),
    h('label', { class: 'big' }, t('Donne-lui un nom'), name),
    h('div', { class: 'field' }, h('span', {}, t('Forme de la console')), shape.node),
    h('div', { class: 'row' }, stepButton(t('Ajouter cette console'), go, 'primary'), stepButton(t('Retour'), showStart)));
  if (!onAndroid()) name.focus();   // le clavier tactile cacherait la moitié de l'écran
}

/** Enregistre directement une fiche (carte SD, ou console impossible à joindre pour l'instant). */
async function addProfile(fields) {
  const before = new Set(S.state.profiles.map((p) => p.id));
  const state = await api('/api/profiles', {
    json: { id: null, name: 'Console', os: 'auto', mode: 'ssh', host: '', port: 22, user: '', password: null, sshRoot: '', localRoot: '', reloadCommand: '', keyFile: '', ...fields },
  });
  return { state, id: state.profiles.find((p) => !before.has(p.id)).id };
}

/* --- Saisie manuelle --- */

const manualFields = () => ({
  host: $('mHost').value.trim(), port: Number($('mPort').value) || 0, user: $('mUser').value.trim(),
  password: $('mPassword').value, keyFile: $('mKey').value.trim(), root: $('mRoot').value.trim(),
});

async function addManually() {
  const fields = manualFields();
  if (!fields.host) throw new Error(t('Indique l’adresse IP de la console.'));
  $('mAdd').disabled = true;
  $('mAdd').textContent = t('Connexion…');
  $('mForce').hidden = true;
  try {
    const draft = await api('/api/setup/identify', { json: fields });
    if (draft.existing) { openSaved(savedAt({ ...fields, port: draft.port }, draft.existing)); return ''; }
    if (!draft.root || (draft.roots?.length > 1 && !fields.root)) {
      askName({ ...draft, name: $('mName').value }, showStart);
      return draft.root ? t('Plusieurs dossiers de jeux trouvés : choisis le bon.') : t('Système non reconnu : indique le dossier des jeux.');
    }
    return finishAdding(await api('/api/setup/add', { json: { id: draft.id, name: $('mName').value || draft.name, installKey: false } }));
  } catch (error) {
    // Console éteinte ou identifiants à retrouver : on peut quand même garder la saisie.
    $('mForce').hidden = !['login', 'unreachable'].includes(error.code);
    throw error;
  } finally {
    $('mAdd').disabled = false;
    $('mAdd').textContent = t('Ajouter cette console');
  }
}

$('mAdd').addEventListener('click', () => withFeedback(addManually));
$('mForce').addEventListener('click', () => withFeedback(async () => {
  const { root, password, ...fields } = manualFields();
  const mode = FTP_PORTS.includes(fields.port) ? 'ftp' : 'ssh';
  return finishAdding(await addProfile({ ...fields, mode, user: fields.user || (mode === 'ftp' ? '' : 'root'), password: password || null, sshRoot: root, name: $('mName').value.trim() || 'Console' }));
}));
for (const id of ['mName', 'mHost', 'mUser', 'mPassword']) {
  $(id).addEventListener('keydown', (e) => { if (e.key === 'Enter') { e.preventDefault(); $('mAdd').click(); } });
}
