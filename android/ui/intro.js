'use strict';
// Introduction du premier lancement : un réglage par page, le mode d'emploi à la fin. Revue à volonté depuis Paramètres → Apparence.
// Les réglages sont ceux des Paramètres, empruntés le temps de l'introduction (voir borrow) : rien n'existe en double.

const INTRO = { steps: [], at: 0, borrowed: [], added: null, pad: false };
const introKey = 'intro';   // page atteinte, puis « done » : changer de langue ou échanger les écrans recharge l'interface
const introSaved = () => { try { return localStorage.getItem(introKey); } catch { return 'done'; } };
const introSave = (value) => { try { localStorage.setItem(introKey, value); } catch { /* stockage indisponible */ } };

const introBox = h('dialog', { id: 'intro', oncancel: (e) => { e.preventDefault(); introBack(); } });
document.body.append(introBox);
const introOpen = () => introBox.open;

/** Déplace un élément des Paramètres dans l'introduction ; il y retourne au changement de page. */
function borrow(node) {
  const place = document.createComment('');
  node.before(place);
  INTRO.borrowed.push([node, place]);
  return node;
}
const giveBack = () => { for (const [node, place] of INTRO.borrowed.splice(0)) place.replaceWith(node); };

const introButton = (label, onclick, cls = 'primary') => h('button', { type: 'button', class: cls, onclick }, label);
const introNext = () => introShow(INTRO.at + 1);
const introTip = (name, title, text) => h('li', {}, icon(name), h('div', {}, h('b', {}, title), h('p', {}, text)));

const INTRO_STEPS = {
  hello: () => {
    const languages = h('select', { 'aria-label': t('Langue'), onchange: (e) => { $('langSelect').value = e.target.value; $('langSelect').dispatchEvent(new Event('change')); } },
      ...[...$('langSelect').options].map((o) => h('option', { value: o.value, selected: o.selected }, o.textContent)));
    return [h('img', { class: 'intro-logo', src: '/logo.png', alt: 'RetroScrap' }), t('Bienvenue !'), t('Images, vidéos, sauvegardes et fichiers de tes jeux, au même endroit.'),
      [languages], [introButton(t('Commencer'), introNext)]];
  },
  screens: () => [introShape(), t('Tes deux écrans'), t('Cette page doit être sur l’écran du bas, celui que tu touches. Celui du haut montrera le jeu en grand.'), [],
    [introButton('⇅ ' + t('Échanger les deux écrans'), () => api('/api/device/swap', { method: 'POST' }), 'ghost'), introButton(t('C’est le bon écran'), introNext)]],
  look: () => {
    renderLook();
    return [null, t('À ton goût'), '', [borrow($('themeChoices')), borrow($('accentChoices'))], [introButton(t('Continuer'), introNext)]];
  },
  keys: () => [null, t('Tes boutons'), t('Comme tu en as l’habitude. Tu pourras changer dans Paramètres → Apparence.'), [borrow($('keyChoices'))], [introButton(t('Continuer'), introNext)]],
  console: () => {
    startAdding();
    return [null, t('Où sont tes jeux ?'), t('Sur cet appareil, ou sur une autre console reliée au même Wi-Fi.'), [borrow($('addStep')), borrow($('addManual'))], [introButton(t('Plus tard'), introNext, 'ghost')]];
  },
  key: () => {
    $('sgdbKey').placeholder = t('À saisir');
    return [null, t('Plus d’images (facultatif)'), t('RetroScrap trouve déjà des images sans compte. Avec une clé SteamGridDB gratuite, il en propose beaucoup plus.'),
      [borrow($('getSgdb')), borrow($('sgdbKey').closest('label')), h('p', { class: 'muted' }, t("La page de ta clé s'ouvre dans ton navigateur : connecte-toi avec ton compte Steam, copie la clé, puis colle-la ici."))],
      [introButton(t('Continuer'), () => withFeedback(introSaveKey))]];
  },
  tips: () => [null, t('C’est prêt !'), '', [h('ul', { class: 'intro-tips' },
    introTip('games', t('Choisis un système, puis un jeu'), t('Les petites icônes sous un jeu disent ce qu’il lui manque.')),
    introTip('tiles', t('Touche une case, puis une image'), t('Rien n’est écrit sur la console avant « Enregistrer ».')),
    introTip('auto', t('Scrap auto'), t('Remplit tout un système d’un coup.')),
    introTip('files', t('Fichiers'), t('Ajoute, renomme ou supprime ce qu’il y a sur la carte.')),
    INTRO.pad ? introTip('games', t('Avec les boutons'), t('Flèches : se déplacer. {open} : ouvrir. {back} : retour. L1 et R1 : changer d’onglet ou de jeu. {menu} : menu. {search} : recherche. Start : enregistrer.',
      { ...KEYS, back: OTHER_KEY[KEYS.open], search: OTHER_KEY[KEYS.menu] })) : null)],
    [introButton(t('C’est parti'), introEnd)]],
};

function introShape() {
  const node = h('div', { class: 'shape intro-shape' });
  node.innerHTML = shapeIcon('dual').innerHTML;
  return node;
}

async function introSaveKey() {
  const key = $('sgdbKey').value.trim();
  if (key) {
    const { maxImageWidth, checkUpdates } = S.state.settings;
    S.state = await api('/api/settings', { json: { sgdbKey: key, maxImageWidth, checkUpdates } });
    $('sgdbKey').value = '';
    await api('/api/test/sgdb', {});   // une clé mal copiée se signale ici, pas au premier jeu
  }
  introNext();
  return null;
}

function introShow(at) {
  giveBack();
  stopAdding();
  INTRO.at = at;
  introSave(String(at));
  const [picture, title, text, content, actions] = INTRO_STEPS[INTRO.steps[at]]();
  introBox.replaceChildren(
    h('div', { class: 'intro-dots' }, ...INTRO.steps.map((_, i) => h('i', { class: i === at ? 'on' : '' }))),
    h('div', { class: 'intro-page' }, picture, h('h2', {}, title), text ? h('p', {}, text) : null, ...content),
    h('div', { class: 'intro-actions' }, ...actions));
  if (!introBox.open) introBox.showModal();
  tellStage();
}

/** Bouton Retour : page précédente ; sur la première, l'application passe en arrière-plan. */
function introBack() {
  if (!INTRO.at) return false;
  introShow(INTRO.at - 1);
  return true;
}

function introEnd() {
  giveBack();
  introSave('done');
  introBox.close();
  tellStage();
  const id = INTRO.added ?? S.state.profiles.find((p) => p.mode === 'local')?.id;
  if (id && (INTRO.added || !profile() || !S.systems.length)) openConsole(id);
}

/** Pages utiles à cet appareil : pas d'écran à choisir s'il n'y en a qu'un, pas de console à ajouter s'il y en a déjà une… */
async function startIntro() {
  const screens = await readScreens();
  INTRO.pad = !!screens?.pad;
  INTRO.steps = ['hello', screens?.available && screens.on ? 'screens' : '', 'look', INTRO.pad ? 'keys' : '', S.state.profiles.length ? '' : 'console', S.state.settings.hasSgdbKey ? '' : 'key', 'tips'].filter(Boolean);
  introShow(Math.min(Number(introSaved()) || 0, INTRO.steps.length - 1));
}

const pcFinishAdding = finishAdding;
finishAdding = function (result) {
  if (!introOpen()) return pcFinishAdding(result);
  try { return pcFinishAdding(result); } finally {
    consolesChanged = false;
    INTRO.added = result.id;
    introNext();
  }
};
