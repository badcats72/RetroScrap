'use strict';

/*
 * Traductions de l'interface. Le texte français sert de clé ; chaque entrée donne, dans l'ordre :
 * anglais, allemand, espagnol, portugais (Brésil), italien. Une clé absente reste en français.
 * {n}, {name}… sont remplacés par t(clé, { n: 3 }).
 */
const LANGS = { fr: 'Français', en: 'English', de: 'Deutsch', es: 'Español', pt: 'Português', it: 'Italiano' };
const LOCALES = { fr: 'fr-FR', en: 'en-US', de: 'de-DE', es: 'es-ES', pt: 'pt-BR', it: 'it-IT' };
const LANG_ORDER = ['en', 'de', 'es', 'pt', 'it'];

const I18N = {
  // --- En-tête, colonnes ---
  'Relire la liste des systèmes et des jeux': ['Reload the list of systems and games', 'Liste der Systeme und Spiele neu laden', 'Volver a leer la lista de sistemas y juegos', 'Recarregar a lista de sistemas e jogos', 'Ricarica l’elenco di sistemi e giochi'],
  'Actualiser': ['Refresh', 'Aktualisieren', 'Actualizar', 'Atualizar', 'Aggiorna'],
  'Parcourir, ajouter, renommer ou supprimer les fichiers de la console': ['Browse, add, rename or delete the console’s files', 'Dateien der Konsole durchsuchen, hinzufügen, umbenennen oder löschen', 'Explorar, añadir, renombrar o eliminar los archivos de la consola', 'Navegar, adicionar, renomear ou excluir os arquivos do console', 'Sfoglia, aggiungi, rinomina o elimina i file della console'],
  'Fichiers': ['Files', 'Dateien', 'Archivos', 'Arquivos', 'File'],
  'Demande à la console de relire ses listes de jeux': ['Ask the console to reload its game lists', 'Die Konsole ihre Spielelisten neu laden lassen', 'Pide a la consola que vuelva a leer sus listas de juegos', 'Pede ao console para recarregar as listas de jogos', 'Chiede alla console di ricaricare gli elenchi dei giochi'],
  'Recharger la console': ['Reload the console', 'Konsole neu laden', 'Recargar la consola', 'Recarregar o console', 'Ricarica la console'],
  'Console': ['Console', 'Konsole', 'Consola', 'Console', 'Console'],
  'Paramètres': ['Settings', 'Einstellungen', 'Ajustes', 'Configurações', 'Impostazioni'],
  'Systèmes': ['Systems', 'Systeme', 'Sistemas', 'Sistemas', 'Sistemi'],
  'Jeux': ['Games', 'Spiele', 'Juegos', 'Jogos', 'Giochi'],
  'Filtrer les jeux…': ['Filter games…', 'Spiele filtern…', 'Filtrar juegos…', 'Filtrar jogos…', 'Filtra i giochi…'],
  'Images manquantes': ['Missing images', 'Fehlende Bilder', 'Imágenes que faltan', 'Imagens faltando', 'Immagini mancanti'],
  'Jeux masqués': ['Hidden games', 'Ausgeblendete Spiele', 'Juegos ocultos', 'Jogos ocultos', 'Giochi nascosti'],
  'Glisse ici des ROMs, ou un port (.sh + dossier), pour les copier sur la console': ['Drop ROMs here, or a port (.sh + folder), to copy them to the console', 'ROMs oder einen Port (.sh + Ordner) hierher ziehen, um sie auf die Konsole zu kopieren', 'Arrastra aquí ROMs, o un port (.sh + carpeta), para copiarlos a la consola', 'Arraste ROMs para cá, ou um port (.sh + pasta), para copiá-los para o console', 'Trascina qui delle ROM, o un port (.sh + cartella), per copiarli sulla console'],
  'Jeu sélectionné': ['Selected game', 'Ausgewähltes Spiel', 'Juego seleccionado', 'Jogo selecionado', 'Gioco selezionato'],
  'Choisis un jeu dans la liste pour modifier ses images, sa vidéo et sa description.': ['Pick a game from the list to edit its images, video and description.', 'Wähle ein Spiel aus der Liste, um Bilder, Video und Beschreibung zu bearbeiten.', 'Elige un juego de la lista para editar sus imágenes, su vídeo y su descripción.', 'Escolha um jogo na lista para editar as imagens, o vídeo e a descrição.', 'Scegli un gioco dall’elenco per modificarne immagini, video e descrizione.'],

  // --- Systèmes masqués ---
  'Masquer ce système': ['Hide this system', 'Dieses System ausblenden', 'Ocultar este sistema', 'Ocultar este sistema', 'Nascondi questo sistema'],
  'Afficher ce système': ['Show this system', 'Dieses System anzeigen', 'Mostrar este sistema', 'Mostrar este sistema', 'Mostra questo sistema'],
  'Cacher les systèmes masqués': ['Hide the hidden systems', 'Ausgeblendete Systeme verbergen', 'Esconder los sistemas ocultos', 'Esconder os sistemas ocultos', 'Nascondi i sistemi nascosti'],
  '{n} système(s) masqué(s) — afficher': ['{n} hidden system(s) — show', '{n} ausgeblendete(s) System(e) — anzeigen', '{n} sistema(s) oculto(s) — mostrar', '{n} sistema(s) oculto(s) — mostrar', '{n} sistema/i nascosto/i — mostra'],

  // --- Connexion ---
  'Indique le dossier de la carte SD dans les Paramètres.': ['Set the SD card folder in Settings.', 'Gib in den Einstellungen den Ordner der SD-Karte an.', 'Indica la carpeta de la tarjeta SD en Ajustes.', 'Informe a pasta do cartão SD nas Configurações.', 'Indica la cartella della scheda SD nelle Impostazioni.'],
  'Indique l’adresse IP de cette console dans les Paramètres.': ['Enter this console’s IP address in Settings.', 'Gib in den Einstellungen die IP-Adresse dieser Konsole ein.', 'Indica la dirección IP de esta consola en Ajustes.', 'Informe o endereço IP deste console nas Configurações.', 'Inserisci l’indirizzo IP di questa console nelle Impostazioni.'],
  'Saisis le mot de passe SSH (ou une clé) de cette console dans les Paramètres.': ['Enter this console’s SSH password (or a key) in Settings.', 'Gib in den Einstellungen das SSH-Passwort (oder einen Schlüssel) dieser Konsole ein.', 'Escribe la contraseña SSH (o una clave) de esta consola en Ajustes.', 'Digite a senha SSH (ou uma chave) deste console nas Configurações.', 'Inserisci la password SSH (o una chiave) di questa console nelle Impostazioni.'],
  'Connexion…': ['Connecting…', 'Verbinde…', 'Conectando…', 'Conectando…', 'Connessione…'],
  'Chargement…': ['Loading…', 'Wird geladen…', 'Cargando…', 'Carregando…', 'Caricamento…'],
  'Connecté à {host}': ['Connected to {host}', 'Verbunden mit {host}', 'Conectado a {host}', 'Conectado a {host}', 'Connesso a {host}'],
  'Carte SD : {path}': ['SD card: {path}', 'SD-Karte: {path}', 'Tarjeta SD: {path}', 'Cartão SD: {path}', 'Scheda SD: {path}'],
  'Non connecté': ['Not connected', 'Nicht verbunden', 'No conectado', 'Não conectado', 'Non connesso'],
  'Accepter la nouvelle empreinte': ['Accept the new fingerprint', 'Neuen Fingerabdruck akzeptieren', 'Aceptar la nueva huella', 'Aceitar a nova impressão digital', 'Accetta la nuova impronta'],
  'Accepter la nouvelle empreinte de « {name} » ?\n\nFais-le seulement si tu as réinstallé cette console ou changé sa carte SD.': ['Accept the new fingerprint of “{name}”?\n\nOnly do this if you reinstalled this console or changed its SD card.', 'Neuen Fingerabdruck von „{name}“ akzeptieren?\n\nTu das nur, wenn du diese Konsole neu installiert oder ihre SD-Karte gewechselt hast.', '¿Aceptar la nueva huella de «{name}»?\n\nHazlo solo si has reinstalado esta consola o cambiado su tarjeta SD.', 'Aceitar a nova impressão digital de “{name}”?\n\nFaça isso só se você reinstalou este console ou trocou o cartão SD.', 'Accettare la nuova impronta di «{name}»?\n\nFallo solo se hai reinstallato questa console o cambiato la sua scheda SD.'],
  'Masquer les scripts des sous-dossiers ({n})': ['Hide scripts in subfolders ({n})', 'Skripte in Unterordnern ausblenden ({n})', 'Ocultar los scripts de las subcarpetas ({n})', 'Ocultar os scripts das subpastas ({n})', 'Nascondi gli script delle sottocartelle ({n})'],
  'Masquer ces {n} scripts sur la console ? Aucun fichier n’est supprimé.': ['Hide these {n} scripts on the console? No file is deleted.', 'Diese {n} Skripte auf der Konsole ausblenden? Es wird keine Datei gelöscht.', '¿Ocultar estos {n} scripts en la consola? No se elimina ningún archivo.', 'Ocultar estes {n} scripts no console? Nenhum arquivo é excluído.', 'Nascondere questi {n} script sulla console? Nessun file viene eliminato.'],

  // --- Icônes d'état ---
  'Image': ['Image', 'Bild', 'Imagen', 'Imagem', 'Immagine'],
  'Logo': ['Logo', 'Logo', 'Logo', 'Logo', 'Logo'],
  'Vidéo': ['Video', 'Video', 'Vídeo', 'Vídeo', 'Video'],
  'Description': ['Description', 'Beschreibung', 'Descripción', 'Descrição', 'Descrizione'],
  'présent': ['present', 'vorhanden', 'presente', 'presente', 'presente'],
  'manquant': ['missing', 'fehlt', 'falta', 'faltando', 'mancante'],

  // --- Jeu sélectionné ---
  'Renommer…': ['Rename…', 'Umbenennen…', 'Renombrar…', 'Renomear…', 'Rinomina…'],
  'Ouvrir le dossier de ce jeu dans l’explorateur': ['Open this game’s folder in the file browser', 'Den Ordner dieses Spiels im Datei-Explorer öffnen', 'Abrir la carpeta de este juego en el explorador', 'Abrir a pasta deste jogo no explorador', 'Apri la cartella di questo gioco nell’esplora file'],
  'Fichiers du jeu': ['Game files', 'Spieldateien', 'Archivos del juego', 'Arquivos do jogo', 'File del gioco'],
  'Fichier du jeu': ['Game file', 'Spieldatei', 'Archivo del juego', 'Arquivo do jogo', 'File del gioco'],
  'Supprimer…': ['Delete…', 'Löschen…', 'Eliminar…', 'Excluir…', 'Elimina…'],
  'Réafficher sur la console': ['Show again on the console', 'Auf der Konsole wieder anzeigen', 'Volver a mostrar en la consola', 'Mostrar de novo no console', 'Mostra di nuovo sulla console'],
  'Masquer sur la console': ['Hide on the console', 'Auf der Konsole ausblenden', 'Ocultar en la consola', 'Ocultar no console', 'Nascondi sulla console'],
  'Masqué, sans supprimer de fichier.': ['Hidden, no file deleted.', 'Ausgeblendet, keine Datei gelöscht.', 'Oculto, sin eliminar ningún archivo.', 'Oculto, sem excluir nenhum arquivo.', 'Nascosto, senza eliminare file.'],
  'Réaffiché.': ['Shown again.', 'Wieder angezeigt.', 'Mostrado de nuevo.', 'Mostrado de novo.', 'Di nuovo visibile.'],
  'Utilise « Recharger la console » pour voir le résultat.': ['Use “Reload the console” to see the result.', 'Nutze „Konsole neu laden“, um das Ergebnis zu sehen.', 'Usa «Recargar la consola» para ver el resultado.', 'Use “Recarregar o console” para ver o resultado.', 'Usa «Ricarica la console» per vedere il risultato.'],
  'Médias': ['Media', 'Medien', 'Medios', 'Mídias', 'Media'],
  'clique sur une case, puis choisis une proposition plus bas': ['click a box, then pick a suggestion below', 'klicke auf ein Feld und wähle unten einen Vorschlag', 'haz clic en una casilla y elige una propuesta más abajo', 'clique em um quadro e escolha uma sugestão abaixo', 'fai clic su un riquadro, poi scegli una proposta più in basso'],
  'Retirer': ['Remove', 'Entfernen', 'Quitar', 'Remover', 'Rimuovi'],
  'Aucune vidéo': ['No video', 'Kein Video', 'Sin vídeo', 'Sem vídeo', 'Nessun video'],
  'Aucune image': ['No image', 'Kein Bild', 'Sin imagen', 'Sem imagem', 'Nessuna immagine'],
  'Vidéo illisible': ['Unreadable video', 'Video nicht abspielbar', 'Vídeo ilegible', 'Vídeo ilegível', 'Video illeggibile'],
  'Image introuvable': ['Image not found', 'Bild nicht gefunden', 'Imagen no encontrada', 'Imagem não encontrada', 'Immagine non trovata'],
  'Nouvelle': ['New', 'Neu', 'Nueva', 'Nova', 'Nuova'],
  'À retirer': ['To remove', 'Wird entfernt', 'Se quitará', 'Será removida', 'Da rimuovere'],

  // --- Description et date ---
  'Description et date': ['Description and date', 'Beschreibung und Datum', 'Descripción y fecha', 'Descrição e data', 'Descrizione e data'],
  '({n} caractères)': ['({n} characters)', '({n} Zeichen)', '({n} caracteres)', '({n} caracteres)', '({n} caratteri)'],
  'description renseignée': ['description filled in', 'Beschreibung vorhanden', 'descripción rellenada', 'descrição preenchida', 'descrizione presente'],
  'pas de description': ['no description', 'keine Beschreibung', 'sin descripción', 'sem descrição', 'nessuna descrizione'],
  'sortie le {date}': ['released {date}', 'erschienen am {date}', 'lanzado el {date}', 'lançado em {date}', 'uscito il {date}'],
  'pas de date': ['no date', 'kein Datum', 'sin fecha', 'sem data', 'nessuna data'],
  'modifié': ['modified', 'geändert', 'modificado', 'modificado', 'modificato'],
  'Écris une courte description, ou choisis une proposition ci-dessous.': ['Write a short description, or pick a suggestion below.', 'Schreibe eine kurze Beschreibung oder wähle unten einen Vorschlag.', 'Escribe una breve descripción o elige una propuesta abajo.', 'Escreva uma descrição curta ou escolha uma sugestão abaixo.', 'Scrivi una breve descrizione o scegli una proposta qui sotto.'],
  'Date de sortie': ['Release date', 'Erscheinungsdatum', 'Fecha de lanzamiento', 'Data de lançamento', 'Data di uscita'],
  'Effacer la date': ['Clear the date', 'Datum löschen', 'Borrar la fecha', 'Apagar a data', 'Cancella la data'],
  'Propositions de description': ['Suggested descriptions', 'Vorgeschlagene Beschreibungen', 'Descripciones propuestas', 'Descrições sugeridas', 'Descrizioni proposte'],
  'Propositions de description (recherche…)': ['Suggested descriptions (searching…)', 'Vorgeschlagene Beschreibungen (Suche…)', 'Descripciones propuestas (buscando…)', 'Descrições sugeridas (buscando…)', 'Descrizioni proposte (ricerca…)'],
  'Recherche de descriptions…': ['Searching for descriptions…', 'Suche nach Beschreibungen…', 'Buscando descripciones…', 'Buscando descrições…', 'Ricerca di descrizioni…'],
  'Propositions de description et de date ({n})': ['Suggested descriptions and dates ({n})', 'Vorschläge für Beschreibung und Datum ({n})', 'Descripciones y fechas propuestas ({n})', 'Descrições e datas sugeridas ({n})', 'Descrizioni e date proposte ({n})'],
  'Aucune proposition de description': ['No suggested description', 'Keine vorgeschlagene Beschreibung', 'Ninguna descripción propuesta', 'Nenhuma descrição sugerida', 'Nessuna descrizione proposta'],
  'Aucune description trouvée : écris-en une, ou essaie un autre nom.': ['No description found: write one, or try another name.', 'Keine Beschreibung gefunden: schreibe eine oder versuche einen anderen Namen.', 'No se encontró ninguna descripción: escribe una o prueba otro nombre.', 'Nenhuma descrição encontrada: escreva uma ou tente outro nome.', 'Nessuna descrizione trovata: scrivine una o prova un altro nome.'],
  'Utiliser le texte': ['Use the text', 'Text übernehmen', 'Usar el texto', 'Usar o texto', 'Usa il testo'],
  'Date : {date}': ['Date: {date}', 'Datum: {date}', 'Fecha: {date}', 'Data: {date}', 'Data: {date}'],
  'Abandonner les modifications non enregistrées ?': ['Discard unsaved changes?', 'Nicht gespeicherte Änderungen verwerfen?', '¿Descartar los cambios sin guardar?', 'Descartar as alterações não salvas?', 'Annullare le modifiche non salvate?'],

  // --- Recherche ---
  'Rechercher': ['Search', 'Suchen', 'Buscar', 'Buscar', 'Cerca'],
  'Nom du jeu (ou un autre nom, une autre langue…)': ['Game name (or another name, another language…)', 'Spielname (oder ein anderer Name, eine andere Sprache…)', 'Nombre del juego (u otro nombre, otro idioma…)', 'Nome do jogo (ou outro nome, outro idioma…)', 'Nome del gioco (o un altro nome, un’altra lingua…)'],
  'Sources :': ['Sources:', 'Quellen:', 'Fuentes:', 'Fontes:', 'Fonti:'],
  'Système utilisé pour Libretro': ['System used for Libretro', 'Für Libretro verwendetes System', 'Sistema usado para Libretro', 'Sistema usado para o Libretro', 'Sistema usato per Libretro'],
  'Libretro : aucun système': ['Libretro: no system', 'Libretro: kein System', 'Libretro: ningún sistema', 'Libretro: nenhum sistema', 'Libretro: nessun sistema'],
  'Ajouter ma propre image ou vidéo': ['Add my own image or video', 'Eigenes Bild oder Video hinzufügen', 'Añadir mi propia imagen o vídeo', 'Adicionar minha própria imagem ou vídeo', 'Aggiungi una mia immagine o un mio video'],
  'Chercher sur Google Images': ['Search Google Images', 'In der Google-Bildersuche suchen', 'Buscar en Google Imágenes', 'Buscar no Google Imagens', 'Cerca su Google Immagini'],
  'Coller l\'adresse d\'une image…': ['Paste an image address…', 'Bildadresse einfügen…', 'Pegar la dirección de una imagen…', 'Colar o endereço de uma imagem…', 'Incolla l’indirizzo di un’immagine…'],
  'Ajouter': ['Add', 'Hinzufügen', 'Añadir', 'Adicionar', 'Aggiungi'],
  'Image du PC…': ['Image from PC…', 'Bild vom PC…', 'Imagen del PC…', 'Imagem do PC…', 'Immagine dal PC…'],
  'Vidéo du PC…': ['Video from PC…', 'Video vom PC…', 'Vídeo del PC…', 'Vídeo do PC…', 'Video dal PC…'],
  'ou Ctrl+V pour coller une image copiée': ['or Ctrl+V to paste a copied image', 'oder Strg+V, um ein kopiertes Bild einzufügen', 'o Ctrl+V para pegar una imagen copiada', 'ou Ctrl+V para colar uma imagem copiada', 'o Ctrl+V per incollare un’immagine copiata'],
  'Copie une image dans le navigateur, puis reviens ici et fais Ctrl+V.': ['Copy an image in the browser, then come back here and press Ctrl+V.', 'Kopiere ein Bild im Browser, komm dann hierher zurück und drücke Strg+V.', 'Copia una imagen en el navegador, vuelve aquí y pulsa Ctrl+V.', 'Copie uma imagem no navegador, volte aqui e pressione Ctrl+V.', 'Copia un’immagine nel browser, poi torna qui e premi Ctrl+V.'],
  'Pour : {role}': ['For: {role}', 'Für: {role}', 'Para: {role}', 'Para: {role}', 'Per: {role}'],
  'très large': ['very wide', 'sehr breit', 'muy ancha', 'muito larga', 'molto larga'],
  'Tout': ['All', 'Alle', 'Todo', 'Tudo', 'Tutto'],
  'Recherche de vidéos (Steam, Archive.org)…': ['Searching for videos (Steam, Archive.org)…', 'Suche nach Videos (Steam, Archive.org)…', 'Buscando vídeos (Steam, Archive.org)…', 'Buscando vídeos (Steam, Archive.org)…', 'Ricerca di video (Steam, Archive.org)…'],
  'Chargement des images…': ['Loading images…', 'Bilder werden geladen…', 'Cargando imágenes…', 'Carregando imagens…', 'Caricamento delle immagini…'],
  'Aucune vidéo trouvée sur Steam ni sur Archive.org. Essaie un autre nom (en anglais, « trailer », « gameplay »…) ou « Vidéo du PC… ».': ['No video found on Steam or Archive.org. Try another name (“trailer”, “gameplay”…) or “Video from PC…”.', 'Kein Video auf Steam oder Archive.org gefunden. Versuche einen anderen Namen (auf Englisch, „trailer“, „gameplay“…) oder „Video vom PC…“.', 'No se encontró ningún vídeo en Steam ni en Archive.org. Prueba otro nombre (en inglés, «trailer», «gameplay»…) o «Vídeo del PC…».', 'Nenhum vídeo encontrado na Steam nem no Archive.org. Tente outro nome (em inglês, “trailer”, “gameplay”…) ou “Vídeo do PC…”.', 'Nessun video trovato su Steam né su Archive.org. Prova un altro nome (in inglese, «trailer», «gameplay»…) o «Video dal PC…».'],
  'Aucune image de ce type. Essaie l’onglet « Tout » ou un autre résultat.': ['No image of this type. Try the “All” tab or another result.', 'Kein Bild dieser Art. Versuche den Reiter „Alle“ oder ein anderes Ergebnis.', 'Ninguna imagen de este tipo. Prueba la pestaña «Todo» u otro resultado.', 'Nenhuma imagem deste tipo. Tente a aba “Tudo” ou outro resultado.', 'Nessuna immagine di questo tipo. Prova la scheda «Tutto» o un altro risultato.'],
  'Rien trouvé. Essaie un autre nom, en anglais par exemple, ou Google Images.': ['Nothing found. Try another name, or Google Images.', 'Nichts gefunden. Versuche einen anderen Namen, zum Beispiel auf Englisch, oder die Google-Bildersuche.', 'No se encontró nada. Prueba otro nombre, en inglés por ejemplo, o Google Imágenes.', 'Nada encontrado. Tente outro nome, em inglês por exemplo, ou o Google Imagens.', 'Non è stato trovato nulla. Prova un altro nome, in inglese per esempio, o Google Immagini.'],
  'Sélectionnée': ['Selected', 'Ausgewählt', 'Seleccionada', 'Selecionada', 'Selezionata'],
  'aperçu': ['preview', 'Vorschau', 'vista previa', 'prévia', 'anteprima'],
  'Image ajoutée. Enregistre pour l’envoyer sur la console.': ['Image added. Save to send it to the console.', 'Bild hinzugefügt. Speichere, um es auf die Konsole zu senden.', 'Imagen añadida. Guarda para enviarla a la consola.', 'Imagem adicionada. Salve para enviá-la ao console.', 'Immagine aggiunta. Salva per inviarla alla console.'],

  // --- Types d'images et sources (renvoyés par le serveur) ---
  'Hero': ['Hero', 'Hero', 'Hero', 'Hero', 'Hero'],
  'Grille': ['Grid', 'Raster', 'Cuadrícula', 'Grade', 'Griglia'],
  'Icône': ['Icon', 'Symbol', 'Icono', 'Ícone', 'Icona'],
  'Jaquette': ['Box art', 'Cover', 'Carátula', 'Capa', 'Copertina'],
  'Bannière': ['Banner', 'Banner', 'Banner', 'Banner', 'Banner'],
  'Capture': ['Screenshot', 'Screenshot', 'Captura', 'Captura de tela', 'Schermata'],
  'Écran titre': ['Title screen', 'Titelbildschirm', 'Pantalla de título', 'Tela de título', 'Schermata del titolo'],
  'Bande-annonce': ['Trailer', 'Trailer', 'Tráiler', 'Trailer', 'Trailer'],
  'Ma vidéo': ['My video', 'Mein Video', 'Mi vídeo', 'Meu vídeo', 'Il mio video'],
  'Mon image': ['My image', 'Mein Bild', 'Mi imagen', 'Minha imagem', 'La mia immagine'],
  'Déjà préparée': ['Already prepared', 'Bereits vorbereitet', 'Ya preparado', 'Já preparado', 'Già preparato'],
  'Perso': ['Custom', 'Eigenes', 'Propio', 'Próprio', 'Personale'],
  'Wikipédia': ['Wikipedia', 'Wikipedia', 'Wikipedia', 'Wikipédia', 'Wikipedia'],
  'Wikipédia (anglais)': ['Wikipedia', 'Wikipedia (Englisch)', 'Wikipedia (inglés)', 'Wikipédia (inglês)', 'Wikipedia (inglese)'],

  // --- Vidéo ---
  'Pas d\'aperçu direct pour cette vidéo : prépare un extrait pour la voir dans la case Vidéo.': ['No direct preview for this video: prepare a clip to see it in the Video box.', 'Keine direkte Vorschau für dieses Video: Bereite einen Ausschnitt vor, um ihn im Feld Video zu sehen.', 'No hay vista previa directa de este vídeo: prepara un fragmento para verlo en la casilla Vídeo.', 'Sem prévia direta para este vídeo: prepare um trecho para vê-lo no quadro Vídeo.', 'Nessuna anteprima diretta per questo video: prepara una clip per vederla nel riquadro Video.'],
  'Début de l\'extrait': ['Clip start', 'Beginn des Ausschnitts', 'Inicio del fragmento', 'Início do trecho', 'Inizio della clip'],
  '(extrait de 30 s)': ['(30 s clip)', '(30-s-Ausschnitt)', '(fragmento de 30 s)', '(trecho de 30 s)', '(clip di 30 s)'],
  '0 ou 1:30': ['0 or 1:30', '0 oder 1:30', '0 o 1:30', '0 ou 1:30', '0 o 1:30'],
  'Début = position de l\'aperçu': ['Start = preview position', 'Beginn = Position der Vorschau', 'Inicio = posición de la vista previa', 'Início = posição da prévia', 'Inizio = posizione dell’anteprima'],
  'Retirer les bandes noires': ['Remove black bars', 'Schwarze Balken entfernen', 'Quitar las bandas negras', 'Remover as faixas pretas', 'Rimuovi le bande nere'],
  'Préparer la vidéo': ['Prepare the video', 'Video vorbereiten', 'Preparar el vídeo', 'Preparar o vídeo', 'Prepara il video'],
  'Préparation… (quelques secondes à une minute)': ['Preparing… (a few seconds to a minute)', 'Wird vorbereitet… (einige Sekunden bis eine Minute)', 'Preparando… (de unos segundos a un minuto)', 'Preparando… (de alguns segundos a um minuto)', 'Preparazione… (da pochi secondi a un minuto)'],
  'Bandes retirées ({crop}).': ['Bars removed ({crop}).', 'Balken entfernt ({crop}).', 'Bandas quitadas ({crop}).', 'Faixas removidas ({crop}).', 'Bande rimosse ({crop}).'],
  'Aucune bande détectée.': ['No bars detected.', 'Keine Balken erkannt.', 'No se detectó ninguna banda.', 'Nenhuma faixa detectada.', 'Nessuna banda rilevata.'],
  'Prête : {size} Mo.': ['Ready: {size} MB.', 'Fertig: {size} MB.', 'Listo: {size} MB.', 'Pronto: {size} MB.', 'Pronto: {size} MB.'],
  'Vérifie l’aperçu dans la case Vidéo, puis enregistre.': ['Check the preview in the Video box, then save.', 'Prüfe die Vorschau im Feld Video und speichere dann.', 'Comprueba la vista previa en la casilla Vídeo y guarda.', 'Confira a prévia no quadro Vídeo e salve.', 'Controlla l’anteprima nel riquadro Video, poi salva.'],
  'Envoi de « {name} »…': ['Uploading “{name}”…', '„{name}“ wird gesendet…', 'Enviando «{name}»…', 'Enviando “{name}”…', 'Invio di «{name}»…'],
  'Vidéo déjà prête : enregistre pour l’envoyer sur la console.': ['Video already prepared: save to send it to the console.', 'Video bereits vorbereitet: Speichere, um es auf die Konsole zu senden.', 'Vídeo ya preparado: guarda para enviarlo a la consola.', 'Vídeo já preparado: salve para enviá-lo ao console.', 'Video già pronto: salva per inviarlo alla console.'],

  // --- Enregistrement, renommage, suppression ---
  '{n} modification(s) à enregistrer': ['{n} change(s) to save', '{n} Änderung(en) zu speichern', '{n} cambio(s) por guardar', '{n} alteração(ões) para salvar', '{n} modifica/che da salvare'],
  'Annuler': ['Cancel', 'Abbrechen', 'Cancelar', 'Cancelar', 'Annulla'],
  'Enregistrer sur la console': ['Save to the console', 'Auf der Konsole speichern', 'Guardar en la consola', 'Salvar no console', 'Salva sulla console'],
  'Envoi…': ['Sending…', 'Wird gesendet…', 'Enviando…', 'Enviando…', 'Invio…'],
  'Enregistré. Utilise « Recharger la console » pour voir le résultat.': ['Saved. Use “Reload the console” to see the result.', 'Gespeichert. Nutze „Konsole neu laden“, um das Ergebnis zu sehen.', 'Guardado. Usa «Recargar la consola» para ver el resultado.', 'Salvo. Use “Recarregar o console” para ver o resultado.', 'Salvato. Usa «Ricarica la console» per vedere il risultato.'],
  'Enregistré sur la carte SD.': ['Saved to the SD card.', 'Auf der SD-Karte gespeichert.', 'Guardado en la tarjeta SD.', 'Salvo no cartão SD.', 'Salvato sulla scheda SD.'],
  'Jeu renommé.': ['Game renamed.', 'Spiel umbenannt.', 'Juego renombrado.', 'Jogo renomeado.', 'Gioco rinominato.'],
  'Jeu renommé avec ses sauvegardes ({n} fichier(s)).': ['Game renamed along with its saves ({n} file(s)).', 'Spiel samt Spielständen umbenannt ({n} Datei(en)).', 'Juego renombrado junto con sus partidas guardadas ({n} archivo(s)).', 'Jogo renomeado junto com os saves ({n} arquivo(s)).', 'Gioco rinominato insieme ai salvataggi ({n} file).'],
  'Renommer le jeu': ['Rename the game', 'Spiel umbenennen', 'Renombrar el juego', 'Renomear o jogo', 'Rinomina il gioco'],
  'Renommer': ['Rename', 'Umbenennen', 'Renombrar', 'Renomear', 'Rinomina'],
  'Sur ce système, le fichier doit garder son nom exact (« {file} ») pour que le jeu démarre : seul le nom affiché sur la console change.': ['On this system, the file must keep its exact name (“{file}”) for the game to start: only the name shown on the console changes.', 'Auf diesem System muss die Datei ihren genauen Namen („{file}“) behalten, damit das Spiel startet: Nur der auf der Konsole angezeigte Name ändert sich.', 'En este sistema, el archivo debe conservar su nombre exacto («{file}») para que el juego arranque: solo cambia el nombre que muestra la consola.', 'Neste sistema, o arquivo precisa manter o nome exato (“{file}”) para o jogo iniciar: só o nome exibido no console muda.', 'Su questo sistema il file deve mantenere il nome esatto («{file}») perché il gioco si avvii: cambia solo il nome mostrato sulla console.'],
  'Renomme le fichier « {file} » (l’extension {ext} est conservée) et met à jour la liste des jeux et PortMaster.': ['Renames the file “{file}” (the {ext} extension is kept) and updates the game list and PortMaster.', 'Benennt die Datei „{file}“ um (die Endung {ext} bleibt erhalten) und aktualisiert die Spieleliste und PortMaster.', 'Renombra el archivo «{file}» (se conserva la extensión {ext}) y actualiza la lista de juegos y PortMaster.', 'Renomeia o arquivo “{file}” (a extensão {ext} é mantida) e atualiza a lista de jogos e o PortMaster.', 'Rinomina il file «{file}» (l’estensione {ext} viene mantenuta) e aggiorna l’elenco dei giochi e PortMaster.'],
  'Renomme le fichier « {file} » (l’extension {ext} est conservée), ses images et ses sauvegardes, et met à jour la liste des jeux.': ['Renames the file “{file}” (the {ext} extension is kept), its images and its saves, and updates the game list.', 'Benennt die Datei „{file}“ (die Endung {ext} bleibt erhalten), ihre Bilder und Spielstände um und aktualisiert die Spieleliste.', 'Renombra el archivo «{file}» (se conserva la extensión {ext}), sus imágenes y sus partidas guardadas, y actualiza la lista de juegos.', 'Renomeia o arquivo “{file}” (a extensão {ext} é mantida), as imagens e os saves, e atualiza a lista de jogos.', 'Rinomina il file «{file}» (l’estensione {ext} viene mantenuta), le sue immagini e i salvataggi, e aggiorna l’elenco dei giochi.'],
  'Supprimer le jeu': ['Delete the game', 'Spiel löschen', 'Eliminar el juego', 'Excluir o jogo', 'Elimina il gioco'],
  'Supprimer « {name} »': ['Delete “{name}”', '„{name}“ löschen', 'Eliminar «{name}»', 'Excluir “{name}”', 'Elimina «{name}»'],
  'Suppression définitive': ['Permanent deletion', 'Endgültiges Löschen', 'Eliminación definitiva', 'Exclusão definitiva', 'Eliminazione definitiva'],
  'sur la console : elle ne peut pas être annulée.': ['on the console: it cannot be undone.', 'auf der Konsole: Dies kann nicht rückgängig gemacht werden.', 'en la consola: no se puede deshacer.', 'no console: não pode ser desfeita.', 'sulla console: non può essere annullata.'],
  'Images et vidéo': ['Images and video', 'Bilder und Video', 'Imágenes y vídeo', 'Imagens e vídeo', 'Immagini e video'],
  'Supprimer aussi le dossier du port : {folders}': ['Also delete the port folder: {folders}', 'Auch den Port-Ordner löschen: {folders}', 'Eliminar también la carpeta del port: {folders}', 'Excluir também a pasta do port: {folders}', 'Elimina anche la cartella del port: {folders}'],
  'Supprimer aussi les sauvegardes ({n} fichier(s))': ['Also delete the saves ({n} file(s))', 'Auch die Spielstände löschen ({n} Datei(en))', 'Eliminar también las partidas guardadas ({n} archivo(s))', 'Excluir também os saves ({n} arquivo(s))', 'Elimina anche i salvataggi ({n} file)'],
  'Supprimer définitivement': ['Delete permanently', 'Endgültig löschen', 'Eliminar definitivamente', 'Excluir definitivamente', 'Elimina definitivamente'],
  '« {name} » supprimé ({n} fichier(s)).': ['“{name}” deleted ({n} file(s)).', '„{name}“ gelöscht ({n} Datei(en)).', '«{name}» eliminado ({n} archivo(s)).', '“{name}” excluído ({n} arquivo(s)).', '«{name}» eliminato ({n} file).'],
  '« {name} » supprimé ({n} fichier(s) et le dossier {folders}).': ['“{name}” deleted ({n} file(s) and the {folders} folder).', '„{name}“ gelöscht ({n} Datei(en) und der Ordner {folders}).', '«{name}» eliminado ({n} archivo(s) y la carpeta {folders}).', '“{name}” excluído ({n} arquivo(s) e a pasta {folders}).', '«{name}» eliminato ({n} file e la cartella {folders}).'],
  '… et {n} autre(s)': ['… and {n} more', '… und {n} weitere', '… y {n} más', '… e mais {n}', '… e altri {n}'],

  // --- Envoi de fichiers ---
  'Envoi vers {target} · fichier {i}/{n} : {file}': ['Sending to {target} · file {i}/{n}: {file}', 'Senden an {target} · Datei {i}/{n}: {file}', 'Enviando a {target} · archivo {i}/{n}: {file}', 'Enviando para {target} · arquivo {i}/{n}: {file}', 'Invio verso {target} · file {i}/{n}: {file}'],
  'reste environ {time}': ['about {time} left', 'noch etwa {time}', 'quedan unos {time}', 'faltam cerca de {time}', 'circa {time} rimanenti'],
  'Erreur {n}': ['Error {n}', 'Fehler {n}', 'Error {n}', 'Erro {n}', 'Errore {n}'],
  'Connexion interrompue pendant l’envoi.': ['Connection lost during the upload.', 'Verbindung während des Sendens unterbrochen.', 'Conexión interrumpida durante el envío.', 'Conexão interrompida durante o envio.', 'Connessione interrotta durante l’invio.'],
  'Envoi annulé.': ['Upload cancelled.', 'Senden abgebrochen.', 'Envío cancelado.', 'Envio cancelado.', 'Invio annullato.'],
  'Un envoi est déjà en cours.': ['An upload is already in progress.', 'Es läuft bereits ein Sendevorgang.', 'Ya hay un envío en curso.', 'Já há um envio em andamento.', 'C’è già un invio in corso.'],
  'Choisis d’abord un système à gauche.': ['Pick a system on the left first.', 'Wähle zuerst links ein System.', 'Primero elige un sistema a la izquierda.', 'Escolha primeiro um sistema à esquerda.', 'Scegli prima un sistema a sinistra.'],
  'Lecture des fichiers impossible : {error}': ['Cannot read the files: {error}', 'Dateien können nicht gelesen werden: {error}', 'No se pueden leer los archivos: {error}', 'Não foi possível ler os arquivos: {error}', 'Impossibile leggere i file: {error}'],
  'Aucun fichier à envoyer.': ['No file to send.', 'Keine Datei zum Senden.', 'Ningún archivo que enviar.', 'Nenhum arquivo para enviar.', 'Nessun file da inviare.'],
  'Aucun fichier .sh n’est déposé à la racine : sans lui, le port n’apparaîtra pas dans la liste de la console.\n\nEnvoyer quand même ?': ['No .sh file was dropped at the top level: without it, the port won’t appear in the console’s list.\n\nSend anyway?', 'Es wurde keine .sh-Datei auf oberster Ebene abgelegt: Ohne sie erscheint der Port nicht in der Liste der Konsole.\n\nTrotzdem senden?', 'No se ha soltado ningún archivo .sh en la raíz: sin él, el port no aparecerá en la lista de la consola.\n\n¿Enviar de todos modos?', 'Nenhum arquivo .sh foi solto na raiz: sem ele, o port não vai aparecer na lista do console.\n\nEnviar mesmo assim?', 'Nessun file .sh è stato rilasciato nella cartella principale: senza di esso, il port non comparirà nell’elenco della console.\n\nInviare comunque?'],
  'Ces fichiers ressemblent à un port PortMaster, mais le système choisi est « {system} ».\n\nEnvoyer quand même dans {system} ?': ['These files look like a PortMaster port, but the selected system is “{system}”.\n\nSend to {system} anyway?', 'Diese Dateien sehen nach einem PortMaster-Port aus, aber das gewählte System ist „{system}“.\n\nTrotzdem nach {system} senden?', 'Estos archivos parecen un port de PortMaster, pero el sistema elegido es «{system}».\n\n¿Enviar a {system} de todos modos?', 'Estes arquivos parecem um port do PortMaster, mas o sistema escolhido é “{system}”.\n\nEnviar para {system} mesmo assim?', 'Questi file sembrano un port di PortMaster, ma il sistema scelto è «{system}».\n\nInviare comunque in {system}?'],
  '{n} fichier(s) existent déjà sur la console :': ['{n} file(s) already exist on the console:', '{n} Datei(en) existieren bereits auf der Konsole:', '{n} archivo(s) ya existen en la consola:', '{n} arquivo(s) já existem no console:', '{n} file esistono già sulla console:'],
  '{n} élément(s) existent déjà :': ['{n} item(s) already exist:', '{n} Element(e) existieren bereits:', '{n} elemento(s) ya existen:', '{n} item(ns) já existem:', '{n} elemento/i esistono già:'],
  'OK = les remplacer · Annuler = ne pas les envoyer': ['OK = replace them · Cancel = don’t send them', 'OK = ersetzen · Abbrechen = nicht senden', 'Aceptar = reemplazarlos · Cancelar = no enviarlos', 'OK = substituí-los · Cancelar = não enviá-los', 'OK = sostituirli · Annulla = non inviarli'],
  'Rien de nouveau à envoyer.': ['Nothing new to send.', 'Nichts Neues zu senden.', 'Nada nuevo que enviar.', 'Nada de novo para enviar.', 'Niente di nuovo da inviare.'],
  'Pense à « Recharger la console » pour les voir dessus.': ['Remember to “Reload the console” to see them there.', 'Denk daran, die „Konsole neu zu laden“, um sie dort zu sehen.', 'Recuerda «Recargar la consola» para verlos en ella.', 'Lembre-se de “Recarregar o console” para vê-los nele.', 'Ricordati di «Ricaricare la console» per vederli.'],
  '({sent}/{n} fichier(s) envoyés)': ['({sent}/{n} file(s) sent)', '({sent}/{n} Datei(en) gesendet)', '({sent}/{n} archivo(s) enviados)', '({sent}/{n} arquivo(s) enviados)', '({sent}/{n} file inviati)'],
  '{n} fichier(s) envoyé(s) dans {system}.': ['{n} file(s) sent to {system}.', '{n} Datei(en) an {system} gesendet.', '{n} archivo(s) enviados a {system}.', '{n} arquivo(s) enviados para {system}.', '{n} file inviati in {system}.'],
  '{n} fichier(s) envoyé(s).': ['{n} file(s) sent.', '{n} Datei(en) gesendet.', '{n} archivo(s) enviados.', '{n} arquivo(s) enviados.', '{n} file inviati.'],
  'Déposer dans « {system} »': ['Drop into “{system}”', 'In „{system}“ ablegen', 'Soltar en «{system}»', 'Soltar em “{system}”', 'Rilascia in «{system}»'],
  'le fichier .sh et son dossier': ['the .sh file and its folder', 'die .sh-Datei und ihr Ordner', 'el archivo .sh y su carpeta', 'o arquivo .sh e a pasta dele', 'il file .sh e la sua cartella'],
  'la carte': ['the card', 'die Karte', 'la tarjeta', 'o cartão', 'la scheda'],

  // --- Explorateur de fichiers ---
  'Fichiers de la console': ['Console files', 'Dateien der Konsole', 'Archivos de la consola', 'Arquivos do console', 'File della console'],
  'Fermer': ['Close', 'Schließen', 'Cerrar', 'Fechar', 'Chiudi'],
  'Dossier parent (Retour arrière)': ['Parent folder (Backspace)', 'Übergeordneter Ordner (Rücktaste)', 'Carpeta superior (Retroceso)', 'Pasta superior (Backspace)', 'Cartella superiore (Backspace)'],
  'Relire ce dossier': ['Reload this folder', 'Diesen Ordner neu laden', 'Volver a leer esta carpeta', 'Recarregar esta pasta', 'Ricarica questa cartella'],
  'Nouveau dossier': ['New folder', 'Neuer Ordner', 'Nueva carpeta', 'Nova pasta', 'Nuova cartella'],
  'Ajouter des fichiers…': ['Add files…', 'Dateien hinzufügen…', 'Añadir archivos…', 'Adicionar arquivos…', 'Aggiungi file…'],
  'Ajouter un dossier…': ['Add a folder…', 'Ordner hinzufügen…', 'Añadir una carpeta…', 'Adicionar uma pasta…', 'Aggiungi una cartella…'],
  'Afficher (Entrée)': ['Open (Enter)', 'Öffnen (Eingabe)', 'Abrir (Intro)', 'Abrir (Enter)', 'Apri (Invio)'],
  'Ouvrir': ['Open', 'Öffnen', 'Abrir', 'Abrir', 'Apri'],
  'Copier sur le PC': ['Copy to the PC', 'Auf den PC kopieren', 'Copiar al PC', 'Copiar para o PC', 'Copia sul PC'],
  'Télécharger': ['Download', 'Herunterladen', 'Descargar', 'Baixar', 'Scarica'],
  'Renommer (F2)': ['Rename (F2)', 'Umbenennen (F2)', 'Renombrar (F2)', 'Renomear (F2)', 'Rinomina (F2)'],
  'Supprimer (Suppr)': ['Delete (Del)', 'Löschen (Entf)', 'Eliminar (Supr)', 'Excluir (Del)', 'Elimina (Canc)'],
  'Supprimer': ['Delete', 'Löschen', 'Eliminar', 'Excluir', 'Elimina'],
  'Glisse des fichiers ou des dossiers ici pour les copier dans ce dossier.': ['Drop files or folders here to copy them into this folder.', 'Ziehe Dateien oder Ordner hierher, um sie in diesen Ordner zu kopieren.', 'Arrastra archivos o carpetas aquí para copiarlos en esta carpeta.', 'Arraste arquivos ou pastas para cá para copiá-los nesta pasta.', 'Trascina qui file o cartelle per copiarli in questa cartella.'],
  'Déposer dans ce dossier': ['Drop into this folder', 'In diesem Ordner ablegen', 'Soltar en esta carpeta', 'Soltar nesta pasta', 'Rilascia in questa cartella'],
  'Enregistrer': ['Save', 'Speichern', 'Guardar', 'Salvar', 'Salva'],
  'Carte': ['Card', 'Karte', 'Tarjeta', 'Cartão', 'Scheda'],
  'Dossier vide': ['Empty folder', 'Leerer Ordner', 'Carpeta vacía', 'Pasta vazia', 'Cartella vuota'],
  '{dirs} dossier(s), {files} fichier(s), {size}': ['{dirs} folder(s), {files} file(s), {size}', '{dirs} Ordner, {files} Datei(en), {size}', '{dirs} carpeta(s), {files} archivo(s), {size}', '{dirs} pasta(s), {files} arquivo(s), {size}', '{dirs} cartella/e, {files} file, {size}'],
  '{n} sélectionné(s)': ['{n} selected', '{n} ausgewählt', '{n} seleccionado(s)', '{n} selecionado(s)', '{n} selezionato/i'],
  'Ce fichier ne peut pas être affiché ici. Utilise « Télécharger » pour le copier sur le PC.': ['This file can’t be shown here. Use “Download” to copy it to the PC.', 'Diese Datei kann hier nicht angezeigt werden. Nutze „Herunterladen“, um sie auf den PC zu kopieren.', 'Este archivo no se puede mostrar aquí. Usa «Descargar» para copiarlo al PC.', 'Este arquivo não pode ser exibido aqui. Use “Baixar” para copiá-lo para o PC.', 'Questo file non può essere mostrato qui. Usa «Scarica» per copiarlo sul PC.'],
  'Fichier enregistré sur la console.': ['File saved on the console.', 'Datei auf der Konsole gespeichert.', 'Archivo guardado en la consola.', 'Arquivo salvo no console.', 'File salvato sulla console.'],
  'Nouveau nom pour « {name} » :': ['New name for “{name}”:', 'Neuer Name für „{name}“:', 'Nuevo nombre para «{name}»:', 'Novo nome para “{name}”:', 'Nuovo nome per «{name}»:'],
  'Les dossiers sont supprimés avec tout leur contenu.': ['Folders are deleted with all their contents.', 'Ordner werden mit ihrem gesamten Inhalt gelöscht.', 'Las carpetas se eliminan con todo su contenido.', 'As pastas são excluídas com todo o conteúdo.', 'Le cartelle vengono eliminate con tutto il loro contenuto.'],
  'Supprimer définitivement {n} élément(s) de la console ?': ['Permanently delete {n} item(s) from the console?', '{n} Element(e) endgültig von der Konsole löschen?', '¿Eliminar definitivamente {n} elemento(s) de la consola?', 'Excluir definitivamente {n} item(ns) do console?', 'Eliminare definitivamente {n} elemento/i dalla console?'],
  'Cette action ne peut pas être annulée.': ['This cannot be undone.', 'Dies kann nicht rückgängig gemacht werden.', 'Esta acción no se puede deshacer.', 'Esta ação não pode ser desfeita.', 'Questa azione non può essere annullata.'],
  '{n} élément(s) supprimé(s).': ['{n} item(s) deleted.', '{n} Element(e) gelöscht.', '{n} elemento(s) eliminado(s).', '{n} item(ns) excluído(s).', '{n} elemento/i eliminato/i.'],
  'Nom du nouveau dossier :': ['Name of the new folder:', 'Name des neuen Ordners:', 'Nombre de la nueva carpeta:', 'Nome da nova pasta:', 'Nome della nuova cartella:'],

  // --- Paramètres ---
  'Langue': ['Language', 'Sprache', 'Idioma', 'Idioma', 'Lingua'],
  'Consoles': ['Consoles', 'Konsolen', 'Consolas', 'Consoles', 'Console'],
  'Sources d\'images': ['Image sources', 'Bildquellen', 'Fuentes de imágenes', 'Fontes de imagens', 'Fonti delle immagini'],
  'Ajouter une console': ['Add a console', 'Konsole hinzufügen', 'Añadir una consola', 'Adicionar um console', 'Aggiungi una console'],
  'Nom de la console': ['Console name', 'Name der Konsole', 'Nombre de la consola', 'Nome do console', 'Nome della console'],
  'Ex. : RG35XX Plus': ['e.g. RG35XX Plus', 'z. B. RG35XX Plus', 'Ej.: RG35XX Plus', 'Ex.: RG35XX Plus', 'Es.: RG35XX Plus'],
  'Système': ['System', 'System', 'Sistema', 'Sistema', 'Sistema'],
  'Se connecter à la console pour reconnaître son système': ['Connect to the console to identify its system', 'Mit der Konsole verbinden, um ihr System zu erkennen', 'Conectarse a la consola para reconocer su sistema', 'Conectar ao console para reconhecer o sistema', 'Connettersi alla console per riconoscerne il sistema'],
  'Détecter': ['Detect', 'Erkennen', 'Detectar', 'Detectar', 'Rileva'],
  'Connexion': ['Connection', 'Verbindung', 'Conexión', 'Conexão', 'Connessione'],
  'Carte SD branchée au PC': ['SD card plugged into the PC', 'SD-Karte am PC', 'Tarjeta SD conectada al PC', 'Cartão SD conectado ao PC', 'Scheda SD collegata al PC'],
  'Adresse IP': ['IP address', 'IP-Adresse', 'Dirección IP', 'Endereço IP', 'Indirizzo IP'],
  'Utilisateur': ['User', 'Benutzer', 'Usuario', 'Usuário', 'Utente'],
  'Mot de passe': ['Password', 'Passwort', 'Contraseña', 'Senha', 'Password'],
  'Clé SSH': ['SSH key', 'SSH-Schlüssel', 'Clave SSH', 'Chave SSH', 'Chiave SSH'],
  '(facultatif)': ['(optional)', '(optional)', '(opcional)', '(opcional)', '(facoltativo)'],
  'Options avancées': ['Advanced options', 'Erweiterte Optionen', 'Opciones avanzadas', 'Opções avançadas', 'Opzioni avanzate'],
  'Port SSH': ['SSH port', 'SSH-Port', 'Puerto SSH', 'Porta SSH', 'Porta SSH'],
  'Dossier des ROMs sur la console': ['ROMs folder on the console', 'ROM-Ordner auf der Konsole', 'Carpeta de ROMs en la consola', 'Pasta de ROMs no console', 'Cartella delle ROM sulla console'],
  'Commande de rechargement': ['Reload command', 'Neulade-Befehl', 'Comando de recarga', 'Comando de recarga', 'Comando di ricarica'],
  'Dossier des ROMs sur la carte SD': ['ROMs folder on the SD card', 'ROM-Ordner auf der SD-Karte', 'Carpeta de ROMs en la tarjeta SD', 'Pasta de ROMs no cartão SD', 'Cartella delle ROM sulla scheda SD'],
  'Tester la connexion': ['Test the connection', 'Verbindung testen', 'Probar la conexión', 'Testar a conexão', 'Prova la connessione'],
  'Supprimer cette console': ['Remove this console', 'Diese Konsole entfernen', 'Quitar esta consola', 'Remover este console', 'Rimuovi questa console'],
  'Clé API SteamGridDB': ['SteamGridDB API key', 'SteamGridDB-API-Schlüssel', 'Clave API de SteamGridDB', 'Chave de API do SteamGridDB', 'Chiave API di SteamGridDB'],
  'Tester la clé': ['Test the key', 'Schlüssel testen', 'Probar la clave', 'Testar a chave', 'Prova la chiave'],
  'Steam, Libretro, Wikipédia et Archive.org fonctionnent sans compte.': ['Steam, Libretro, Wikipedia and Archive.org work without an account.', 'Steam, Libretro, Wikipedia und Archive.org funktionieren ohne Konto.', 'Steam, Libretro, Wikipedia y Archive.org funcionan sin cuenta.', 'Steam, Libretro, Wikipédia e Archive.org funcionam sem conta.', 'Steam, Libretro, Wikipedia e Archive.org funzionano senza account.'],
  'Cache': ['Cache', 'Cache', 'Caché', 'Cache', 'Cache'],
  'Vider le cache': ['Clear the cache', 'Cache leeren', 'Vaciar la caché', 'Limpar o cache', 'Svuota la cache'],
  'Icônes de systèmes : thème': ['System icons: theme', 'Systemsymbole: Theme', 'Iconos de sistemas: tema', 'Ícones de sistemas: tema', 'Icone dei sistemi: tema'],
  'de jovemlcxx (CC BY-NC-SA 4.0), réduites pour RetroScrap.': ['by jovemlcxx (CC BY-NC-SA 4.0), resized for RetroScrap.', 'von jovemlcxx (CC BY-NC-SA 4.0), für RetroScrap verkleinert.', 'de jovemlcxx (CC BY-NC-SA 4.0), reducidos para RetroScrap.', 'de jovemlcxx (CC BY-NC-SA 4.0), reduzidos para o RetroScrap.', 'di jovemlcxx (CC BY-NC-SA 4.0), ridotte per RetroScrap.'],
  'Largeur maximale des images envoyées (px, 0 = pas de limite)': ['Maximum width of uploaded images (px, 0 = no limit)', 'Maximale Breite gesendeter Bilder (px, 0 = keine Grenze)', 'Ancho máximo de las imágenes enviadas (px, 0 = sin límite)', 'Largura máxima das imagens enviadas (px, 0 = sem limite)', 'Larghezza massima delle immagini inviate (px, 0 = nessun limite)'],
  'Images': ['Images', 'Bilder', 'Imágenes', 'Imagens', 'Immagini'],
  'Vidéos': ['Videos', 'Videos', 'Vídeos', 'Vídeos', 'Video'],
  'les fichiers les moins utilisés sont supprimés automatiquement au-delà.': ['the least used files are deleted automatically beyond that.', 'darüber hinaus werden die am wenigsten genutzten Dateien automatisch gelöscht.', 'por encima, se eliminan automáticamente los archivos menos usados.', 'acima disso, os arquivos menos usados são excluídos automaticamente.', 'oltre questo limite, i file meno usati vengono eliminati automaticamente.'],
  'Vider le cache ? Les images et vidéos déjà téléchargées ou préparées seront supprimées du PC (rien n’est effacé sur les consoles).': ['Clear the cache? Images and videos already downloaded or prepared will be deleted from the PC (nothing is erased on the consoles).', 'Cache leeren? Bereits heruntergeladene oder vorbereitete Bilder und Videos werden vom PC gelöscht (auf den Konsolen wird nichts gelöscht).', '¿Vaciar la caché? Las imágenes y vídeos ya descargados o preparados se eliminarán del PC (no se borra nada en las consolas).', 'Limpar o cache? As imagens e vídeos já baixados ou preparados serão excluídos do PC (nada é apagado nos consoles).', 'Svuotare la cache? Le immagini e i video già scaricati o preparati verranno eliminati dal PC (nulla viene cancellato sulle console).'],
  'Cache vidé.': ['Cache cleared.', 'Cache geleert.', 'Caché vaciada.', 'Cache limpo.', 'Cache svuotata.'],
  'Sans nom': ['Unnamed', 'Ohne Namen', 'Sin nombre', 'Sem nome', 'Senza nome'],
  'IP à renseigner': ['IP needed', 'IP fehlt', 'falta la IP', 'IP a informar', 'IP da inserire'],
  '(enregistré)': ['(saved)', '(gespeichert)', '(guardada)', '(salva)', '(salvata)'],
  '(enregistrée)': ['(saved)', '(gespeichert)', '(guardada)', '(salva)', '(salvata)'],
  'À saisir': ['Required', 'Erforderlich', 'Obligatorio', 'Obrigatório', 'Da inserire'],
  'Par défaut sur {os} : {hint}': ['Default on {os}: {hint}', 'Standard bei {os}: {hint}', 'Por defecto en {os}: {hint}', 'Padrão no {os}: {hint}', 'Predefinita su {os}: {hint}'],
  'Indique d’abord l’adresse IP de la console.': ['Enter the console’s IP address first.', 'Gib zuerst die IP-Adresse der Konsole ein.', 'Indica primero la dirección IP de la consola.', 'Informe primeiro o endereço IP do console.', 'Inserisci prima l’indirizzo IP della console.'],
  'Système à détecter': ['System to detect', 'System noch zu erkennen', 'Sistema por detectar', 'Sistema a detectar', 'Sistema da rilevare'],
  'À détecter automatiquement': ['Detect automatically', 'Automatisch erkennen', 'Detectar automáticamente', 'Detectar automaticamente', 'Rileva automaticamente'],
  'Supprimer la console « {name} » de RetroScrap ? Rien n’est effacé sur la console.': ['Remove the console “{name}” from RetroScrap? Nothing is erased on the console.', 'Die Konsole „{name}“ aus RetroScrap entfernen? Auf der Konsole wird nichts gelöscht.', '¿Quitar la consola «{name}» de RetroScrap? No se borra nada en la consola.', 'Remover o console “{name}” do RetroScrap? Nada é apagado no console.', 'Rimuovere la console «{name}» da RetroScrap? Sulla console non viene cancellato nulla.'],
  'Console supprimée.': ['Console removed.', 'Konsole entfernt.', 'Consola quitada.', 'Console removido.', 'Console rimossa.'],
  'Paramètres enregistrés.': ['Settings saved.', 'Einstellungen gespeichert.', 'Ajustes guardados.', 'Configurações salvas.', 'Impostazioni salvate.'],

  // --- Scrap automatique ---
  'Scrap auto': ['Auto scrape', 'Auto-Scrape', 'Scrap automático', 'Scrap automático', 'Scrape automatico'],
  'Récupère tout seul les images, logos, vidéos et descriptions qui manquent': ['Finds missing images, logos, videos and descriptions on its own', 'Holt fehlende Bilder, Logos, Videos und Beschreibungen von allein', 'Consigue solo las imágenes, logos, vídeos y descripciones que faltan', 'Busca sozinho as imagens, logos, vídeos e descrições que faltam', 'Recupera da solo immagini, loghi, video e descrizioni mancanti'],
  'Voir l\'avancement du scrap automatique': ['See the progress of the auto scrape', 'Fortschritt des Auto-Scrape ansehen', 'Ver el progreso del scrap automático', 'Ver o andamento do scrap automático', 'Vedi l’avanzamento dello scrape automatico'],
  '{n} jeu(x) incomplet(s)': ['{n} incomplete game(s)', '{n} unvollständige(s) Spiel(e)', '{n} juego(s) incompleto(s)', '{n} jogo(s) incompleto(s)', '{n} gioco/hi incompleto/i'],
  'rien ne manque ici': ['nothing missing here', 'hier fehlt nichts', 'aquí no falta nada', 'nada falta aqui', 'qui non manca nulla'],
  'Complète tout seul les jeux incomplets. Ce qui existe déjà n\'est jamais remplacé.': ['Completes your games on its own. What’s already there is never replaced.', 'Vervollständigt deine Spiele von allein. Vorhandenes wird nie ersetzt.', 'Completa los juegos por ti. Lo que ya existe nunca se reemplaza.', 'Completa os jogos sozinho. O que já existe nunca é substituído.', 'Completa i giochi da solo. Ciò che esiste già non viene mai sostituito.'],
  'Que faut-il récupérer ?': ['What should it get?', 'Was soll geholt werden?', '¿Qué hay que conseguir?', 'O que buscar?', 'Cosa recuperare?'],
  'plus long': ['takes longer', 'dauert länger', 'tarda más', 'mais demorado', 'più lento'],
  'Quel type d\'image préfères-tu ?': ['Which kind of image do you prefer?', 'Welche Art von Bild bevorzugst du?', '¿Qué tipo de imagen prefieres?', 'Que tipo de imagem você prefere?', 'Che tipo di immagine preferisci?'],
  'Capture du jeu': ['Gameplay', 'Spielszene', 'Captura del juego', 'Captura do jogo', 'Schermata di gioco'],
  'Prise pendant une partie': ['Taken while playing', 'Während des Spielens aufgenommen', 'Tomada durante una partida', 'Tirada durante uma partida', 'Presa durante una partita'],
  'Le premier écran du jeu': ['The game’s first screen', 'Der erste Bildschirm des Spiels', 'La primera pantalla del juego', 'A primeira tela do jogo', 'La prima schermata del gioco'],
  'Pochette': ['Box art', 'Cover', 'Carátula', 'Capa', 'Copertina'],
  'La boîte du jeu': ['The game’s box', 'Die Spielverpackung', 'La caja del juego', 'A caixa do jogo', 'La scatola del gioco'],
  'Illustration': ['Artwork', 'Artwork', 'Ilustración', 'Ilustração', 'Illustrazione'],
  'Un visuel officiel du jeu': ['An official picture of the game', 'Ein offizielles Bild zum Spiel', 'Una imagen oficial del juego', 'Uma imagem oficial do jogo', 'Un’immagine ufficiale del gioco'],
  'S\'il est introuvable, prendre un autre type d\'image': ['If it can’t be found, use another kind of image', 'Falls nicht gefunden, eine andere Art von Bild nehmen', 'Si no se encuentra, usar otro tipo de imagen', 'Se não for encontrada, usar outro tipo de imagem', 'Se non si trova, usare un altro tipo di immagine'],
  'Pour quels systèmes ?': ['For which systems?', 'Für welche Systeme?', '¿Para qué sistemas?', 'Para quais sistemas?', 'Per quali sistemi?'],
  'Tout sélectionner': ['Select all', 'Alle auswählen', 'Seleccionar todo', 'Selecionar tudo', 'Seleziona tutto'],
  'Seulement celui affiché': ['Only the current one', 'Nur das angezeigte', 'Solo el que se muestra', 'Só o que está aberto', 'Solo quello mostrato'],
  'Avec une clé SteamGridDB (gratuite), RetroScrap trouve beaucoup plus de logos.': ['With a (free) SteamGridDB key, RetroScrap finds many more logos.', 'Mit einem (kostenlosen) SteamGridDB-Schlüssel findet RetroScrap viel mehr Logos.', 'Con una clave de SteamGridDB (gratuita), RetroScrap encuentra muchos más logos.', 'Com uma chave do SteamGridDB (gratuita), o RetroScrap encontra muito mais logos.', 'Con una chiave SteamGridDB (gratuita), RetroScrap trova molti più loghi.'],
  'Ajouter la clé': ['Add the key', 'Schlüssel hinzufügen', 'Añadir la clave', 'Adicionar a chave', 'Aggiungi la chiave'],
  'Lancer': ['Start', 'Starten', 'Empezar', 'Iniciar', 'Avvia'],
  'Arrêter': ['Stop', 'Stoppen', 'Detener', 'Parar', 'Ferma'],
  'Continuer en arrière-plan': ['Keep going in the background', 'Im Hintergrund weitermachen', 'Seguir en segundo plano', 'Continuar em segundo plano', 'Continua in background'],
  'Nouveau scrap': ['New scrape', 'Neuer Scrape', 'Nuevo scrap', 'Novo scrap', 'Nuovo scrape'],
  'Choisis au moins un élément et un système.': ['Pick at least one item and one system.', 'Wähle mindestens ein Element und ein System.', 'Elige al menos un elemento y un sistema.', 'Escolha pelo menos um item e um sistema.', 'Scegli almeno un elemento e un sistema.'],
  '{games} jeu(x) à vérifier dans {systems} système(s)': ['{games} game(s) to check in {systems} system(s)', '{games} Spiel(e) in {systems} System(en) zu prüfen', '{games} juego(s) por revisar en {systems} sistema(s)', '{games} jogo(s) para verificar em {systems} sistema(s)', '{games} gioco/hi da controllare in {systems} sistema/i'],
  'Recherche des jeux…': ['Looking for games…', 'Spiele werden gesucht…', 'Buscando juegos…', 'Procurando jogos…', 'Ricerca dei giochi…'],
  'Recherche des jeux incomplets…': ['Looking for incomplete games…', 'Unvollständige Spiele werden gesucht…', 'Buscando juegos incompletos…', 'Procurando jogos incompletos…', 'Ricerca dei giochi incompleti…'],
  '{done} jeu(x) sur {total}': ['{done} of {total} game(s)', '{done} von {total} Spiel(en)', '{done} de {total} juego(s)', '{done} de {total} jogo(s)', '{done} di {total} gioco/hi'],
  'Images terminées. Dernières descriptions : {done} / {total}': ['Images done. Last descriptions: {done} / {total}', 'Bilder fertig. Letzte Beschreibungen: {done} / {total}', 'Imágenes listas. Últimas descripciones: {done} / {total}', 'Imagens prontas. Últimas descrições: {done} / {total}', 'Immagini finite. Ultime descrizioni: {done} / {total}'],
  'Descriptions {done} / {total}': ['Descriptions {done} / {total}', 'Beschreibungen {done} / {total}', 'Descripciones {done} / {total}', 'Descrições {done} / {total}', 'Descrizioni {done} / {total}'],
  'Terminé : {n} jeu(x) complété(s)': ['Done: {n} game(s) completed', 'Fertig: {n} Spiel(e) vervollständigt', 'Terminado: {n} juego(s) completado(s)', 'Concluído: {n} jogo(s) completado(s)', 'Finito: {n} gioco/hi completato/i'],
  'Arrêté : {n} jeu(x) complété(s)': ['Stopped: {n} game(s) completed', 'Gestoppt: {n} Spiel(e) vervollständigt', 'Detenido: {n} juego(s) completado(s)', 'Parado: {n} jogo(s) completado(s)', 'Fermato: {n} gioco/hi completato/i'],
  'Rien à faire : aucun jeu incomplet.': ['Nothing to do: no incomplete game.', 'Nichts zu tun: kein unvollständiges Spiel.', 'Nada que hacer: ningún juego incompleto.', 'Nada a fazer: nenhum jogo incompleto.', 'Niente da fare: nessun gioco incompleto.'],
  'Arrêt en cours…': ['Stopping…', 'Wird gestoppt…', 'Deteniendo…', 'Parando…', 'Arresto in corso…'],
  'Interrompu': ['Interrupted', 'Unterbrochen', 'Interrumpido', 'Interrompido', 'Interrotto'],
  'Terminé': ['Done', 'Fertig', 'Terminado', 'Concluído', 'Finito'],
  'en {time}': ['in {time}', 'in {time}', 'en {time}', 'em {time}', 'in {time}'],
  'Scrap auto terminé : {n} jeu(x) complété(s).': ['Auto scrape done: {n} game(s) completed.', 'Auto-Scrape fertig: {n} Spiel(e) vervollständigt.', 'Scrap automático terminado: {n} juego(s) completado(s).', 'Scrap automático concluído: {n} jogo(s) completado(s).', 'Scrape automatico finito: {n} gioco/hi completato/i.'],
  'Wikipédia limite le nombre de demandes : cette étape est plus lente. Tu peux l’arrêter, tout le reste est déjà enregistré.': ['Wikipedia limits the number of requests, so this step is slower. You can stop it: everything else is already saved.', 'Wikipedia begrenzt die Anzahl der Anfragen, daher ist dieser Schritt langsamer. Du kannst ihn stoppen: Alles andere ist schon gespeichert.', 'Wikipedia limita el número de peticiones, así que este paso es más lento. Puedes detenerlo: lo demás ya está guardado.', 'A Wikipédia limita o número de pedidos, então esta etapa é mais lenta. Você pode pará-la: o resto já está salvo.', 'Wikipedia limita il numero di richieste, quindi questo passaggio è più lento. Puoi fermarlo: tutto il resto è già salvato.'],
  '{complete} complets · {partial} en partie · {empty} introuvables': ['{complete} complete · {partial} partial · {empty} not found', '{complete} vollständig · {partial} teilweise · {empty} nicht gefunden', '{complete} completos · {partial} en parte · {empty} no encontrados', '{complete} completos · {partial} em parte · {empty} não encontrados', '{complete} completi · {partial} in parte · {empty} non trovati'],
  'Tous ({n})': ['All ({n})', 'Alle ({n})', 'Todos ({n})', 'Todos ({n})', 'Tutti ({n})'],
  'À finir à la main ({n})': ['To finish by hand ({n})', 'Von Hand zu ergänzen ({n})', 'Por terminar a mano ({n})', 'Para terminar à mão ({n})', 'Da finire a mano ({n})'],
  'Les jeux apparaîtront ici au fur et à mesure.': ['Games will show up here as they are done.', 'Die Spiele erscheinen hier nach und nach.', 'Los juegos irán apareciendo aquí.', 'Os jogos vão aparecendo aqui.', 'I giochi compariranno qui man mano.'],
  'Plus rien à compléter à la main. 🎉': ['Nothing left to finish by hand. 🎉', 'Nichts mehr von Hand zu ergänzen. 🎉', 'No queda nada por terminar a mano. 🎉', 'Não falta nada para terminar à mão. 🎉', 'Non resta nulla da finire a mano. 🎉'],
  'Ouvrir ce jeu': ['Open this game', 'Dieses Spiel öffnen', 'Abrir este juego', 'Abrir este jogo', 'Apri questo gioco'],

  // --- Propositions ---
  'Options de recherche': ['Search options', 'Suchoptionen', 'Opciones de búsqueda', 'Opções de busca', 'Opzioni di ricerca'],
  'Afficher en premier': ['Show first', 'Zuerst anzeigen', 'Mostrar primero', 'Mostrar primeiro', 'Mostra per prima'],
  'Afficher {n} de plus (encore {rest})': ['Show {n} more ({rest} left)', '{n} weitere anzeigen (noch {rest})', 'Mostrar {n} más (quedan {rest})', 'Mostrar mais {n} (faltam {rest})', 'Mostra altre {n} (ancora {rest})'],
  '+ {n} autres jeux': ['+ {n} other games', '+ {n} weitere Spiele', '+ {n} juegos más', '+ {n} outros jogos', '+ {n} altri giochi'],
  'Enregistrer et suivant ▸': ['Save and next ▸', 'Speichern und weiter ▸', 'Guardar y siguiente ▸', 'Salvar e próximo ▸', 'Salva e avanti ▸'],
  'Enregistre, puis ouvre le prochain jeu à qui il manque une image ou un logo': ['Saves, then opens the next game missing an image or a logo', 'Speichert und öffnet dann das nächste Spiel ohne Bild oder Logo', 'Guarda y abre el siguiente juego sin imagen o sin logo', 'Salva e abre o próximo jogo sem imagem ou sem logo', 'Salva, poi apre il prossimo gioco senza immagine o logo'],
  'Enregistré. Tous les jeux de la liste ont une image et un logo.': ['Saved. Every game in the list has an image and a logo.', 'Gespeichert. Alle Spiele der Liste haben ein Bild und ein Logo.', 'Guardado. Todos los juegos de la lista tienen imagen y logo.', 'Salvo. Todos os jogos da lista têm imagem e logo.', 'Salvato. Tutti i giochi dell’elenco hanno un’immagine e un logo.'],

  // --- FFmpeg, journal ---
  'Autre': ['Other', 'Andere', 'Otro', 'Outro', 'Altro'],
  'Vidéos (FFmpeg)': ['Videos (FFmpeg)', 'Videos (FFmpeg)', 'Vídeos (FFmpeg)', 'Vídeos (FFmpeg)', 'Video (FFmpeg)'],
  'Journal des erreurs': ['Error log', 'Fehlerprotokoll', 'Registro de errores', 'Registro de erros', 'Registro degli errori'],
  'Ouvre le dossier du journal des erreurs, à joindre si tu signales un problème': ['Opens the folder of the error log, to attach when you report a problem', 'Öffnet den Ordner des Fehlerprotokolls, das du einem Fehlerbericht beifügen kannst', 'Abre la carpeta del registro de errores, para adjuntarlo si informas de un problema', 'Abre a pasta do registro de erros, para anexar se você relatar um problema', 'Apre la cartella del registro degli errori, da allegare se segnali un problema'],
  'Téléchargement de FFmpeg… {done} / {total}': ['Downloading FFmpeg… {done} / {total}', 'FFmpeg wird heruntergeladen… {done} / {total}', 'Descargando FFmpeg… {done} / {total}', 'Baixando o FFmpeg… {done} / {total}', 'Download di FFmpeg… {done} / {total}'],
  'Vérification du fichier…': ['Checking the file…', 'Datei wird geprüft…', 'Comprobando el archivo…', 'Verificando o arquivo…', 'Verifica del file…'],
  'Installation…': ['Installing…', 'Wird installiert…', 'Instalando…', 'Instalando…', 'Installazione…'],
  'FFmpeg {version} est prêt.': ['FFmpeg {version} is ready.', 'FFmpeg {version} ist bereit.', 'FFmpeg {version} está listo.', 'O FFmpeg {version} está pronto.', 'FFmpeg {version} è pronto.'],
  'Les vidéos ont besoin de FFmpeg, un outil gratuit. RetroScrap peut télécharger la version officielle pour toi (environ 120 Mo, depuis gyan.dev).': ['Videos need FFmpeg, a free tool. RetroScrap can download the official build for you (about 120 MB, from gyan.dev).', 'Videos brauchen FFmpeg, ein kostenloses Werkzeug. RetroScrap kann die offizielle Version für dich herunterladen (etwa 120 MB, von gyan.dev).', 'Los vídeos necesitan FFmpeg, una herramienta gratuita. RetroScrap puede descargar la versión oficial por ti (unos 120 MB, desde gyan.dev).', 'Os vídeos precisam do FFmpeg, uma ferramenta gratuita. O RetroScrap pode baixar a versão oficial para você (cerca de 120 MB, do gyan.dev).', 'I video hanno bisogno di FFmpeg, uno strumento gratuito. RetroScrap può scaricare la versione ufficiale per te (circa 120 MB, da gyan.dev).'],
  'Réessayer': ['Try again', 'Erneut versuchen', 'Reintentar', 'Tentar de novo', 'Riprova'],
  'Installer FFmpeg': ['Install FFmpeg', 'FFmpeg installieren', 'Instalar FFmpeg', 'Instalar o FFmpeg', 'Installa FFmpeg'],
  'ou l’installer moi-même': ['or install it myself', 'oder selbst installieren', 'o instalarlo yo mismo', 'ou instalar eu mesmo', 'o installarlo da solo'],
  'Après une installation manuelle, ou si FFmpeg est déjà sur le PC': ['After a manual install, or if FFmpeg is already on the PC', 'Nach einer manuellen Installation oder wenn FFmpeg schon auf dem PC ist', 'Tras una instalación manual, o si FFmpeg ya está en el PC', 'Depois de uma instalação manual, ou se o FFmpeg já estiver no PC', 'Dopo un’installazione manuale, o se FFmpeg è già sul PC'],
  'Vérifier à nouveau': ['Check again', 'Erneut prüfen', 'Volver a comprobar', 'Verificar de novo', 'Controlla di nuovo'],
  'FFmpeg est installé : tu peux préparer des vidéos.': ['FFmpeg is installed: you can prepare videos.', 'FFmpeg ist installiert: Du kannst Videos vorbereiten.', 'FFmpeg está instalado: ya puedes preparar vídeos.', 'O FFmpeg está instalado: você já pode preparar vídeos.', 'FFmpeg è installato: puoi preparare i video.'],
  'FFmpeg est toujours introuvable.': ['FFmpeg still can’t be found.', 'FFmpeg wurde immer noch nicht gefunden.', 'FFmpeg sigue sin encontrarse.', 'O FFmpeg ainda não foi encontrado.', 'FFmpeg non è ancora stato trovato.'],


  // --- Sauvegardes d'un jeu ---
  'Sauvegardes': ['Saves', 'Spielstände', 'Partidas guardadas', 'Saves', 'Salvataggi'],
  'Importer, exporter ou restaurer les sauvegardes de ce jeu': ['Import, export or restore this game’s saves', 'Spielstände dieses Spiels importieren, exportieren oder wiederherstellen', 'Importar, exportar o restaurar las partidas guardadas de este juego', 'Importar, exportar ou restaurar os saves deste jogo', 'Importa, esporta o ripristina i salvataggi di questo gioco'],
  'Importer une sauvegarde…': ['Import a save…', 'Spielstand importieren…', 'Importar una partida…', 'Importar um save…', 'Importa un salvataggio…'],
  'Importer un dossier…': ['Import a folder…', 'Ordner importieren…', 'Importar una carpeta…', 'Importar uma pasta…', 'Importa una cartella…'],
  'Pour les jeux qui sauvegardent dans un dossier (PSP, ports)': ['For games that save to a folder (PSP, ports)', 'Für Spiele, die in einem Ordner speichern (PSP, Ports)', 'Para los juegos que guardan en una carpeta (PSP, ports)', 'Para jogos que salvam em uma pasta (PSP, ports)', 'Per i giochi che salvano in una cartella (PSP, port)'],
  'Tout exporter': ['Export all', 'Alles exportieren', 'Exportar todo', 'Exportar tudo', 'Esporta tutto'],
  'Exporter': ['Export', 'Exportieren', 'Exportar', 'Exportar', 'Esporta'],
  'Importer': ['Import', 'Importieren', 'Importar', 'Importar', 'Importa'],
  'Importer quand même': ['Import anyway', 'Trotzdem importieren', 'Importar de todos modos', 'Importar mesmo assim', 'Importa comunque'],
  'Relire les sauvegardes de la console': ['Read the console’s saves again', 'Spielstände der Konsole neu einlesen', 'Volver a leer las partidas de la consola', 'Ler de novo os saves do console', 'Rileggi i salvataggi della console'],
  'Recherche des sauvegardes…': ['Looking for saves…', 'Spielstände werden gesucht…', 'Buscando partidas guardadas…', 'Procurando saves…', 'Ricerca dei salvataggi…'],
  'Sur la console': ['On the console', 'Auf der Konsole', 'En la consola', 'No console', 'Sulla console'],
  'Glisse ici une sauvegarde, un dossier ou un .zip pour l’importer.': ['Drop a save, a folder or a .zip here to import it.', 'Zieh einen Spielstand, einen Ordner oder eine .zip hierher, um sie zu importieren.', 'Suelta aquí una partida, una carpeta o un .zip para importarlo.', 'Solte aqui um save, uma pasta ou um .zip para importar.', 'Trascina qui un salvataggio, una cartella o un .zip per importarlo.'],
  'La sauvegarde est rangée ailleurs ?': ['Is the save stored somewhere else?', 'Liegt der Spielstand woanders?', '¿La partida está en otro sitio?', 'O save fica em outro lugar?', 'Il salvataggio è in un’altra cartella?'],
  'Déposer pour importer': ['Drop to import', 'Ablegen zum Importieren', 'Soltar para importar', 'Solte para importar', 'Rilascia per importare'],
  'Un jeu est lancé sur la console. Quitte-le avant d’importer : en se fermant, il réécrirait son ancienne sauvegarde.': ['A game is running on the console. Quit it before importing: when it closes, it would write its old save back.', 'Auf der Konsole läuft ein Spiel. Beende es vor dem Import: Beim Schließen würde es seinen alten Spielstand zurückschreiben.', 'Hay un juego abierto en la consola. Ciérralo antes de importar: al cerrarse, volvería a escribir su partida antigua.', 'Há um jogo aberto no console. Feche-o antes de importar: ao fechar, ele gravaria de novo o save antigo.', 'Sulla console c’è un gioco in esecuzione. Chiudilo prima di importare: alla chiusura riscriverebbe il vecchio salvataggio.'],
  'Un jeu est lancé sur la console : quitte-le d’abord.': ['A game is running on the console: quit it first.', 'Auf der Konsole läuft ein Spiel: Beende es zuerst.', 'Hay un juego abierto en la consola: ciérralo primero.', 'Há um jogo aberto no console: feche-o primeiro.', 'Sulla console c’è un gioco in esecuzione: prima chiudilo.'],
  'Ce jeu n’a pas encore de sauvegarde sur la console. Tu peux en importer une.': ['This game has no save on the console yet. You can import one.', 'Dieses Spiel hat noch keinen Spielstand auf der Konsole. Du kannst einen importieren.', 'Este juego aún no tiene ninguna partida guardada en la consola. Puedes importar una.', 'Este jogo ainda não tem save no console. Você pode importar um.', 'Questo gioco non ha ancora salvataggi sulla console. Puoi importarne uno.'],
  'RetroScrap n’a pas trouvé où ce jeu range ses sauvegardes. Lance-le et sauvegarde une fois, ou indique son dossier.': ['RetroScrap couldn’t find where this game keeps its saves. Start it and save once, or choose its folder.', 'RetroScrap hat nicht gefunden, wo dieses Spiel seine Spielstände ablegt. Starte es und speichere einmal, oder wähle seinen Ordner.', 'RetroScrap no ha encontrado dónde guarda este juego sus partidas. Ábrelo y guarda una vez, o indica su carpeta.', 'O RetroScrap não encontrou onde este jogo guarda os saves. Abra-o e salve uma vez, ou indique a pasta.', 'RetroScrap non ha trovato dove questo gioco tiene i salvataggi. Avvialo e salva una volta, oppure indica la sua cartella.'],
  'Choisir le dossier…': ['Choose the folder…', 'Ordner wählen…', 'Elegir la carpeta…', 'Escolher a pasta…', 'Scegli la cartella…'],
  'Choisir ce dossier': ['Choose this folder', 'Diesen Ordner wählen', 'Elegir esta carpeta', 'Escolher esta pasta', 'Scegli questa cartella'],
  'Dans quel dossier ce jeu range-t-il ses sauvegardes ?': ['Which folder does this game keep its saves in?', 'In welchem Ordner legt dieses Spiel seine Spielstände ab?', '¿En qué carpeta guarda este juego sus partidas?', 'Em qual pasta este jogo guarda os saves?', 'In quale cartella questo gioco tiene i salvataggi?'],
  'Dossier choisi à la main': ['Folder chosen by hand', 'Von Hand gewählter Ordner', 'Carpeta elegida a mano', 'Pasta escolhida à mão', 'Cartella scelta a mano'],
  'Oublier ce dossier': ['Forget this folder', 'Diesen Ordner vergessen', 'Olvidar esta carpeta', 'Esquecer esta pasta', 'Dimentica questa cartella'],
  'Voir les fichiers': ['Show files', 'Dateien anzeigen', 'Ver los archivos', 'Ver os arquivos', 'Mostra i file'],
  'Sauvegarde du jeu': ['Game save', 'Spielstand', 'Partida guardada', 'Save do jogo', 'Salvataggio del gioco'],
  'Horloge du jeu': ['Game clock', 'Spieluhr', 'Reloj del juego', 'Relógio do jogo', 'Orologio del gioco'],
  'Sauvegarde instantanée': ['Save state', 'Savestate', 'Estado guardado', 'Save state', 'Stato salvato'],
  'Sauvegarde instantanée n° {n}': ['Save state {n}', 'Savestate {n}', 'Estado guardado {n}', 'Save state {n}', 'Stato salvato {n}'],
  'Sauvegarde instantanée automatique': ['Automatic save state', 'Automatischer Savestate', 'Estado guardado automático', 'Save state automático', 'Stato salvato automatico'],
  'Dossier de sauvegardes': ['Save folder', 'Spielstand-Ordner', 'Carpeta de partidas', 'Pasta de saves', 'Cartella dei salvataggi'],
  'Réglages et sauvegardes': ['Settings and saves', 'Einstellungen und Spielstände', 'Ajustes y partidas', 'Configurações e saves', 'Impostazioni e salvataggi'],
  'Carte mémoire commune à tous les jeux': ['Memory card shared by all games', 'Gemeinsame Speicherkarte aller Spiele', 'Tarjeta de memoria común a todos los juegos', 'Memory card comum a todos os jogos', 'Memory card comune a tutti i giochi'],
  '{n} fichiers': ['{n} files', '{n} Dateien', '{n} archivos', '{n} arquivos', '{n} file'],
  'Copies de sécurité sur ce PC ({n})': ['Safety copies on this PC ({n})', 'Sicherheitskopien auf diesem PC ({n})', 'Copias de seguridad en este PC ({n})', 'Cópias de segurança neste PC ({n})', 'Copie di sicurezza su questo PC ({n})'],
  'avant un import': ['before an import', 'vor einem Import', 'antes de una importación', 'antes de uma importação', 'prima di un’importazione'],
  'avant une suppression': ['before a deletion', 'vor einem Löschen', 'antes de una eliminación', 'antes de uma exclusão', 'prima di un’eliminazione'],
  'avant une restauration': ['before a restore', 'vor einer Wiederherstellung', 'antes de una restauración', 'antes de uma restauração', 'prima di un ripristino'],
  'Remettre sur la console': ['Put back on the console', 'Auf die Konsole zurückspielen', 'Devolver a la consola', 'Colocar de volta no console', 'Rimetti sulla console'],
  'Remettre sur la console la sauvegarde du {date} ?': ['Put the save from {date} back on the console?', 'Spielstand vom {date} auf die Konsole zurückspielen?', '¿Devolver a la consola la partida del {date}?', 'Colocar de volta no console o save de {date}?', 'Rimettere sulla console il salvataggio del {date}?'],
  'Celle qui s’y trouve maintenant est d’abord copiée sur ce PC.': ['The one there now is copied to this PC first.', 'Der jetzige wird zuerst auf diesen PC kopiert.', 'La que hay ahora se copia antes en este PC.', 'O que está lá agora é copiado antes para este PC.', 'Quello presente ora viene prima copiato su questo PC.'],
  'Sauvegarde remise sur la console.': ['Save put back on the console.', 'Spielstand auf die Konsole zurückgespielt.', 'Partida devuelta a la consola.', 'Save colocado de volta no console.', 'Salvataggio rimesso sulla console.'],
  'Copie vers le PC…': ['Copying to the PC…', 'Wird auf den PC kopiert…', 'Copiando al PC…', 'Copiando para o PC…', 'Copia sul PC…'],
  'Copie de sécurité…': ['Making a safety copy…', 'Sicherheitskopie wird erstellt…', 'Haciendo una copia de seguridad…', 'Fazendo uma cópia de segurança…', 'Copia di sicurezza…'],
  'Écriture sur la console…': ['Writing to the console…', 'Wird auf die Konsole geschrieben…', 'Escribiendo en la consola…', 'Gravando no console…', 'Scrittura sulla console…'],
  '« {name} » exporté dans tes Téléchargements.': ['“{name}” exported to your Downloads.', '„{name}“ in deine Downloads exportiert.', '«{name}» exportado a tus Descargas.', '“{name}” exportado para seus Downloads.', '«{name}» esportato nei tuoi Download.'],
  'Ce dossier fait {size} : il contient sans doute le jeu lui-même, pas seulement ses sauvegardes. Exporter quand même ?': ['This folder is {size}: it probably contains the game itself, not just its saves. Export anyway?', 'Dieser Ordner ist {size} groß: Er enthält wahrscheinlich das Spiel selbst, nicht nur die Spielstände. Trotzdem exportieren?', 'Esta carpeta ocupa {size}: seguramente contiene el propio juego, no solo sus partidas. ¿Exportar de todos modos?', 'Esta pasta tem {size}: provavelmente contém o próprio jogo, não só os saves. Exportar mesmo assim?', 'Questa cartella è di {size}: probabilmente contiene il gioco stesso, non solo i salvataggi. Esportare comunque?'],
  'Supprimer cette sauvegarde de la console ?': ['Delete this save from the console?', 'Diesen Spielstand von der Konsole löschen?', '¿Eliminar esta partida de la consola?', 'Excluir este save do console?', 'Eliminare questo salvataggio dalla console?'],
  'Une copie est d’abord gardée sur ce PC : tu pourras la remettre.': ['A copy is kept on this PC first: you can put it back.', 'Zuerst wird eine Kopie auf diesem PC behalten: Du kannst sie zurückspielen.', 'Antes se guarda una copia en este PC: podrás devolverla.', 'Antes, uma cópia é guardada neste PC: você poderá colocá-la de volta.', 'Prima viene conservata una copia su questo PC: potrai rimetterla.'],
  'Sauvegarde supprimée. Une copie est gardée sur ce PC.': ['Save deleted. A copy is kept on this PC.', 'Spielstand gelöscht. Eine Kopie bleibt auf diesem PC.', 'Partida eliminada. Se guarda una copia en este PC.', 'Save excluído. Uma cópia fica guardada neste PC.', 'Salvataggio eliminato. Una copia resta su questo PC.'],
  'Aucun fichier à importer.': ['No file to import.', 'Keine Datei zum Importieren.', 'Ningún archivo que importar.', 'Nenhum arquivo para importar.', 'Nessun file da importare.'],
  'Indique d’abord le dossier des sauvegardes de ce jeu.': ['First choose this game’s save folder.', 'Wähle zuerst den Spielstand-Ordner dieses Spiels.', 'Indica primero la carpeta de partidas de este juego.', 'Indique primeiro a pasta de saves deste jogo.', 'Indica prima la cartella dei salvataggi di questo gioco.'],
  'Vérifie avant d’importer': ['Check before importing', 'Vor dem Import prüfen', 'Comprueba antes de importar', 'Confira antes de importar', 'Controlla prima di importare'],
  'remplace': ['replaces', 'ersetzt', 'sustituye', 'substitui', 'sostituisce'],
  'nouveau': ['new', 'neu', 'nuevo', 'novo', 'nuovo'],
  'date inconnue': ['unknown date', 'Datum unbekannt', 'fecha desconocida', 'data desconhecida', 'data sconosciuta'],
  'Ce fichier remplacera celui de la console ({date}).': ['This file will replace the one on the console ({date}).', 'Diese Datei ersetzt die auf der Konsole ({date}).', 'Este archivo sustituirá al de la consola ({date}).', 'Este arquivo vai substituir o do console ({date}).', 'Questo file sostituirà quello della console ({date}).'],
  'Ce fichier sera ajouté sur la console. Rien n’est remplacé.': ['This file will be added to the console. Nothing is replaced.', 'Diese Datei wird auf der Konsole hinzugefügt. Nichts wird ersetzt.', 'Este archivo se añadirá a la consola. No se sustituye nada.', 'Este arquivo será adicionado ao console. Nada é substituído.', 'Questo file verrà aggiunto alla console. Nulla viene sostituito.'],
  '{n} fichiers à copier, dont {r} qui remplacent ceux de la console ({date}).': ['{n} files to copy, {r} of them replacing those on the console ({date}).', '{n} Dateien zu kopieren, davon ersetzen {r} die auf der Konsole ({date}).', '{n} archivos por copiar, de los que {r} sustituyen a los de la consola ({date}).', '{n} arquivos para copiar, dos quais {r} substituem os do console ({date}).', '{n} file da copiare, di cui {r} sostituiscono quelli della console ({date}).'],
  '{n} fichiers à copier. Rien n’est remplacé.': ['{n} files to copy. Nothing is replaced.', '{n} Dateien zu kopieren. Nichts wird ersetzt.', '{n} archivos por copiar. No se sustituye nada.', '{n} arquivos para copiar. Nada é substituído.', '{n} file da copiare. Nulla viene sostituito.'],
  'Ranger dans': ['Put in', 'Ablegen in', 'Guardar en', 'Colocar em', 'Metti in'],
  'Dossier sur la console': ['Folder on the console', 'Ordner auf der Konsole', 'Carpeta en la consola', 'Pasta no console', 'Cartella sulla console'],
  'Ignoré': ['Ignored', 'Ignoriert', 'Ignorado', 'Ignorado', 'Ignorato'],
  'La sauvegarde instantanée automatique sera mise de côté : sinon, la console reprendrait l’ancienne partie au lancement.': ['The automatic save state will be set aside: otherwise the console would resume the old game at launch.', 'Der automatische Savestate wird beiseitegelegt: Sonst würde die Konsole beim Start das alte Spiel fortsetzen.', 'El estado guardado automático se apartará: si no, la consola retomaría la partida antigua al iniciar.', 'O save state automático será deixado de lado: senão, o console retomaria o jogo antigo ao iniciar.', 'Lo stato salvato automatico verrà messo da parte: altrimenti la console riprenderebbe la vecchia partita all’avvio.'],
  'Ce qui est remplacé est d’abord copié sur ce PC : tu pourras le remettre.': ['Whatever is replaced is copied to this PC first: you can put it back.', 'Was ersetzt wird, wird zuerst auf diesen PC kopiert: Du kannst es zurückspielen.', 'Lo que se sustituye se copia antes en este PC: podrás devolverlo.', 'O que é substituído é copiado antes para este PC: você poderá colocá-lo de volta.', 'Ciò che viene sostituito è prima copiato su questo PC: potrai rimetterlo.'],
  'Sauvegarde importée. Relance le jeu sur la console pour la retrouver.': ['Save imported. Start the game again on the console to use it.', 'Spielstand importiert. Starte das Spiel auf der Konsole neu, um ihn zu nutzen.', 'Partida importada. Vuelve a abrir el juego en la consola para usarla.', 'Save importado. Abra o jogo de novo no console para usá-lo.', 'Salvataggio importato. Riavvia il gioco sulla console per ritrovarlo.'],
  'Cela ressemble à une sauvegarde. L’importer pour « {name} » ?': ['This looks like a save. Import it for “{name}”?', 'Das sieht nach einem Spielstand aus. Für „{name}“ importieren?', 'Parece una partida guardada. ¿Importarla para «{name}»?', 'Isso parece um save. Importar para “{name}”?', 'Sembra un salvataggio. Importarlo per «{name}»?'],
  'Annuler = copier le fichier tel quel dans {system}.': ['Cancel = copy the file as it is into {system}.', 'Abbrechen = Datei unverändert nach {system} kopieren.', 'Cancelar = copiar el archivo tal cual en {system}.', 'Cancelar = copiar o arquivo como está para {system}.', 'Annulla = copia il file così com’è in {system}.'],
  // Transferts qui reprennent et recherche réseau
  'Enregistré dans tes Téléchargements': ['Saved to your Downloads', 'In deinen Downloads gespeichert', 'Guardado en tus Descargas', 'Salvo nos seus Downloads', 'Salvato nei tuoi Download'],
  'Téléchargement interrompu. Recommence.': ['Download interrupted. Try again.', 'Download unterbrochen. Versuche es erneut.', 'Descarga interrumpida. Vuelve a intentarlo.', 'Download interrompido. Tente de novo.', 'Download interrotto. Riprova.'],
  'Ouvrir le dossier': ['Open folder', 'Ordner öffnen', 'Abrir carpeta', 'Abrir pasta', 'Apri cartella'],
  // Accueil, ajout guidé d'une console, outils
  'Choisis une console…': ['Choose a console…', 'Konsole wählen…', 'Elige una consola…', 'Escolha um console…', 'Scegli una console…'],
  'Quelle console veux-tu ouvrir ?': ['Which console do you want to open?', 'Welche Konsole möchtest du öffnen?', '¿Qué consola quieres abrir?', 'Qual console você quer abrir?', 'Quale console vuoi aprire?'],
  'Aucune console pour l’instant : ajoute la tienne.': ['No console yet: add yours.', 'Noch keine Konsole: Füge deine hinzu.', 'Aún no hay ninguna consola: añade la tuya.', 'Nenhum console por enquanto: adicione o seu.', 'Ancora nessuna console: aggiungi la tua.'],
  'Carte SD': ['SD card', 'SD-Karte', 'Tarjeta SD', 'Cartão SD', 'Scheda SD'],
  'dossier à indiquer': ['folder not set', 'Ordner fehlt noch', 'carpeta por indicar', 'pasta a indicar', 'cartella da indicare'],
  'Allume la console et active son Wi-Fi : RetroScrap la trouve et remplit tout le reste.': ['Turn the console on and enable its Wi-Fi: RetroScrap finds it and fills in everything else.', 'Schalte die Konsole ein und aktiviere ihr WLAN: RetroScrap findet sie und füllt alles Weitere aus.', 'Enciende la consola y activa su Wi-Fi: RetroScrap la encuentra y rellena todo lo demás.', 'Ligue o console e ative o Wi-Fi dele: o RetroScrap o encontra e preenche todo o resto.', 'Accendi la console e attiva il suo Wi-Fi: RetroScrap la trova e compila tutto il resto.'],
  'Détecter automatiquement la console sur le réseau': ['Find the console on the network automatically', 'Konsole automatisch im Netzwerk suchen', 'Detectar automáticamente la consola en la red', 'Detectar automaticamente o console na rede', 'Rileva automaticamente la console sulla rete'],
  'La carte SD est branchée au PC': ['The SD card is in the PC', 'Die SD-Karte steckt im PC', 'La tarjeta SD está en el PC', 'O cartão SD está no PC', 'La scheda SD è nel PC'],
  'Entrer manuellement les identifiants de la console': ['Enter the console’s login details by hand', 'Zugangsdaten der Konsole von Hand eingeben', 'Introducir a mano los datos de acceso de la consola', 'Digitar manualmente os dados de acesso do console', 'Inserisci a mano i dati di accesso della console'],
  'Ex. : 192.168.1.42': ['E.g. 192.168.1.42', 'Z. B. 192.168.1.42', 'Ej.: 192.168.1.42', 'Ex.: 192.168.1.42', 'Es.: 192.168.1.42'],
  'Ex. : {example}': ['E.g. {example}', 'Z. B. {example}', 'Ej.: {example}', 'Ex.: {example}', 'Es.: {example}'],
  'Ex. : linux sur Knulli': ['E.g. linux on Knulli', 'Z. B. linux bei Knulli', 'Ej.: linux en Knulli', 'Ex.: linux no Knulli', 'Es.: linux su Knulli'],
  'root (ou ark sur ArkOS)': ['root (or ark on ArkOS)', 'root (oder ark bei ArkOS)', 'root (o ark en ArkOS)', 'root (ou ark no ArkOS)', 'root (o ark su ArkOS)'],
  "L'adresse IP est affichée dans les réglages réseau de la console. Laisse l'utilisateur et le mot de passe vides si tu ne les as jamais changés : RetroScrap essaie ceux d'origine.": ['The IP address is shown in the console’s network settings. Leave the user and password empty if you never changed them: RetroScrap tries the original ones.', 'Die IP-Adresse steht in den Netzwerkeinstellungen der Konsole. Lass Benutzer und Passwort leer, wenn du sie nie geändert hast: RetroScrap probiert die ursprünglichen.', 'La dirección IP aparece en los ajustes de red de la consola. Deja vacíos el usuario y la contraseña si nunca los has cambiado: RetroScrap prueba los originales.', 'O endereço IP aparece nas configurações de rede do console. Deixe o usuário e a senha vazios se você nunca os mudou: o RetroScrap testa os originais.', 'L’indirizzo IP è indicato nelle impostazioni di rete della console. Lascia vuoti utente e password se non li hai mai cambiati: RetroScrap prova quelli originali.'],
  'Trouvé tout seul (ex. : /userdata/roms)': ['Found automatically (e.g. /userdata/roms)', 'Wird automatisch gefunden (z. B. /userdata/roms)', 'Se encuentra solo (ej.: /userdata/roms)', 'Encontrada automaticamente (ex.: /userdata/roms)', 'Trovata automaticamente (es.: /userdata/roms)'],
  'Ajouter cette console': ['Add this console', 'Diese Konsole hinzufügen', 'Añadir esta consola', 'Adicionar este console', 'Aggiungi questa console'],
  'Enregistrer quand même': ['Save anyway', 'Trotzdem speichern', 'Guardar de todos modos', 'Salvar mesmo assim', 'Salva comunque'],
  'Où activer SSH sur ma console ?': ['Where do I turn on SSH on my console?', 'Wo schalte ich SSH auf meiner Konsole ein?', '¿Dónde activo SSH en mi consola?', 'Onde ativo o SSH no meu console?', 'Dove attivo SSH sulla mia console?'],
  'Réglages système → Services → SSH. Utilisateur root, mot de passe linux.': ['System settings → Services → SSH. User root, password linux.', 'Systemeinstellungen → Dienste → SSH. Benutzer root, Passwort linux.', 'Ajustes del sistema → Servicios → SSH. Usuario root, contraseña linux.', 'Configurações do sistema → Serviços → SSH. Usuário root, senha linux.', 'Impostazioni di sistema → Servizi → SSH. Utente root, password linux.'],
  'SSH est déjà activé. Utilisateur root, mot de passe linux.': ['SSH is already on. User root, password linux.', 'SSH ist bereits aktiv. Benutzer root, Passwort linux.', 'SSH ya está activado. Usuario root, contraseña linux.', 'O SSH já está ativado. Usuário root, senha linux.', 'SSH è già attivo. Utente root, password linux.'],
  'Réglages réseau → activer SSH. Utilisateur root ; le mot de passe est affiché dans les réglages système et change à chaque démarrage.': ['Network settings → enable SSH. User root; the password is shown in the system settings and changes at every start.', 'Netzwerkeinstellungen → SSH aktivieren. Benutzer root; das Passwort steht in den Systemeinstellungen und ändert sich bei jedem Start.', 'Ajustes de red → activar SSH. Usuario root; la contraseña aparece en los ajustes del sistema y cambia en cada arranque.', 'Configurações de rede → ativar SSH. Usuário root; a senha aparece nas configurações do sistema e muda a cada inicialização.', 'Impostazioni di rete → attiva SSH. Utente root; la password è indicata nelle impostazioni di sistema e cambia a ogni avvio.'],
  'SSH est déjà activé. Utilisateur root, mot de passe amberelec (ou 351elec sur les anciennes versions).': ['SSH is already on. User root, password amberelec (or 351elec on older versions).', 'SSH ist bereits aktiv. Benutzer root, Passwort amberelec (oder 351elec bei älteren Versionen).', 'SSH ya está activado. Usuario root, contraseña amberelec (o 351elec en versiones antiguas).', 'O SSH já está ativado. Usuário root, senha amberelec (ou 351elec em versões antigas).', 'SSH è già attivo. Utente root, password amberelec (o 351elec nelle versioni precedenti).'],
  'Options → Enable Remote Services. Utilisateur ark, mot de passe ark.': ['Options → Enable Remote Services. User ark, password ark.', 'Options → Enable Remote Services. Benutzer ark, Passwort ark.', 'Options → Enable Remote Services. Usuario ark, contraseña ark.', 'Options → Enable Remote Services. Usuário ark, senha ark.', 'Options → Enable Remote Services. Utente ark, password ark.'],
  'Chercher à nouveau': ['Search again', 'Erneut suchen', 'Buscar de nuevo', 'Procurar de novo', 'Cerca di nuovo'],
  'Clique sur ta console :': ['Click your console:', 'Klicke auf deine Konsole:', 'Haz clic en tu consola:', 'Clique no seu console:', 'Fai clic sulla tua console:'],
  'Aucune nouvelle console trouvée. Vérifie bien que la console est allumée, qu’elle est connectée au même réseau que ce PC, et que son Wi-Fi et SSH sont activés.': ['No new console found. Check that the console is on, that it’s connected to the same network as this PC, and that its Wi-Fi and SSH are enabled.', 'Keine neue Konsole gefunden. Prüfe, ob die Konsole eingeschaltet ist, ob sie im selben Netzwerk wie dieser PC ist und ob WLAN und SSH aktiviert sind.', 'No se ha encontrado ninguna consola nueva. Comprueba que la consola esté encendida, conectada a la misma red que este PC y con el Wi-Fi y SSH activados.', 'Nenhum console novo encontrado. Verifique se o console está ligado, conectado à mesma rede que este PC e com o Wi-Fi e o SSH ativados.', 'Nessuna nuova console trovata. Controlla che la console sia accesa, collegata alla stessa rete di questo PC e con Wi-Fi e SSH attivati.'],
  'Nouvelle adresse enregistrée : {ip}.': ['New address saved: {ip}.', 'Neue Adresse gespeichert: {ip}.', 'Nueva dirección guardada: {ip}.', 'Novo endereço salvo: {ip}.', 'Nuovo indirizzo salvato: {ip}.'],
  'Cette console est déjà enregistrée.': ['This console is already saved.', 'Diese Konsole ist bereits gespeichert.', 'Esta consola ya está guardada.', 'Este console já está salvo.', 'Questa console è già salvata.'],
  'Connexion à {name}…': ['Connecting to {name}…', 'Verbindung mit {name}…', 'Conectando con {name}…', 'Conectando a {name}…', 'Connessione a {name}…'],
  'Retour': ['Back', 'Zurück', 'Volver', 'Voltar', 'Indietro'],
  'Continuer': ['Continue', 'Weiter', 'Continuar', 'Continuar', 'Continua'],
  'Affiché dans les réglages système': ['Shown in the system settings', 'Steht in den Systemeinstellungen', 'Aparece en los ajustes del sistema', 'Aparece nas configurações do sistema', 'Indicata nelle impostazioni di sistema'],
  'Console trouvée': ['Console found', 'Konsole gefunden', 'Consola encontrada', 'Console encontrado', 'Console trovata'],
  'Système non reconnu': ['Unknown system', 'Unbekanntes System', 'Sistema no reconocido', 'Sistema não reconhecido', 'Sistema non riconosciuto'],
  'Système non reconnu : indique le dossier des jeux.': ['Unknown system: enter the games folder.', 'Unbekanntes System: Gib den Spieleordner an.', 'Sistema no reconocido: indica la carpeta de los juegos.', 'Sistema não reconhecido: indique a pasta dos jogos.', 'Sistema non riconosciuto: indica la cartella dei giochi.'],
  'utilisateur {user}': ['user {user}', 'Benutzer {user}', 'usuario {user}', 'usuário {user}', 'utente {user}'],
  'jeux dans {path}': ['games in {path}', 'Spiele in {path}', 'juegos en {path}', 'jogos em {path}', 'giochi in {path}'],
  'Donne-lui un nom': ['Give it a name', 'Gib ihr einen Namen', 'Ponle un nombre', 'Dê um nome a ele', 'Dalle un nome'],
  'Installer une clé SSH sur la console (conseillé : ROCKNIX change son mot de passe à chaque démarrage)': ['Install an SSH key on the console (recommended: ROCKNIX changes its password at every start)', 'SSH-Schlüssel auf der Konsole installieren (empfohlen: ROCKNIX ändert sein Passwort bei jedem Start)', 'Instalar una clave SSH en la consola (recomendado: ROCKNIX cambia su contraseña en cada arranque)', 'Instalar uma chave SSH no console (recomendado: o ROCKNIX muda a senha a cada inicialização)', 'Installa una chiave SSH sulla console (consigliato: ROCKNIX cambia la password a ogni avvio)'],
  'Installer une clé SSH sur la console (facultatif : le mot de passe est déjà enregistré)': ['Install an SSH key on the console (optional: the password is already saved)', 'SSH-Schlüssel auf der Konsole installieren (optional: das Passwort ist bereits gespeichert)', 'Instalar una clave SSH en la consola (opcional: la contraseña ya está guardada)', 'Instalar uma chave SSH no console (opcional: a senha já está salva)', 'Installa una chiave SSH sulla console (facoltativo: la password è già salvata)'],
  'Installer automatiquement': ['Install automatically', 'Automatisch installieren', 'Instalar automáticamente', 'Instalar automaticamente', 'Installa automaticamente'],
  "Crée une clé et l'installe sur la console, pour s'y connecter sans mot de passe": ['Creates a key and installs it on the console, to connect without a password', 'Erstellt einen Schlüssel und installiert ihn auf der Konsole, für eine Verbindung ohne Passwort', 'Crea una clave y la instala en la consola, para conectarse sin contraseña', 'Cria uma chave e a instala no console, para conectar sem senha', 'Crea una chiave e la installa sulla console, per collegarsi senza password'],
  'Console ajoutée.': ['Console added.', 'Konsole hinzugefügt.', 'Consola añadida.', 'Console adicionado.', 'Console aggiunta.'],
  'Console ajoutée, mais sans clé SSH.': ['Console added, but without an SSH key.', 'Konsole hinzugefügt, aber ohne SSH-Schlüssel.', 'Consola añadida, pero sin clave SSH.', 'Console adicionado, mas sem chave SSH.', 'Console aggiunta, ma senza chiave SSH.'],
  'Indique l’adresse IP de la console.': ['Enter the console’s IP address.', 'Gib die IP-Adresse der Konsole ein.', 'Indica la dirección IP de la consola.', 'Indique o endereço IP do console.', 'Indica l’indirizzo IP della console.'],
  'Indique le dossier des ROMs sur la carte SD.': ['Enter the ROMs folder on the SD card.', 'Gib den ROM-Ordner auf der SD-Karte an.', 'Indica la carpeta de las ROMs en la tarjeta SD.', 'Indique a pasta das ROMs no cartão SD.', 'Indica la cartella delle ROM sulla scheda SD.'],
  'Plusieurs dossiers de jeux trouvés : choisis celui de la carte.': ['Several game folders found: choose the one on the card.', 'Mehrere Spieleordner gefunden: Wähle den der Karte.', 'Se han encontrado varias carpetas de juegos: elige la de la tarjeta.', 'Várias pastas de jogos encontradas: escolha a do cartão.', 'Trovate più cartelle di giochi: scegli quella della scheda.'],
  'Aucune carte avec un dossier de jeux trouvée. Branche la carte, ou indique son dossier.': ['No card with a games folder found. Insert the card, or enter its folder.', 'Keine Karte mit einem Spieleordner gefunden. Stecke die Karte ein oder gib ihren Ordner an.', 'No se ha encontrado ninguna tarjeta con una carpeta de juegos. Inserta la tarjeta o indica su carpeta.', 'Nenhum cartão com pasta de jogos encontrado. Insira o cartão ou indique a pasta dele.', 'Nessuna scheda con una cartella di giochi trovata. Inserisci la scheda o indica la sua cartella.'],
  'Outils': ['Tools', 'Werkzeuge', 'Herramientas', 'Ferramentas', 'Strumenti'],
  'RetroScrap fonctionne sur un PC neuf : .NET, Visual C++ et DirectX ne sont pas nécessaires. Seuls ces deux outils gratuits peuvent manquer.': ['RetroScrap works on a brand-new PC: .NET, Visual C++ and DirectX aren’t needed. Only these two free tools may be missing.', 'RetroScrap läuft auf einem neuen PC: .NET, Visual C++ und DirectX sind nicht nötig. Nur diese zwei kostenlosen Werkzeuge können fehlen.', 'RetroScrap funciona en un PC nuevo: no hacen falta .NET, Visual C++ ni DirectX. Solo pueden faltar estas dos herramientas gratuitas.', 'O RetroScrap funciona em um PC novo: .NET, Visual C++ e DirectX não são necessários. Só estas duas ferramentas gratuitas podem faltar.', 'RetroScrap funziona su un PC nuovo: .NET, Visual C++ e DirectX non servono. Possono mancare solo questi due strumenti gratuiti.'],
  "Affichage de l'application (Microsoft WebView2)": ['App display (Microsoft WebView2)', 'Anzeige der App (Microsoft WebView2)', 'Visualización de la aplicación (Microsoft WebView2)', 'Exibição do aplicativo (Microsoft WebView2)', 'Visualizzazione dell’app (Microsoft WebView2)'],
  'WebView2 {version} est prêt.': ['WebView2 {version} is ready.', 'WebView2 {version} ist bereit.', 'WebView2 {version} está listo.', 'O WebView2 {version} está pronto.', 'WebView2 {version} è pronto.'],
  'Ferme puis rouvre RetroScrap pour l’utiliser dans sa propre fenêtre.': ['Close and reopen RetroScrap to use it in its own window.', 'Schließe RetroScrap und öffne es erneut, um es in einem eigenen Fenster zu nutzen.', 'Cierra y vuelve a abrir RetroScrap para usarlo en su propia ventana.', 'Feche e abra o RetroScrap de novo para usá-lo na própria janela.', 'Chiudi e riapri RetroScrap per usarlo nella sua finestra.'],
  'Ce composant gratuit de Microsoft manque sur ce PC. Sans lui, RetroScrap s’ouvre dans ton navigateur.': ['This free Microsoft component is missing on this PC. Without it, RetroScrap opens in your browser.', 'Diese kostenlose Microsoft-Komponente fehlt auf diesem PC. Ohne sie öffnet sich RetroScrap in deinem Browser.', 'Falta este componente gratuito de Microsoft en este PC. Sin él, RetroScrap se abre en tu navegador.', 'Este componente gratuito da Microsoft está faltando neste PC. Sem ele, o RetroScrap abre no seu navegador.', 'Su questo PC manca questo componente gratuito di Microsoft. Senza di esso, RetroScrap si apre nel browser.'],
  'Installer WebView2': ['Install WebView2', 'WebView2 installieren', 'Instalar WebView2', 'Instalar o WebView2', 'Installa WebView2'],
  'Page officielle': ['Official page', 'Offizielle Seite', 'Página oficial', 'Página oficial', 'Pagina ufficiale'],
  'Téléchargement depuis Microsoft…': ['Downloading from Microsoft…', 'Wird von Microsoft heruntergeladen…', 'Descargando desde Microsoft…', 'Baixando da Microsoft…', 'Download da Microsoft…'],
  'Installation… (une à deux minutes, selon la connexion)': ['Installing… (one to two minutes, depending on the connection)', 'Wird installiert… (ein bis zwei Minuten, je nach Verbindung)', 'Instalando… (uno o dos minutos, según la conexión)', 'Instalando… (um a dois minutos, dependendo da conexão)', 'Installazione… (uno o due minuti, a seconda della connessione)'],
  // Forme de la console, clé SteamGridDB
  'Forme de la console': ['Console shape', 'Form der Konsole', 'Forma de la consola', 'Formato do console', 'Forma della console'],
  'Horizontale': ['Horizontal', 'Horizontal', 'Horizontal', 'Horizontal', 'Orizzontale'],
  'Verticale': ['Vertical', 'Vertikal', 'Vertical', 'Vertical', 'Verticale'],
  'À clapet': ['Clamshell', 'Klappbar', 'Plegable', 'Dobrável', 'A conchiglia'],
  'Double écran': ['Dual screen', 'Zwei Displays', 'Doble pantalla', 'Tela dupla', 'Doppio schermo'],
  'Coulissante': ['Slider', 'Slider', 'Deslizante', 'Deslizante', 'Scorrevole'],
  'Obtenir ma clé gratuite': ['Get my free key', 'Meinen kostenlosen Schlüssel holen', 'Obtener mi clave gratuita', 'Obter minha chave gratuita', 'Ottieni la mia chiave gratuita'],
  "La page de ta clé s'ouvre dans ton navigateur : connecte-toi avec ton compte Steam, copie la clé, puis colle-la ici.": ['Your key’s page opens in your browser: sign in with your Steam account, copy the key, then paste it here.', 'Die Seite mit deinem Schlüssel öffnet sich in deinem Browser: Melde dich mit deinem Steam-Konto an, kopiere den Schlüssel und füge ihn hier ein.', 'La página de tu clave se abre en tu navegador: inicia sesión con tu cuenta de Steam, copia la clave y pégala aquí.', 'A página da sua chave abre no seu navegador: entre com sua conta Steam, copie a chave e cole-a aqui.', 'La pagina della tua chiave si apre nel browser: accedi con il tuo account Steam, copia la chiave e incollala qui.'],
  'Reprendre': ['Resume', 'Fortsetzen', 'Reanudar', 'Retomar', 'Riprendi'],
  'La console ne répond plus : reprise automatique dès son retour ({time}).': ['The console isn’t responding: the transfer resumes by itself as soon as it’s back ({time}).', 'Die Konsole antwortet nicht: Die Übertragung geht von selbst weiter, sobald sie zurück ist ({time}).', 'La consola no responde: la transferencia seguirá sola en cuanto vuelva ({time}).', 'O console não responde: a transferência continua sozinha assim que ele voltar ({time}).', 'La console non risponde: il trasferimento riprende da solo appena torna ({time}).'],
  'En pause : la console ne répond plus. Ce qui est envoyé est gardé : rallume-la ou rapproche-la du Wi-Fi, puis clique sur Reprendre.': ['Paused: the console isn’t responding. What’s already sent is kept: turn it back on or move it closer to the Wi-Fi, then click Resume.', 'Pausiert: Die Konsole antwortet nicht. Bereits Gesendetes bleibt erhalten: Schalte sie wieder ein oder bringe sie näher ans WLAN und klicke dann auf Fortsetzen.', 'En pausa: la consola no responde. Lo ya enviado se conserva: enciéndela o acércala al Wi-Fi y pulsa Reanudar.', 'Em pausa: o console não responde. O que já foi enviado fica salvo: ligue-o ou aproxime-o do Wi-Fi e clique em Retomar.', 'In pausa: la console non risponde. Ciò che è già stato inviato resta: riaccendila o avvicinala al Wi-Fi, poi clicca su Riprendi.'],
  'Chercher': ['Search', 'Suchen', 'Buscar', 'Procurar', 'Cerca'],
  'Chercher les consoles allumées sur le réseau': ['Look for consoles that are on, on your network', 'Eingeschaltete Konsolen im Netzwerk suchen', 'Buscar las consolas encendidas en la red', 'Procurar os consoles ligados na rede', 'Cerca le console accese sulla rete'],
  'Recherche sur le réseau… (quelques secondes)': ['Searching the network… (a few seconds)', 'Netzwerk wird durchsucht… (einige Sekunden)', 'Buscando en la red… (unos segundos)', 'Procurando na rede… (alguns segundos)', 'Ricerca sulla rete… (qualche secondo)'],
  'Appareil sans nom': ['Unnamed device', 'Gerät ohne Namen', 'Dispositivo sin nombre', 'Dispositivo sem nome', 'Dispositivo senza nome'],
  'déjà enregistrée': ['already saved', 'bereits gespeichert', 'ya guardada', 'já salvo', 'già salvata'],
  'nouvelle adresse de cette console': ['new address of this console', 'neue Adresse dieser Konsole', 'nueva dirección de esta consola', 'novo endereço deste console', 'nuovo indirizzo di questa console'],
  'Ta console n’est pas dans la liste ? Vérifie que le Wi-Fi et SSH sont activés dans ses réglages, puis relance la recherche.': ['Your console isn’t in the list? Check that Wi-Fi and SSH are turned on in its settings, then search again.', 'Deine Konsole ist nicht in der Liste? Prüfe, ob WLAN und SSH in ihren Einstellungen aktiviert sind, und suche erneut.', '¿Tu consola no está en la lista? Comprueba que el Wi-Fi y SSH estén activados en sus ajustes y vuelve a buscar.', 'Seu console não está na lista? Verifique se o Wi-Fi e o SSH estão ativados nas configurações dele e procure de novo.', 'La tua console non è nell’elenco? Controlla che Wi-Fi e SSH siano attivi nelle sue impostazioni, poi ripeti la ricerca.'],
  'Aucune console trouvée. Vérifie qu’elle est allumée, sur le même réseau que ce PC, et que SSH est activé dans ses réglages.': ['No console found. Check that it’s on, on the same network as this PC, and that SSH is turned on in its settings.', 'Keine Konsole gefunden. Prüfe, ob sie eingeschaltet und im selben Netzwerk wie dieser PC ist und ob SSH in ihren Einstellungen aktiviert ist.', 'No se ha encontrado ninguna consola. Comprueba que esté encendida, en la misma red que este PC, y que SSH esté activado en sus ajustes.', 'Nenhum console encontrado. Verifique se ele está ligado, na mesma rede que este PC, e se o SSH está ativado nas configurações dele.', 'Nessuna console trovata. Controlla che sia accesa, sulla stessa rete di questo PC, e che SSH sia attivo nelle sue impostazioni.'],
  'Adresse {ip} reprise. Complète le mot de passe si besoin, puis enregistre.': ['Address {ip} filled in. Enter the password if needed, then save.', 'Adresse {ip} übernommen. Gib bei Bedarf das Passwort ein und speichere.', 'Dirección {ip} copiada. Completa la contraseña si hace falta y guarda.', 'Endereço {ip} preenchido. Complete a senha se necessário e salve.', 'Indirizzo {ip} inserito. Completa la password se serve, poi salva.'],

  // --- Unités ---
  'o': ['B', 'B', 'B', 'B', 'B'],
  'Ko': ['KB', 'KB', 'KB', 'KB', 'KB'],
  'Mo': ['MB', 'MB', 'MB', 'MB', 'MB'],
  'Go': ['GB', 'GB', 'GB', 'GB', 'GB'],
  // Mises à jour de RetroScrap
  'Mises à jour de RetroScrap': ['RetroScrap updates', 'RetroScrap-Updates', 'Actualizaciones de RetroScrap', 'Atualizações do RetroScrap', 'Aggiornamenti di RetroScrap'],
  'Vérifier à chaque ouverture': ['Check every time RetroScrap opens', 'Bei jedem Start prüfen', 'Comprobar cada vez que se abre', 'Verificar sempre que abrir', 'Controlla a ogni apertura'],
  'Vérifier maintenant': ['Check now', 'Jetzt prüfen', 'Comprobar ahora', 'Verificar agora', 'Controlla ora'],
  'Nouvelle version de RetroScrap': ['New version of RetroScrap', 'Neue Version von RetroScrap', 'Nueva versión de RetroScrap', 'Nova versão do RetroScrap', 'Nuova versione di RetroScrap'],
  'RetroScrap redémarre tout seul à la fin. Tes consoles, tes réglages et tes sauvegardes sont gardés.': ['RetroScrap restarts by itself when it’s done. Your consoles, settings and saves are kept.', 'RetroScrap startet am Ende von selbst neu. Deine Konsolen, Einstellungen und Spielstände bleiben erhalten.', 'RetroScrap se reinicia solo al terminar. Se conservan tus consolas, ajustes y partidas guardadas.', 'O RetroScrap reinicia sozinho no final. Seus consoles, configurações e saves são mantidos.', 'RetroScrap si riavvia da solo alla fine. Console, impostazioni e salvataggi vengono mantenuti.'],
  'Voir les nouveautés': ['See what’s new', 'Neuerungen ansehen', 'Ver las novedades', 'Ver as novidades', 'Vedi le novità'],
  'Plus tard': ['Later', 'Später', 'Más tarde', 'Mais tarde', 'Più tardi'],
  'Mettre à jour': ['Update', 'Aktualisieren', 'Actualizar', 'Atualizar', 'Aggiorna'],
  'Mettre à jour…': ['Update…', 'Aktualisieren…', 'Actualizar…', 'Atualizar…', 'Aggiorna…'],
  'Mise à jour prête': ['Update ready', 'Update bereit', 'Actualización lista', 'Atualização pronta', 'Aggiornamento pronto'],
  'Version {version} disponible': ['Version {version} available', 'Version {version} verfügbar', 'Versión {version} disponible', 'Versão {version} disponível', 'Versione {version} disponibile'],
  'La version {latest} est disponible. Tu utilises la {current}.': ['Version {latest} is available. You’re using {current}.', 'Version {latest} ist verfügbar. Du verwendest {current}.', 'La versión {latest} está disponible. Usas la {current}.', 'A versão {latest} está disponível. Você usa a {current}.', 'La versione {latest} è disponibile. Stai usando la {current}.'],
  'RetroScrap {version} est à jour.': ['RetroScrap {version} is up to date.', 'RetroScrap {version} ist aktuell.', 'RetroScrap {version} está actualizado.', 'O RetroScrap {version} está atualizado.', 'RetroScrap {version} è aggiornato.'],
  'RetroScrap est à jour.': ['RetroScrap is up to date.', 'RetroScrap ist aktuell.', 'RetroScrap está actualizado.', 'O RetroScrap está atualizado.', 'RetroScrap è aggiornato.'],
  'RetroScrap a été mis à jour : version {version}.': ['RetroScrap was updated to version {version}.', 'RetroScrap wurde auf Version {version} aktualisiert.', 'RetroScrap se ha actualizado a la versión {version}.', 'O RetroScrap foi atualizado para a versão {version}.', 'RetroScrap è stato aggiornato alla versione {version}.'],
  'Téléchargement…': ['Downloading…', 'Wird heruntergeladen…', 'Descargando…', 'Baixando…', 'Download in corso…'],
  'La mise à jour est prête. Attends la fin du transfert ou du scrap automatique, puis redémarre.': ['The update is ready. Wait for the copy or auto scrape to finish, then restart.', 'Das Update ist bereit. Warte, bis die Übertragung oder das automatische Scrapen fertig ist, und starte dann neu.', 'La actualización está lista. Espera a que termine la copia o el scrap automático y reinicia.', 'A atualização está pronta. Espere a cópia ou o scrape automático terminar e reinicie.', 'L’aggiornamento è pronto. Attendi la fine della copia o dello scrape automatico, poi riavvia.'],
  'La mise à jour est prête. RetroScrap va se fermer, puis se rouvrir tout seul.': ['The update is ready. RetroScrap will close, then reopen by itself.', 'Das Update ist bereit. RetroScrap wird geschlossen und öffnet sich von selbst wieder.', 'La actualización está lista. RetroScrap se cerrará y se volverá a abrir solo.', 'A atualização está pronta. O RetroScrap vai fechar e abrir de novo sozinho.', 'L’aggiornamento è pronto. RetroScrap si chiuderà e si riaprirà da solo.'],
  'RetroScrap se ferme et se rouvre dans quelques secondes…': ['RetroScrap is closing and will reopen in a few seconds…', 'RetroScrap wird geschlossen und öffnet sich in wenigen Sekunden wieder…', 'RetroScrap se cierra y se volverá a abrir en unos segundos…', 'O RetroScrap está fechando e vai abrir de novo em alguns segundos…', 'RetroScrap si chiude e si riapre tra pochi secondi…'],
  'RetroScrap ne peut pas se remplacer tout seul ici. Télécharge la nouvelle version, ferme RetroScrap, puis remplace l’ancien fichier.': ['RetroScrap can’t replace itself here. Download the new version, close RetroScrap, then replace the old file.', 'RetroScrap kann sich hier nicht selbst ersetzen. Lade die neue Version herunter, schließe RetroScrap und ersetze dann die alte Datei.', 'RetroScrap no puede reemplazarse solo aquí. Descarga la nueva versión, cierra RetroScrap y sustituye el archivo antiguo.', 'O RetroScrap não consegue se substituir sozinho aqui. Baixe a nova versão, feche o RetroScrap e substitua o arquivo antigo.', 'RetroScrap non può sostituirsi da solo qui. Scarica la nuova versione, chiudi RetroScrap e sostituisci il vecchio file.'],
  'Ouvrir la page de téléchargement': ['Open the download page', 'Download-Seite öffnen', 'Abrir la página de descarga', 'Abrir a página de download', 'Apri la pagina di download'],
  'Redémarrer maintenant': ['Restart now', 'Jetzt neu starten', 'Reiniciar ahora', 'Reiniciar agora', 'Riavvia ora'],
};

