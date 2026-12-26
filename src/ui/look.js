/* --- Apparence ---
   Thème et couleur de l'application. Appliqués et enregistrés au clic, comme la langue ; les couleurs sont dans style.css. */

const THEMES = [['dark', 'Sombre'], ['light', 'Clair']];
const ACCENTS = [['red', 'Rouge'], ['orange', 'Orange'], ['green', 'Vert'], ['blue', 'Bleu'], ['purple', 'Violet'], ['pink', 'Rose']];

function renderLook() {
  const { theme, accent } = document.documentElement.dataset;
  const choice = (kind, id, label, now, sample) => h('button', {
    type: 'button', class: 'look-choice' + (id === now ? ' on' : ''), 'aria-pressed': String(id === now),
    onclick: () => withFeedback(() => setLook(kind, id)),
  }, sample, h('span', {}, t(label)));
  $('themeChoices').replaceChildren(...THEMES.map(([id, label]) => choice('theme', id, label, theme,
    h('i', { class: 'theme-sample ' + id }, h('i', {}), h('i', {}), h('i', {})))));
  $('accentChoices').replaceChildren(...ACCENTS.map(([id, label]) => choice('accent', id, label, accent,
    h('i', { class: 'accent-sample', 'data-accent': id }))));
}

async function setLook(kind, id) {
  const root = document.documentElement.dataset;
  const before = root[kind];
  if (before === id) return null;
  root[kind] = id;
  renderLook();
  try { await api('/api/look', { json: { theme: root.theme, accent: root.accent } }); }
  catch (error) { root[kind] = before; renderLook(); throw error; }
  return null;
}
