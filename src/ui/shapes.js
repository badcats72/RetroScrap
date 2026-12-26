/* --- Forme de la console ---
   Un petit dessin par forme, devinée d'après le nom ou le modèle ; l'utilisateur peut la changer dans la fiche.
   Les règles ont été comparées aux fiches de RetroCatalog (retrocatalog.com). */

const SHAPES = [
  { id: 'horizontal', label: 'Horizontale', examples: 'GBA, RG35XX H, R36H, RG351P…', svg:
    '<rect x="1" y="6.7" width="30" height="18.6" rx="6"/><rect class="scr" x="9.4" y="10.2" width="13.2" height="11.6" rx="1.2"/><path d="M5.3 13.4v5.2M2.9 16h4.8"/><circle cx="25.3" cy="17.8" r="1.3"/><circle cx="27.8" cy="14.3" r="1.3"/>' },
  { id: 'vertical', label: 'Verticale', examples: 'GBC, R36S, RG35XX Plus, Miyoo Mini…', svg:
    '<rect x="8" y="1.5" width="16" height="29" rx="3"/><rect class="scr" x="10.9" y="4.6" width="10.2" height="9.2" rx="1"/><path d="M13 18.7v5.2M10.4 21.3h5.2"/><circle cx="18.6" cy="22.9" r="1.35"/><circle cx="21.3" cy="19.8" r="1.35"/>' },
  { id: 'clamshell', label: 'À clapet', examples: 'GBA SP, RG34XX SP, RG35XX SP, Miyoo Flip…', svg:
    '<rect x="6.5" y="1.5" width="19" height="13" rx="2.2"/><rect class="scr" x="9.9" y="4.1" width="12.2" height="7.8" rx="1"/><path d="M10 16h12"/><rect x="6.5" y="17.5" width="19" height="13" rx="2.2"/><path d="M11.7 21.4v5.2M9.1 24h5.2"/><circle cx="18.8" cy="25.5" r="1.35"/><circle cx="21.7" cy="22.4" r="1.35"/>' },
  { id: 'dual', label: 'Double écran', examples: 'NDS, 3DS, RG DS, AYN Thor…', svg:
    '<rect x="2.5" y="2" width="27" height="13" rx="2.2"/><rect class="scr" x="8.5" y="4.4" width="15" height="8.2" rx="1"/><rect x="2.5" y="17" width="27" height="13" rx="2.2"/><rect class="scr" x="9.8" y="19.4" width="12.4" height="8.2" rx="1"/><path d="M6.2 21.4v4.2M4.1 23.5h4.2"/><circle cx="24.7" cy="24.8" r="1.1"/><circle cx="26.9" cy="22.2" r="1.1"/>' },
  { id: 'slider', label: 'Coulissante', examples: 'PSP Go, RG Slide, RG Rotate…', svg:
    '<rect x="3" y="3.5" width="26" height="14.5" rx="2.5"/><rect class="scr" x="6.6" y="6.2" width="18.8" height="9.1" rx="1"/><path d="M5.2 18v7.3a3 3 0 0 0 3 3h15.6a3 3 0 0 0 3-3V18"/><path d="M10.4 20.7v4.8M8 23.1h4.8"/><circle cx="20.6" cy="24.4" r="1.25"/><circle cx="23.2" cy="21.6" r="1.25"/>' },
  { id: 'other', label: 'Autre', examples: 'Raspberry Pi, TV, PC…', svg:
    '<path d="M10.5 8.5h11a7 7 0 0 1 6.8 5.4l1.6 6.9a3.4 3.4 0 0 1-5.9 3.1l-2.6-3.1H10.6L8 23.9a3.4 3.4 0 0 1-5.9-3.1l1.6-6.9a7 7 0 0 1 6.8-5.4z"/><path d="M10.6 12.2v5M8.1 14.7h5"/><circle cx="20.4" cy="16.2" r="1.35"/><circle cx="23.2" cy="13.2" r="1.35"/>' },
];