/** Langue choisie dans les Paramètres, sinon celle de Windows si elle est prise en charge, sinon l'anglais. */
function pickLang() {
  let saved = null;
  try { saved = localStorage.getItem('lang'); } catch { /* stockage indisponible */ }
  if (saved && LANGS[saved]) return saved;
  const system = (navigator.language || 'en').slice(0, 2).toLowerCase();
  return LANGS[system] ? system : 'en';
}

const LANG = pickLang();
const LOCALE = LOCALES[LANG];
document.documentElement.lang = LANG;

function t(key, vars) {
  let text = key;
  if (LANG !== 'fr') text = I18N[key]?.[LANG_ORDER.indexOf(LANG)] ?? key;
  if (vars) text = text.replace(/\{(\w+)\}/g, (match, name) => (name in vars ? String(vars[name]) : match));
  return text;
}

/** Ajoute la langue aux requêtes : le serveur traduit ses messages d'erreur. */
function withLang(init) {
  const result = { ...(init ?? {}) };
  result.headers = { ...(result.headers ?? {}), 'X-Lang': LANG };
  return result;
}

/*
 * Traduit les textes fixes de la page (index.html). Un symbole en tête (↻, 📁, ＋…) et les espaces sont gardés tels quels ;
 * le reste du texte sert de clé.
 */
