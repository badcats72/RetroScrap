/* --- Mises à jour de RetroScrap (voir Updater.cs) --- */

const UP = { state: null, poll: null };
const upLoading = () => ['download', 'verify'].includes(UP.state?.step);
/** Copie vers la console ou scrap automatique : redémarrer maintenant l'interromprait. */
const upMustWait = () => Boolean(upload) || autoActive();

async function loadUpdate() {
  UP.state = await api('/api/update').catch(() => UP.state);
  renderUpdate();
}

/** À l'ouverture : on regarde sans rien demander, et sans déranger si Internet manque. */
async function startUpdates() {
  await loadUpdate();
  if (UP.state?.justUpdated) toast(t('RetroScrap a été mis à jour : version {version}.', { version: UP.state.current }));
  if (upLoading()) followUpdate();   // page rechargée pendant le téléchargement
  else if (S.state.settings.checkUpdates) checkUpdate(false);
}

async function checkUpdate(manual) {
  const button = $('updateCheck');
  if (button) button.disabled = true;
  try {
    UP.state = await api('/api/update/check', {});
    if (manual && UP.state.available) openUpdate();
    else if (manual) toast(t('RetroScrap est à jour.'));
  } catch (error) {
    if (manual) toast(error.message, true);
  }
  renderUpdate();
}

function openUpdate() {
  renderUpdate();
  if (!$('updateDialog').open) $('updateDialog').showModal();
  $('updateGo').focus();
}

function renderUpdate() {
  const s = UP.state;
  if (!s) return;

  const pill = $('updatePill');
  pill.hidden = !s.available;
  const progress = s.step === 'download' && s.total ? `${Math.floor((s.done / s.total) * 100)} %` : null;
  const label = progress ?? (s.step === 'ready' ? t('Mise à jour prête') : t('Version {version} disponible', { version: s.latest }));
  pill.title = label;
  // Fenêtre étroite : la version suffit.
  pill.replaceChildren('⬆ ', h('span', { class: 'wide' }, label), h('span', { class: 'narrow' }, progress ?? s.latest));

  $('updateBox').replaceChildren(...[
    h('span', {}, s.available ? '⬆ ' + t('La version {latest} est disponible. Tu utilises la {current}.', s)
      : s.known ? '✅ ' + t('RetroScrap {version} est à jour.', { version: s.current }) : `RetroScrap ${s.current}`),
    s.available ? h('button', { type: 'button', class: 'primary small', onclick: openUpdate }, t('Mettre à jour…'))
      : h('button', { type: 'button', class: 'ghost small', id: 'updateCheck', onclick: () => checkUpdate(true) }, t('Vérifier maintenant')),
  ]);
  if (!s.available) return;

  $('updateText').textContent = t('La version {latest} est disponible. Tu utilises la {current}.', s);
  $('updateNote').hidden = !s.automatic;
  if (onAndroid()) $('updateNote').textContent = t('Android te demandera de confirmer l’installation. Tes consoles et tes réglages sont gardés.')
    + (s.allowed ? '' : ' ' + t('La première fois, il faut aussi autoriser RetroScrap à installer des applications : active l’interrupteur quand il s’affiche.'));
  $('updateNews').href = s.page;
  const box = $('updateState');
  const parts = [];
  if (s.step === 'download') parts.push(h('div', {}, `${t('Téléchargement…')} ${megabytes(s.done)} / ${megabytes(s.total)}`));
  else if (s.step === 'verify') parts.push(h('div', {}, t('Vérification du fichier…')));
  else if (s.step === 'ready') parts.push(h('div', {}, onAndroid()
    ? upMustWait() ? t('La mise à jour est prête. Attends la fin du transfert ou du scrap automatique, puis installe-la.')
      : t('La mise à jour est prête. Confirme l’installation, puis touche « Ouvrir ».')
    : upMustWait() ? t('La mise à jour est prête. Attends la fin du transfert ou du scrap automatique, puis redémarre.')
      : t('La mise à jour est prête. RetroScrap va se fermer, puis se rouvrir tout seul.')));
  else if (s.step === 'restart') parts.push(h('div', {}, onAndroid() ? t('Ouverture de l’installation…') : t('RetroScrap se ferme et se rouvre dans quelques secondes…')));
  else if (s.step === 'failed') parts.push(h('div', { class: 'notice' }, s.error));
  if (!s.automatic) parts.push(h('div', {}, onAndroid() ? t('RetroScrap ne peut pas se mettre à jour tout seul cette fois. Installe la nouvelle version depuis sa page.')
    : t('RetroScrap ne peut pas se remplacer tout seul ici. Télécharge la nouvelle version, ferme RetroScrap, puis remplace l’ancien fichier.')));
  if (upLoading()) parts.push(h('div', { class: 'upload-track' }, h('div', { class: 'ffmpeg-bar', style: `width:${s.step === 'download' && s.total ? (s.done / s.total) * 100 : 100}%` })));
  box.hidden = !parts.length;
  box.replaceChildren(...parts);

  const go = $('updateGo');
  go.disabled = upLoading() || s.step === 'restart' || (s.step === 'ready' && upMustWait());
  go.textContent = !s.automatic ? t('Ouvrir la page de téléchargement')
    : s.step === 'ready' || s.step === 'restart' ? (onAndroid() ? t('Installer') : t('Redémarrer maintenant'))
    : s.step === 'failed' ? t('Réessayer')
    : `${t('Mettre à jour')} (${megabytes(s.size)})`;
  $('updateLater').disabled = s.step === 'restart';
}

async function downloadUpdate() {
  try { UP.state = await api('/api/update/download', {}); } catch (error) { toast(error.message, true); return; }
  followUpdate();
}

function followUpdate() {
  renderUpdate();
  clearInterval(UP.poll);
  UP.poll = setInterval(async () => {
    await loadUpdate();
    if (upLoading()) return;
    clearInterval(UP.poll);
    // Fenêtre refermée entre-temps : on ne redémarre pas sans prévenir, le bouton du haut le propose.
    if (UP.state.step === 'ready' && $('updateDialog').open && !upMustWait()) restartUpdate();
  }, 500);
}

async function restartUpdate() {
  UP.state = { ...UP.state, step: 'restart' };
  renderUpdate();
  try { UP.state = await api('/api/update/restart', {}); }
  catch (error) { toast(error.message, true); await loadUpdate(); return; }
  renderUpdate();
}

$('updatePill').addEventListener('click', openUpdate);
$('updateGo').addEventListener('click', () => {
  if (!UP.state.automatic) window.open(UP.state.page, '_blank', 'noopener');
  else if (UP.state.step === 'ready') restartUpdate();
  else downloadUpdate();
});
// Pendant le redémarrage, la fenêtre reste affichée.
$('updateDialog').addEventListener('cancel', (e) => { if (UP.state?.step === 'restart') e.preventDefault(); });
