// Met l'interface dans l'état voulu pour une capture d'écran de démonstration.
window.stage = async function (shot) {
  const wait = (ms) => new Promise((r) => setTimeout(r, ms));
  for (const d of document.querySelectorAll('dialog[open]')) d.close();
  upload = null; showUpload(); $('toast').hidden = true;
  document.querySelector('.col.games').classList.remove('dropping');
  for (let i = 0; i < 40 && !S.systems.length; i++) await wait(250);
  const sd = t('Carte SD : {path}', { path: 'E:\\roms' });
  if (S.showHiddenSystems && shot !== 'systems') { S.showHiddenSystems = false; renderSystems(); }

  if (shot === 'main' || shot === 'video' || shot === 'desc') {
    if (S.system?.id !== 'ports') await selectSystem(S.systems.find((s) => s.id === 'ports'));
    if (S.game?.name !== 'Mindustry') selectGame(S.games.find((g) => g.name === 'Mindustry'));
    for (let i = 0; i < 40 && !S.matches.length; i++) await wait(250);
    await wait(3500);
    $('game').scrollTop = 0;
    if (shot === 'main') selectRole('marquee');
    if (shot === 'desc') {
      selectRole('image');
      $('infoBox').open = true;
      $('infoDetails').open = true;
      await wait(1500);
    }
    if (shot === 'video') {
      selectRole('video');
      await wait(4000);
      const c = allCandidates().find((x) => x.role === 'video' && x.source === 'steam') ?? allCandidates().find((x) => x.role === 'video');
      if (c) openVideoPanel(c);
      $('videoStart').value = '0:05';
      await wait(1500);
      const panel = $('videoPanel');
      $('game').scrollTop = panel.offsetTop - 120;
    }
  }
  if (shot === 'delete' || shot === 'systems') {
    if (S.system?.id !== 'ports') await selectSystem(S.systems.find((s) => s.id === 'ports'));
    if (S.game?.name !== 'OpenTTD') selectGame(S.games.find((g) => g.name === 'OpenTTD'));
    await wait(3000);
    if (shot === 'systems') { S.showHiddenSystems = true; renderSystems(); }
    if (shot === 'delete') { $('delete').click(); await wait(1200); }
  }
  if (shot === 'auto' || shot === 'autorun') {
    if (S.system?.id !== 'ports') await selectSystem(S.systems.find((s) => s.id === 'ports'));
    await wait(600);
    $('openAuto').click();
    await wait(800);
    $('autoAll').click();
    if (shot === 'autorun') {
      // Sans les descriptions : ces jeux amateurs n'ont pas de page Wikipédia.
      if (AUTO.media.desc) { AUTO.media.desc = false; renderAutoForm(); }
      $('autoStart').click();
      for (let i = 0; i < 300 && AUTO.state?.phase !== 'done'; i++) await wait(100);
      await wait(800);
    }
  }
  if (shot === 'ffmpeg') {
    $('openSettings').click();
    await wait(500);
    showTab('tools');
    await wait(500);
    // État vu par un nouvel utilisateur, qui n'a pas encore FFmpeg.
    ffmpegState = { found: false, path: null, version: null, install: { step: 'idle', done: 0, total: 0, error: '' }, homePage: 'https://www.gyan.dev/ffmpeg/builds/' };
    renderFfmpeg();
    UP.state = { ...UP.state, available: false, known: true };
    renderUpdate();
    await wait(300);
  }
  if (shot === 'saves') {
    // Carte de démo à part : un jeu gba « Apotris » avec sa sauvegarde, deux états et une copie de sécurité.
    if (S.system?.id !== 'gba') await selectSystem(S.systems.find((s) => s.id === 'gba'));
    selectGame(S.games.find((g) => g.name === 'Apotris'));
    await openSaves();
    $('savesBackupsBox').open = true;
    await wait(1200);
  }
  if (shot === 'find') {
    // Même carte, avec un fichier gba au nom d'un jeu présent dans les collections publiques.
    if (S.system?.id !== 'gba') await selectSystem(S.systems.find((s) => s.id === 'gba'));
    selectGame(S.games.find((g) => g.name.startsWith('Metroid')));
    await openSaves();
    openFind();
    while (!SV.found) await wait(300);
    await wait(600);
  }
  if (shot === 'check') {
    // Carte de démo à part, avec des journaux inventés dans les dossiers des ports et un .chd en Zstandard.
    await openDiag();
    while (!DG.data) await wait(200);
    document.querySelector('#diagList .diag-actions button:last-child').click();   // montre le journal du premier
    document.activeElement?.blur();
  }
  if (shot === 'settings') {
    // Le vrai dossier de la carte de démo ne doit pas apparaître dans la capture.
    for (const p of S.state.profiles) if (p.mode === 'local') p.localRoot = 'E:\\roms';
    $('openSettings').click();
    await wait(500);
    fillProfile(null);   // sans passer par le bouton, qui enregistrerait le faux dossier
    await wait(300);
    // Résultat d'une recherche, avec des consoles fictives.
    showFound([
      { host: '192.168.1.44', port: 22, name: 'RG353V', os: 'rocknix', console: true },
      { host: '192.168.1.45', port: 22, name: 'KNULLI', os: 'knulli', console: true },
    ]);
    await wait(700);
  }
  if (shot === 'files') {
    await openFiles('roms/ports');
    FX.selected = new Set(['Mindustry.sh']);
    renderFiles();
  }
  if (shot === 'upload') {
    if (S.system?.id !== 'gba') await selectSystem(S.systems.find((s) => s.id === 'gba'));
    await wait(1000);
    $('dropHint').textContent = t('Déposer dans « {system} »', { system: 'Game Boy Advance' });
    document.querySelector('.col.games').classList.add('dropping');
    upload = {
      files: [{ rel: 'Anguna.gba', file: { size: 7.9e6 } }, { rel: 'Feline.gba', file: { size: 16.7e6 } }, { rel: 'Butano Fighter.gba', file: { size: 4.2e6 } }],
      label: 'gba', total: 28.8e6, sentCount: 1, sentBytes: 7.9e6, pause: null, moving: 4.2, tick: Date.now(), samples: [{ at: 0, done: 0 }],
      active: new Set([{ item: { rel: 'Feline.gba' }, done: 6.1e6, idle: 0 }]),
    };
    showUpload();
  }
  // Chiffres inventés : ceux du disque du PC n'ont rien à faire dans la capture.
  window.loadSpace = async () => {};
  showSpace({ free: 36 * 2 ** 30, total: 117 * 2 ** 30 });
  if (shot === 'main') {
    // Comme en Wi-Fi, où la batterie de la console est connue.
    setStatus(t('Connecté à {host}', { host: '192.168.1.42' }), 'ok');
    showBattery({ level: 76, charging: false });
  } else {
    setStatus(sd, 'ok');
    showBattery(null);
  }
  await wait(1200);
  return S.game?.name ?? shot;
};
'stage ready';