function translateDom(root = document.body) {
  if (LANG === 'fr') return;
  const split = (value) => {
    const match = value.match(/^([\s\p{S}\p{Pd}\p{Po}]*)([\s\S]*?)(\s*)$/u);
    return match ? [match[1], match[2], match[3]] : ['', value, ''];
  };
  const translate = (value) => {
    const [prefix, core, suffix] = split(value);
    return core && I18N[core] ? prefix + t(core) + suffix : null;
  };
  const walker = document.createTreeWalker(root, NodeFilter.SHOW_TEXT);
  for (let node = walker.nextNode(); node; node = walker.nextNode()) {
    const translated = translate(node.nodeValue);
    if (translated !== null) node.nodeValue = translated;
  }
  for (const element of root.querySelectorAll('[title], [placeholder], [aria-label]')) {
    for (const attribute of ['title', 'placeholder', 'aria-label']) {
      const value = element.getAttribute(attribute);
      const translated = value && translate(value);
      if (translated) element.setAttribute(attribute, translated);
    }
  }
}

/** Liste des langues dans les Paramètres ; changer de langue recharge l'interface. */
function fillLanguages() {
  const select = document.getElementById('langSelect');
  if (!select) return;
  select.replaceChildren(...Object.entries(LANGS).map(([code, name]) => {
    const option = document.createElement('option');
    option.value = code;
    option.textContent = name;
    return option;
  }));
  select.value = LANG;
  select.addEventListener('change', () => {
    try { localStorage.setItem('lang', select.value); } catch { /* stockage indisponible */ }
    location.reload();
  });
}

/** « Étiquette : valeur » — espace avant les deux-points en français seulement. */
const colon = (label, value) => (LANG === 'fr' ? `${label} : ${value}` : `${label}: ${value}`);