const GAP = '[-_ ]*';
const rule = (id, ...patterns) => [id, new RegExp(patterns.join('|').replaceAll('~', GAP), 'i')];
/** Dans l'ordre : la première règle qui convient l'emporte. « ~ » accepte RG35XX-SP, RG 35XX SP ou RG35XXSP. */
const SHAPE_RULES = [
  rule('dual', '\\brg~dd?s\\b', '\\bthor\\b', '\\b(flip|pocket)~ds\\b', '\\bpocket~duo\\b', '\\b(new~)?[23n]?dsi?\\b'),
  rule('slider', '\\bslide\\b', '\\bpsp~go\\b', '\\bxperia~play\\b', '\\brg~rotate\\b'),
  rule('clamshell', '\\brg~(\\d+~xx~)?sp\\b', '\\b(gba|advance)~sp\\b', '\\bflip\\b', '\\bv90~s?\\b', '\\bfunkey\\b', '\\bwin~(mini|max)\\b', '\\bonexplayer~g1\\b'),
  rule('horizontal', '\\brg~35~xx~h\\b', '\\brg~cube', '\\b(gba|advance|micro|odroid~go~(adv|super|ultra|\\d))', '\\bair~x\\b', '\\be5~ultra\\b'),
  rule('vertical',
    '\\brg~(280|351|353|405|406|477|40~xx)~vs?\\b', '\\brg~35(~xx)?\\b', '\\brg~35~xx~(plus|pro|\\+)', '\\brg~(nano|300|47g1)\\b',
    '\\br3[3569]~s\\b', '\\br36~(plus|max|ultra|pro|xx)', '\\bk36\\b', '\\bx35~s\\b', '\\bd-?r35s\\b', '\\bd-?007\\b', '\\bgb300\\b', '\\bg350\\b', '\\bx6\\b', '\\bm(18|19|21)\\b',
    '\\brgb20~(s|pro|sx)\\b', '\\bv10\\b', '\\bgkd~(mini|pixel)', '\\bpixel~(2|ii)\\b', '\\bretro~pixel\\b', '\\b(miyoo|my)~mini', '\\bbrick\\b',
    '\\bpocket~(dmg|vert|classic|block)\\b', '\\bodroid~go\\b', '\\bxu~?[12]0\\b', '\\bair~y\\b', '\\bgamemt~e5\\b', '\\bthumby\\b', '\\buconsole\\b', '\\bgpi~case\\b',
    '\\bgame~boy\\b', '\\bgbc?\\b'),
  rule('horizontal',
    '\\brgb?~\\d', '\\brg~(arc|vita)', '\\br[345]\\d~[hs]\\b', '\\b(gkd|game~kiddy|retroid|rp\\d|trimui|tsp|miyoo|powkiddy|magicx|mangmi|konkr|gameforce|kinhank|one~x|gpd|gamemt|abxylute|aokzoe|dingoo)',
    '\\b(ayn|odin|loki|ayaneo|steam~deck|legion|claw|g~cloud|zotac|razer~edge)\\b', '\\brog~(xbox~)?ally', '\\b(switch|psp|vita)\\b', '\\bpocket~(ace|evo|s2?|micro)\\b', '\\b(rk2023|rx6h|g28|k56|win600|m17|m22|gr3000|a30|x[2356]\\d~h?|sf[23]000|kt~r[12]|zero~(28|40)|one~35|xu~mini)\\b'),
];

/** Forme probable d'après un nom ou un modèle ; null si rien ne permet de le dire. */
function guessShape(...names) {
  for (const name of names) {
    const found = name && SHAPE_RULES.find(([, pattern]) => pattern.test(name));
    if (found) return found[0];
  }
  return null;
}

// Beaucoup de R36S se présentent comme une ODROID-GO : ce modèle-là ne dit rien de la vraie forme.
const honestModel = (model) => (/odroid/i.test(model ?? '') ? '' : model);
const guessFor = (name, model) => guessShape(name, honestModel(model)) ?? 'other';
const shapeOf = (p) => p.shape || guessFor(p.name, p.model);

function shapeIcon(id, className = '') {
  const shape = SHAPES.find((s) => s.id === id) ?? SHAPES.at(-1);
  const node = h('i', { class: 'shape ' + className, title: t(shape.label) });
  node.innerHTML = `<svg viewBox="0 0 32 32" aria-hidden="true">${shape.svg}</svg>`;
  return node;
}

/** Choix de la forme. Tant que l'utilisateur n'a rien choisi, elle suit le nom (value() est vide). */
function shapePicker(chosen, guess) {
  const buttons = SHAPES.map((s) => h('button', { type: 'button', class: 'shape-choice', title: s.examples, onclick: () => { chosen = s.id; refresh(); } },
    shapeIcon(s.id), h('span', {}, t(s.label))));
  for (const b of buttons) b.firstChild.removeAttribute('title');
  const refresh = () => {
    const current = chosen || guess();
    buttons.forEach((b, i) => { b.classList.toggle('on', SHAPES[i].id === current); b.setAttribute('aria-pressed', SHAPES[i].id === current); });
  };
  refresh();
  return { node: h('div', { class: 'shapes', role: 'group' }, ...buttons), value: () => chosen, refresh };
}
