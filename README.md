<p align="center">
  <img src="src/ui/logo.png" alt="RetroScrap" width="280">
</p>

<h3 align="center">Manage your retro handheld from your Windows PC or your Android device.</h3>

<p align="center">
  Games, saves, files, pictures, videos and descriptions: everything in one window,<br>
  over Wi-Fi or straight on the console's SD card.
</p>

<p align="center">
  <a href="#-quick-start">Quick start</a> ·
  <a href="#-android-app">Android app</a> ·
  <a href="#-how-do-i">How do I…?</a> ·
  <a href="#-something-went-wrong">Troubleshooting</a> ·
  <a href="#-is-it-safe">Is it safe?</a>
</p>

![RetroScrap](docs/screenshots/en/main.png)

<p align="center">
  <a href="https://github.com/badcats72/RetroScrap/releases/latest"><b>⬇️ Download for Windows (RetroScrap.exe)</b></a><br>
  <sub>Windows 10 / 11 (64-bit) · portable, nothing to install</sub>
</p>

<p align="center">
  <a href="https://github.com/badcats72/RetroScrap/releases/download/android-v1.0.1/RetroScrap.apk"><b>⬇️ Download for Android (RetroScrap.apk)</b></a><br>
  <sub>Android 11 or later (64-bit) · phones, tablets and Android handhelds</sub>
</p>

> 🎉 **RetroScrap is now on Android too.** Use it on your phone, or directly on an Android handheld such as the AYN Thor, with both of its screens. [See what it can do](#-android-app).
>
> Tested on real consoles with Knulli and ROCKNIX, and on an AYN Thor; the other systems follow their official documentation. Feedback is welcome!

---

## ✨ What it does

**🎮 Manages your console**

- 📦 **Copies games for you:** drag ROMs or PortMaster ports onto the window. If the Wi-Fi drops, the copy picks up where it left off.
- 💾 **Moves your saves:** export a save to your PC, or import one from an emulator or another console.
- 🔎 **Finds saves online:** search the saves shared by other players (100% complete, all characters…) and put one on your console in a few clicks.
- 💽 **Shows the space left on the card**, always visible at the top of the window. The bar turns orange, then red, when the card is almost full, and RetroScrap warns you before a copy that wouldn't fit.
- 🔋 **Shows the console's battery level** next to it, when connected over Wi-Fi.
- 🩺 **Explains crashes:** a game won't start? RetroScrap reads the console's logs and tells you what went wrong.
- 📁 **Shows your console's files:** open, add, rename, download or delete them, without taking the SD card out.
- 🧰 **Keeps your lists tidy:** rename, hide or delete games, and hide the systems you don't use.

**🖼️ Makes its menu look great**

- ✨ **Fills in everything by itself:** one click finds the missing pictures, logos, videos and descriptions for all your games.
- 🖼️ **Adds artwork to your games:** a picture, a logo and a short video for each game, so your console's menu looks like a real game library.
- 📝 **Adds descriptions and release dates**, found automatically.
- 👀 **Lets you choose:** prefer to pick them yourself? See every suggestion, game by game, before anything is changed.

No account is needed to get started, and nothing is installed on your console.

---

## ✅ What you need

*For the Windows version. For the Android one, see [Android app](#-android-app).*

| | |
|---|---|
| 💻 **A Windows 10 or 11 PC (64-bit)** | RetroScrap is a single program: nothing to install. |
| 🎮 **A handheld running one of these systems** | Knulli · Batocera · ROCKNIX · AmberELEC · ArkOS / dArkOS · RogueOS<br>Android handhelds too, with [an FTP app](#connect-an-android-handheld) |
| 📶 **Wi-Fi** or 💾 **an SD card reader** | Over Wi-Fi, the console and the PC must be on the same network. |
| 🎬 **FFmpeg**, only for videos | A free tool. RetroScrap installs it for you in one click the first time you make a video. [More details](#set-up-videos-ffmpeg). |

> ℹ️ RetroScrap's window uses **Microsoft Edge WebView2**, which is built into Windows 11 and most up-to-date Windows 10 PCs. If it's missing, RetroScrap offers to install it for you. Nothing else is needed: no .NET, no Visual C++, no DirectX.
>
> ℹ️ muOS is not supported yet: it stores its pictures in a different way.

---

## 🚀 Quick start

1. **[Download `RetroScrap.exe`](https://github.com/badcats72/RetroScrap/releases/latest) and double-click it.** The first time, Windows may warn you ([see why](#starting-retroscrap)), and the **⚙ Settings** window opens by itself.
2. **Add your console:** turn it on, connect it to your Wi-Fi, then click **📡 Find the console on the network automatically**. RetroScrap fills in everything it can, and you just give it a name. See [how to connect over Wi-Fi](#connect-my-console-over-wi-fi) if it isn't found.
3. Click **✨ Auto scrape** above the game list, choose what you want (pictures, logos…) and for which systems, then click **Start**.
4. When it's done, click **⟳ Reload the console**. Your console's menu now shows the new pictures.

That's it! A game wasn't found, or you'd like another picture? Click the game, then a box (*Image*, *Logo* or *Video*), and pick the suggestion you like. The rest of this page explains each feature in detail.

---

## 📱 Android app

The same RetroScrap, made for touch screens and for the buttons of a handheld.

<p align="center">
  <img src="docs/screenshots/en/android-phone.png" alt="RetroScrap on a phone: game list, game page and Auto scrape" width="820">
</p>

### What you can do with it

- 🎮 **Manage the games on the device itself**, in its memory or on its SD card. RetroScrap adds pictures for the **Cocoon** launcher, or for any launcher that reads a `gamelist.xml` file in each system's folder.
- 📶 **Manage another handheld over Wi-Fi**, without a PC: the same systems as on Windows (Knulli, Batocera, ROCKNIX…). It can also be an Android handheld that runs an *FTP server* app.
- ✨ **Everything you do on Windows:** pictures, logos, descriptions, Auto scrape, saves, files, renaming, hiding, deleting and crash checks. See [what's different](#what-is-different-from-the-windows-version).

### Install it

1. On your Android device, **[download `RetroScrap.apk`](https://github.com/badcats72/RetroScrap/releases/download/android-v1.0.1/RetroScrap.apk)** and open it.
2. Android asks you to **allow your browser to install apps**: that's normal for an app that doesn't come from the Play Store. Accept, then tap **Install**. If Play Protect says it doesn't know the app, choose to install it anyway.
3. Open RetroScrap. A short introduction helps you choose the language, the colors and the buttons, then asks **where your games are**:
   - **Manage the games on this device:** Android opens a page where you allow RetroScrap to access your files. RetroScrap then finds your games folder.
   - **Find the console on the network automatically:** for another handheld on the same Wi-Fi. See [how to connect over Wi-Fi](#connect-my-console-over-wi-fi).

### Two screens

On a handheld with two screens, the bottom one shows your games and the top one shows the selected game in full size. Are they the wrong way round? Tap **⇅** on the top screen, or use **Settings → Appearance → Swap the two screens**.

<p align="center">
  <img src="docs/screenshots/en/android-thor.png" alt="RetroScrap on a dual-screen handheld: the game at the top, the list at the bottom" width="560">
</p>

### With the buttons

| Button | What it does |
|---|---|
| **D-pad / stick** | Move around |
| **A** / **B** | Open / go back |
| **L1** / **R1** | Previous or next tab. On a game: previous or next game |
| **X** / **Y** | Menu / search |
| **Start** | Save |

You prefer A and B, or X and Y, the other way round? Change them in **Settings → Appearance**.

### What is different from the Windows version

- **Videos:** you can watch or remove the video of a game, but not add one. Use the Windows version for that.
- **Cocoon:** RetroScrap handles its pictures (icon, logo, screenshot and banner). Titles, descriptions and hidden games are managed in Cocoon itself.
- **Archives:** a save inside a `.zip` is read directly, but not in a `.7z` or `.rar`: extract it first.
- **Folders:** Android lets you pick several files at once, but not a whole folder.
- **Files you download or export** go to the **Download** folder of the device.

### Update the Android app

RetroScrap tells you when a new version is out. Tap **Update**, then confirm when Android asks. Your consoles and settings are kept.

> ℹ️ The Windows and Android versions have their own version numbers. Both are on the [releases page](https://github.com/badcats72/RetroScrap/releases): `RetroScrap.exe` is for Windows, `RetroScrap.apk` is for Android.

---

## 📖 How do I…?

*These explanations are written for the Windows version. The Android app works the same way: tap instead of clicking.*

### Connect my console over Wi-Fi

RetroScrap talks to your console with **SSH**, a standard way to reach a Linux device over the network.

1. **Turn on Wi-Fi on the console** and connect it to the same network as your PC.
2. **Make sure SSH is on** (see the table below).
3. In RetroScrap, open **⚙ Settings → Add a console** and click **📡 Find the console on the network automatically**.
4. If several consoles are found, click yours. RetroScrap tries the original user and password, recognises the system and finds the games folder. If your console has its own password, it asks you for it.
5. Give your console a name and click **Add this console**. That's it!

<img src="docs/screenshots/en/crop-settings.png" alt="Adding a console in Settings" width="720">

| System | Where to turn on SSH | User | Original password |
|---|---|---|---|
| Knulli | System settings → Services | `root` | `linux` |
| Batocera | Already on | `root` | `linux` |
| ROCKNIX | Network settings | `root` | `rocknix` (shown in the system settings) |
| AmberELEC | Already on | `root` | `amberelec` (`351elec` on older versions) |
| ArkOS / dArkOS | Options → Enable Remote Services | `ark` | `ark` |

**Not found?** Open **Enter the console's login details by hand**. You only need a name and the IP address, which is shown in the console's network settings and looks like `192.168.1.42`. Leave the user and password empty if you never changed them.

**Tired of typing a password?** RetroScrap can install an *SSH key* on the console: tick the box when you add it, or later use **⚙ Settings → your console → Advanced options → 🔑 Install automatically**. It's optional. Some consoles refuse keys (Knulli and Batocera when the card is exFAT): RetroScrap tells you, and keeps using the saved password.

> 🔒 Your password is encrypted with your Windows account and never leaves your PC.

When RetroScrap opens, it asks which console you want. It only connects to the one you choose, and remembers the size and place of its window.

Each console has a small icon: *horizontal*, *vertical*, *clamshell*, *dual screen*, *slider* or *other*. RetroScrap guesses it from the console's name or model; you can change it in **⚙ Settings**.

### Connect an Android handheld

The simplest way is to install the [Android app](#-android-app) on the handheld itself. To manage it from your PC instead:

1. On the handheld, install an *FTP server* app (for example *WiFi FTP Server*), start it and keep it open.
2. In RetroScrap, open **⚙ Settings → Add a console** and click **📡 Find the console on the network automatically**.
3. If RetroScrap asks for a login and a password, they are shown in the FTP app.

RetroScrap finds the games folder and adds pictures for the **Cocoon** launcher, or for any launcher that reads a `gamelist.xml` file in each system's folder.

> 🔒 FTP isn't encrypted: use it only at home, on your own Wi-Fi, and close the FTP app when you're done.

### Use the SD card instead of Wi-Fi

No Wi-Fi? Put the console's SD card in your PC. In **⚙ Settings → Add a console**, click **💾 The SD card is in the PC**. RetroScrap looks for the card's games folder; you can also type it (for example `E:\roms`).

Everything works the same way. When you're done, use **Eject** in Windows before removing the card, then put it back in the console.

> ⚠️ Windows can only open cards (or partitions) formatted as **FAT32 or exFAT**. Some systems keep the games on a Linux partition (ext4) that Windows can't read: if no `roms` folder shows up, use Wi-Fi instead.

### Complete all my games automatically

Click **✨ Auto scrape** above the game list.

<img src="docs/screenshots/en/crop-auto.png" alt="Auto scrape: what to get, which kind of image, which systems" width="640">

1. **Choose what to get:** image, logo, video, description, or any mix of these. Videos take longer, so they are off at first.
2. **Choose the kind of image you prefer:** a gameplay picture, the title screen, the box art, or an official artwork. If a game doesn't have that kind, RetroScrap uses another one (untick the box if you'd rather leave it empty).
3. **Choose the systems**, then click **Start**.

RetroScrap works through the games on its own and shows each result. You can keep using it in the meantime: click **Keep going in the background** and follow the progress at the top of the window. **Stop** ends it at any time, and everything already found is kept.

<img src="docs/screenshots/en/crop-autorun.png" alt="Auto scrape results" width="640">

- **What's already there is never replaced**, so you can run it again whenever you add games.
- When RetroScrap isn't sure it found the right game, it adds nothing rather than a wrong picture. Those games are listed under **To finish by hand**: click one to open it and choose yourself.
- Hidden games are skipped.

> 💡 A free [SteamGridDB key](#get-logos-from-steamgriddb-optional-free) helps a lot to find logos.

### Add a picture or a logo to a game

1. Pick a game in the list.
2. Click the **Image** box (or **Logo**).
3. Scroll down: suggestions from several websites appear. **Click the one you like.**
4. Click **Save to the console**.

<img src="docs/screenshots/en/crop-media.png" alt="Image, logo and video boxes" width="720">

- The **Image** box only suggests wide pictures that fit retro screens well (4:3 first). Use **Show first** to start with gameplay pictures, title screens, box art or artwork.
- The first 12 suggestions are shown right away. Click **Show more** below them to see the others.
- Didn't find the right game? Change the name in the **Search** box, for example its English name, and press **Search**.
- Want your own picture? Open **Add my own image or video**: paste an image address, pick a file from your PC, or copy an image and press **Ctrl+V**.
- Changed your mind? The **✕** on a box removes that picture.

### Set up videos (FFmpeg)

To cut and shrink video clips, RetroScrap uses **[FFmpeg](https://ffmpeg.org/)**, a free and widely used video tool. It isn't included in RetroScrap, so it's needed only if you want videos.

**The easy way:** the first time you open the **Video** box (or in **⚙ Settings → Tools**), click **Install FFmpeg**. RetroScrap downloads the official Windows build from [gyan.dev](https://www.gyan.dev/ffmpeg/builds/) (about 120 MB), checks that the file isn't damaged, and keeps only `ffmpeg.exe` (in `%LOCALAPPDATA%\RetroScrap\tools`). It takes one or two minutes.

**Prefer to install it yourself?** Any of these works. Then click **Check again** in RetroScrap:

- With **winget** (built into Windows 10 and 11), in a terminal:
  ```powershell
  winget install Gyan.FFmpeg.Essentials
  ```
- **By hand:** download `ffmpeg-release-essentials.zip` from [gyan.dev](https://www.gyan.dev/ffmpeg/builds/), open it, and copy `bin\ffmpeg.exe` into a folder named `tools` next to `RetroScrap.exe`.
- **Already have FFmpeg?** If `ffmpeg.exe` is in your `PATH` (Chocolatey, Scoop, another program…), RetroScrap finds it on its own.

<img src="docs/screenshots/en/crop-ffmpeg.png" alt="Installing FFmpeg from RetroScrap" width="720">

### Add a video

1. Pick a game and click the **Video** box. (First time? [Set up FFmpeg](#set-up-videos-ffmpeg).)
2. Click a trailer in the suggestions (from Steam or Archive.org).
3. Choose where the clip starts (for example `1:30`), then click **Prepare the video**.
4. After a few seconds the clip appears in the Video box. Click **Save to the console**.

<img src="docs/screenshots/en/crop-video.png" alt="Preparing a video clip" width="720">

Clips last 30 seconds and are made small for handhelds (about 1 MB). Black bars around the picture are removed automatically.

> 💡 A clip you already made is offered again for a game with a similar name on any of your consoles, so you never make it twice.

### Add a description and a release date

Open **Description and date** under the boxes. Suggestions from Steam and Wikipedia appear in your language: click **Use the text** and **Date**, or write your own. Then save.

<img src="docs/screenshots/en/desc.png" alt="Description and release date suggestions" width="720">

### See which games are missing something

Each game in the list has four small icons: **picture**, **logo**, **video** and **description**. A coloured icon means it's there, a grey one means it's missing.

<img src="docs/screenshots/en/crop-icons.png" alt="Status icons in the game list" width="420">

Tick **Missing images** above the list to show only the games that still need a picture or a logo. Then use **Save and next ▸** instead of **Save to the console**: it saves and opens the next incomplete game for you.

### Make my changes show up on the console

Your console reads its game list when it starts its menu. After saving, click **⟳ Reload the console** at the top: the menu refreshes by itself.

With the SD card, simply put the card back in the console and turn it on.

### Copy new games to my console

**Drag your ROM files from Windows onto the game list.** They are copied into the system you selected on the left. A progress bar shows the time left.

<img src="docs/screenshots/en/crop-progress.png" alt="Copy progress with time left" width="480">

- **PortMaster ports:** select **Ports**, then drop the `.sh` file **and** its folder together.
- If a file already exists on the console, RetroScrap asks whether to replace it.
- Then click **⟳ Reload the console** so the new games appear.

**Weak or slow Wi-Fi?** Just leave it running. If the console drops off the network, RetroScrap waits and carries on from the same point as soon as it's back, even in the middle of a 4 GB file. After 30 minutes without an answer, the copy pauses: click **Resume** when the console is back.

![Dropping games onto the list](docs/screenshots/en/upload.png)

### Import, export or restore a save

Click a game, then **💾 Saves**. The window lists everything the game has saved on the console: the game's own save, save states, a PSP save, or the save folder of a PortMaster port.

<img src="docs/screenshots/en/crop-saves.png" alt="Saves window: import, export and safety copies" width="640">

**Export:** click **Export** next to a save. It goes to your *Downloads* folder: a single file you can use in an emulator, or a `.zip` when there are several files.

**Import:**
1. **Quit the game on the console first.** A running game writes its old save back when it closes.
2. Click **Import a save…**, or drop the file, folder or `.zip` onto the window.
3. RetroScrap shows what will be copied and what it replaces. Check it, then click **Import**.

You don't need to rename anything: `Pokemon Gold (Europe).sav` takes the name and extension your console expects for the game you opened.

**Changed your mind?** Before replacing or deleting a save, RetroScrap keeps a copy on your PC. Open **Safety copies on this PC** and click **Put back on the console**. The last 10 copies are kept for each game.

- **From one console to another:** export on the first, choose the second at the top of the window, open the same game and import the `.zip`.
- **PSP:** import the whole save folder (its name looks like `ULES00000`).
- **PortMaster ports:** each port keeps its saves in its own way. If RetroScrap doesn't find them, click **Choose the folder…** and show it where they are.
- **Save states** only work with the emulator that made them. To move a game to another device, prefer the game's own save.

### Find a 100% save online

Lost your progress, or just want everything unlocked? RetroScrap can search the saves that other players have shared.

<img src="docs/screenshots/en/crop-find.png" alt="Saves found online, with their description and region" width="640">

1. **Quit the game on the console first.**
2. Click the game, then **💾 Saves**, then **🔎 Search online…**.
3. Pick a save and click **Choose**. RetroScrap converts it if needed and shows what it will copy.
4. Click **Import**, then start the game.

- **Your file can have any name.** `Grand Theft Auto - Advance`, `Grand Theft Auto Advance US1.0` or a French or German title: they all find the same game. Nothing found? Type the English title, or a shorter one.
- **Know what you're importing.** Each save shows its author's own description, how far it goes (*100%*, *Game finished*, *Content unlocked*…), who shared it, when, and the site it comes from. **↗** opens that page. These labels are read from the description: RetroScrap doesn't check the save itself.
- **Prefer “same version” or “same region”.** A save marked “other region” may not work with your game.
- **Systems covered:** Game Boy, Game Boy Color, Game Boy Advance, DS, NES, SNES, Nintendo 64, Mega Drive, PlayStation and PSP. Some games have dozens of saves, others none.
- **DS and Game Boy Advance:** RetroScrap also lists the saves shared on GBAtemp. That site doesn't allow automatic downloads: click **Open the page**, download the save yourself, then drop the file onto the window.
- **“This game does not save anything”:** many Game Boy games have no save memory and use passwords instead. RetroScrap reads it in the ROM and tells you, so you don't search for nothing.
- **The first search is slower:** the lists of the collections are downloaded once, then kept for the next searches.
- These saves come from other players: RetroScrap can't test them. If one doesn't work, your previous save is in **Safety copies on this PC**.
- **Nothing in the list?** Click **Search with Google**, download a save, and drop the file onto the window. Files made by old accessories (`.duc`, `.dst`, `.gsv`, `.sps`, `.xps`, `.gme`…) are converted for you.

### Find out why a game crashes

A game closes right away, or never starts? RetroScrap can look for the reason. It only reads, it never changes anything.

1. On the console, launch the game and let it fail. Most systems only keep the log of the **last game launched**.
2. In RetroScrap, click the game, then **🩺 Check**. To look at everything at once, use the **🩺 Check** button at the top of the window.
3. Read the result: what went wrong, what to do about it, and the lines of the log that show it.

<img src="docs/screenshots/en/crop-check.png" alt="A port that is missing a component, with the reason and what to do" width="640">

It checks:

- **PortMaster ports:** the log that each port keeps in its folder. It recognizes crashes, missing components, a system that is too old, missing files, a full SD card, and more.
- **The last game launched:** the console's own log, on Knulli, Batocera, ROCKNIX and AmberELEC. The last two only keep it while they are on, so use Wi-Fi. ArkOS doesn't keep one: only its ports are checked.
- **Game files:** empty files, unfinished copies, missing tracks, and `.chd` files compressed in a way your emulators can't read.

**Need help from someone?** Click **Copy the report** and paste it on a forum or Discord. IP addresses, e-mails and passwords are removed from it.

> A game closed with **Select + Start** is listed under *Nothing serious*. That's normal: it isn't a crash.

### Rename a game

Click **✎ Rename…** above the game. RetroScrap renames the file, its pictures and its saves, so you don't lose your progress.

> On arcade systems (MAME, FinalBurn Neo…), the file name must not change or the game won't start. There, only the name shown in the menu changes.

### Hide a game without deleting it

Click **Hide on the console**. The game disappears from the console's menu, but its file stays on the card. Tick **Hidden games** above the list to see it again and click **Show again on the console**.

> 💡 PortMaster sometimes shows helper scripts as games. In **Ports**, the **Hide scripts in subfolders** button hides them all at once.

### Delete a game

Click **🗑 Delete…** above the game. A window lists exactly what will be removed: the game file, its pictures and video, and for a PortMaster port, its folder. Saves are kept unless you tick the box.

<img src="docs/screenshots/en/crop-delete.png" alt="Delete window" width="480">

> ⚠️ Deleting is permanent: the files can't be recovered.

### Look at the files on my SD card

Click **📁 Files** at the top to browse the whole card (`roms`, `bios`, `saves`…). On a game, **📁 Game files** opens its folder directly, which is handy for PortMaster ports.

You can add files (drag them in), create folders, rename, download to your PC, delete, and open text files to edit them.

<img src="docs/screenshots/en/crop-files.png" alt="File browser" width="720">

### Hide systems I don't use

Folders without games (or with a single tool, like *cannonball*) are hidden automatically. Click **N hidden system(s) — show** at the bottom of the list to see them.

Move the mouse over any system and click **✕** to hide it, or **＋** to show it again.

<img src="docs/screenshots/en/crop-systems.png" alt="Hidden systems" width="300">

### Get logos from SteamGridDB (optional, free)

Steam, Wikipedia, Archive.org and the Libretro picture library work without an account. For more logos and artwork, add a free SteamGridDB key:

1. In RetroScrap, open **⚙ Settings → Image sources** and click **🔑 Get my free key**. The [right page](https://www.steamgriddb.com/profile/preferences/api) opens in your web browser.
2. Sign in with your Steam account and copy your key.
3. Paste it in **SteamGridDB API key**, then click **Test the key**.

### Update RetroScrap

When a new version is out, a green **⬆ Version … available** button appears at the top of the window. Click it, then **Update**: RetroScrap downloads the new version, checks it, then restarts by itself. Your consoles, settings and saves are kept.

You can also look yourself with **⚙ Settings → Tools → Check now**. To stop the automatic check, untick **Check every time RetroScrap opens**. The check only asks GitHub for the latest version number: nothing about your consoles or games is sent.

> Version 1.0 and older don't have this button. Download the [latest version](https://github.com/badcats72/RetroScrap/releases/latest) once and replace the old file.

### Change the theme or the color

**⚙ Settings → Appearance.** Choose a dark or light theme, and one of six colors. The change applies right away.

<img src="docs/screenshots/en/light.png" alt="RetroScrap with the light theme, in blue" width="720">

### Change the language

**⚙ Settings → 🌐**, top right. RetroScrap speaks English, French, German, Spanish, Portuguese and Italian. Descriptions are also searched in that language.

---

## 🆘 Something went wrong?

Most problems have a simple fix. If yours isn't listed, **[tell me about it here](https://github.com/badcats72/RetroScrap/issues/new/choose)** and attach the error log if you can:

- **Windows:** **⚙ Settings → Tools → Error log** opens its folder. The file is `retroscrap.log`.
- **Android:** **Settings → Updates → Error log** saves `retroscrap-log.txt` in the **Download** folder.

The log never contains your passwords. It can contain the names of your games and your console's address on your home network.

### Starting RetroScrap

**“Windows protected your PC” when opening RetroScrap**
RetroScrap isn't signed with a paid certificate, so Windows SmartScreen doesn't know it yet. Click **More info**, then **Run anyway**.

**My antivirus blocks RetroScrap or FFmpeg**
Some antivirus programs distrust new programs. Allow `RetroScrap.exe` (and `ffmpeg.exe` if needed) in your antivirus, then start it again. If FFmpeg was removed, reinstall it from **⚙ Settings → Tools**.

**“A Windows component is missing”**
RetroScrap's window needs **Microsoft Edge WebView2**, a free Microsoft component that a few PCs don't have. Click **Install WebView2**: RetroScrap downloads the official installer, checks that it's signed by Microsoft, and runs it. You can also get it yourself from [Microsoft's page](https://developer.microsoft.com/microsoft-edge/webview2/consumer/), or click **Continue in my browser** (keep the RetroScrap window open while you use it).

**The update doesn't install**
Your current version is never touched until the new one is ready, so you can keep using it. Try again, or download [the latest version](https://github.com/badcats72/RetroScrap/releases/latest), close RetroScrap and replace the old file. If RetroScrap says it can't replace itself, its folder is probably protected (*Program Files* for example): move `RetroScrap.exe` to a folder of your own, such as *Documents*.

### Connecting to the console

**“Can't reach 192.168.x.x”**
- The console is off, asleep, or not connected to Wi-Fi: wake it up and check its network settings.
- Its IP address changed (this happens after a restart): open **⚙ Settings → Add a console** and search again. RetroScrap recognises your console and saves its new address. Tip: your router's settings usually let you give the console a fixed address (*DHCP reservation*).
- The console and the PC aren't on the same network. Guest Wi-Fi networks often block devices from talking to each other.
- SSH is off on the console (see [Connect my console over Wi-Fi](#connect-my-console-over-wi-fi)).

**“Connection refused: wrong user, password or key”**
Check the user and password in **⚙ Settings** (see the [default logins](#connect-my-console-over-wi-fi)). If you changed the console's password, type the new one. On ROCKNIX, it's shown in the system settings.

**“This console's SSH fingerprint has changed”**
That's normal after reinstalling the console's system or changing its SD card. Click **Accept the new fingerprint**. If you didn't change anything, another device may be using that address: check the IP first.

**“The connection to the console was lost”**
The console went to sleep or left the Wi-Fi for too long. Wake it up and try again. During long copies, turn off the console's sleep mode.

**My console isn't in the search results**
Only devices with SSH turned on, on the same network as the PC, can be found. Wake the console up and search again. If it still doesn't show up, enter its IP address by hand.

**“Detect” says the system isn't recognised**
In **⚙ Settings**, open your console's **Advanced options** and choose the system in the **System** list. If it isn't there, pick **Other** and fill in the ROMs folder.

### Android app

**“App not installed”**
Your device may be too old (Android 11 or later is needed) or almost full. If you installed RetroScrap from somewhere else before, uninstall it first.

**RetroScrap doesn't find my games**
It needs permission to access your files: in Android's settings, open **Apps → RetroScrap → Permissions → Files**, and choose **Allow management of all files**. Then add the device again, or type the folder yourself.

**My new pictures don't show in Cocoon**
Cocoon may keep showing the old ones for a while. Close it completely, then open it again.

**My Android handheld isn't found over Wi-Fi**
Android has no SSH: it needs an *FTP server* app, open while you search. See [Connect an Android handheld](#connect-an-android-handheld).

### Videos

**“Videos need FFmpeg”**
See [Set up videos (FFmpeg)](#set-up-videos-ffmpeg): one click on **Install FFmpeg** is enough.

**The FFmpeg download fails**
Check your Internet connection and click **Try again**. If gyan.dev can't be reached, [install FFmpeg yourself](#set-up-videos-ffmpeg) (winget or by hand), then click **Check again**.

**No video is found for a game**
- Search with the game's English name, or add words like `trailer` or `gameplay`.
- Steam doesn't share trailers of age-restricted games (mature content), so Archive.org is the only automatic source for those.
- You can always use your own file: **Add my own image or video → Video from PC…**.

**“The video is no longer available” or “couldn't be downloaded”**
The website removed the video or didn't answer. Search again, or pick another trailer.

**Auto scrape didn't find a video**
It only accepts official trailers and TV ads, so that a wrong video never ends up on your console. Open the game and click the **Video** box: you will usually see more suggestions there.

**Preparing a video takes long or stops**
Steam trailers are downloaded while the clip is made. On a slow connection, choose a start time near the beginning of the trailer, or use a video file from your PC.

**The video doesn't play on the console**
Videos only play if the console's theme shows them. In the console's menu settings, pick a theme that supports videos (most default themes do, often in the game list or after a short delay on a game).

### Pictures and changes

**My changes don't show on the console**
Click **⟳ Reload the console**, or restart the console. With the SD card, make sure you saved before taking the card out.

**No pictures found for a game**
Try another name in the **Search** box: the English title, without the region or version (`(Europe)`, `v1.1`…). You can also use **Search Google Images** and paste the picture with **Ctrl+V**.

**“The list of retro images (Libretro) is unavailable right now”**
The picture library is offline or has received too many requests from your connection. RetroScrap keeps going with the other sources. Run **Auto scrape** again an hour later: it only looks for what's still missing.

**The descriptions take a while in Auto scrape**
Wikipedia limits the number of requests. Pictures are saved first, so you can click **Stop** during this step without losing anything.

**“SteamGridDB API key rejected”**
Copy the key again from [your SteamGridDB preferences](https://www.steamgriddb.com/profile/preferences/api), paste it in **⚙ Settings → Image sources**, then click **Test the key**.

**I want to undo my changes**
The first time RetroScrap changes a system, it keeps a copy of the original list as `gamelist.xml.retroscrap.bak` in that system's folder. To go back, open **📁 Files**, delete `gamelist.xml` and rename the backup to `gamelist.xml`.

### Saves

**The game doesn't see the save I imported**
- Quit the game on the console before importing, then start it again.
- The save must come from the same version of the game: a European save often doesn't work with an American or Japanese ROM.
- Found it online? Try another one from the list. For some Game Boy Advance games, RetroScrap also offers a second variant: choose the save again and click **try the other variant**.
- If RetroScrap warned you about the size or the format, the save probably comes from another emulator that stores it differently.
- Your previous save is safe: open **Safety copies on this PC** and click **Put back on the console**.

**“RetroScrap couldn't find where this game keeps its saves”**
Start the game, save once, then click **↻** in the saves window. If nothing shows up, click **Choose the folder…** and pick the folder yourself.

### Games that won't start

**A `.chd` game doesn't open: "Unsupported compression"**

The file isn't damaged, but it was compressed with *Zstandard*, a recent method that many emulators can't read yet. Compress it again on your PC with `chdman`, a free tool that comes with [MAME](https://www.mamedev.org/release.html):

```
chdman copy -i "game.chd" -o "game-fixed.chd" -c cdlz,cdzl,cdfl -hs 19584
```

Then replace the old file on the console with the new one, keeping the same name.

**A game stopped working after I imported a save**

Click the game, then **🩺 Check**. If the save is the problem, put the old one back from **💾 Saves → Safety copies on this PC**.

### Other questions

**Does RetroScrap take space on my PC?**
It keeps downloaded pictures and videos so they load faster next time: at most 1 GB of pictures and 1 GB of videos. **⚙ Settings → Image sources → Clear the cache** empties it. Nothing on your consoles is affected.

**Where are my settings? How do I start from scratch?**
Settings are in `%APPDATA%\RetroScrap`, and the cache, log and FFmpeg in `%LOCALAPPDATA%\RetroScrap`. Close RetroScrap and delete these folders to start fresh. The [safety copies of your saves](#import-export-or-restore-a-save) are in `%APPDATA%\RetroScrap\saves`: keep that folder if you may need them.

**How do I uninstall RetroScrap?**
Delete `RetroScrap.exe`, then the two folders above. Nothing else was installed on your PC. If you let RetroScrap install an SSH key on a console, you can remove it there too: it's the line ending with `RetroScrap` in `~/.ssh/authorized_keys`.

---

## 🔒 Is it safe?

- **No account, no ads, no tracking.** RetroScrap sends nothing about you or your PC to anyone.
- **What it sends:** the name of a game, to the websites it searches (Steam, SteamGridDB, Libretro, Wikipedia, Archive.org…). It also asks GitHub for the latest version number, which you can turn off.
- **Your passwords stay on your device**, encrypted by Windows or Android.
- **Your files:** RetroScrap asks before deleting anything. It keeps a copy of your game lists the first time it changes them, and of a save every time it replaces one.
- **The code is public**, on this page. RetroScrap doesn't include any game, BIOS or save.

---

## 🛠️ For developers

<details>
<summary>How it works, building from source, credits</summary>

### How it works

- Two programs in C#/.NET 10 that share almost all their code. Each one shows a local web interface (WebView2 on Windows, Android's WebView on Android) that only listens on `127.0.0.1` and is protected by a random token.
- `src/*.cs` and `src/ui/` are common to both, `src/Windows/` is only for Windows and `android/` only for Android. What depends on the system goes through a `Platform` class with the same methods on each side. On Android, `android/ui/` adds the layout for small screens, the gamepad and the second screen on top of the common interface.
- The console is reached over SSH/SFTP ([SSH.NET](https://github.com/sshnet/SSH.NET)), over FTP (`src/FtpFs.cs`), or as a plain folder.
- Cocoon doesn't read `gamelist.xml`: its pictures are in a `downloaded_media` folder (`src/CocoonMedia.cs`).
- Adding a console: `src/NetworkScan.cs` looks for devices with SSH on the local network, then `src/ConsoleSetup.cs` recognises the system. The factory logins published by each system are tried once, only on the console you picked. The optional SSH key (ed25519) is created in `%APPDATA%\RetroScrap\ssh`.
- Transfers (`src/SshTransfer.cs`) reopen a dropped connection by themselves and go on from the last block confirmed by the console.
- Pictures go to `images/` and videos to `videos/` in each system folder; `gamelist.xml` is updated in place.
- Auto scrape (`src/AutoScrap.cs`) handles four games at a time and saves the game list in small batches. Names are compared in `src/NameMatch.cs`: regions, acronyms, roman numerals and episode numbers are taken into account, and a doubtful match is refused.
- Libretro pictures come from `thumbnails.libretro.com`, or from the project's GitHub mirror when that server doesn't answer. File lists are kept for two weeks in `%LOCALAPPDATA%\RetroScrap\libretro`.
- Saves are found by `src/SaveFinder.cs` (file names for emulators, disc ID and `PARAM.SFO` for PSP, folder names for ports) and moved by `src/SaveManager.cs`. Nothing is overwritten or deleted before a `.zip` copy is made in `%APPDATA%\RetroScrap\saves`. Files that look like credentials are never exported from a port.
- Online saves (`src/SaveLibrary.cs`, sources in `src/SaveSources.cs`, `src/GameFaqsArchive.cs` and `src/SaveSites.cs`) come from the [2024 copy of the GameFAQs saves](https://archive.org/details/game-faqs-saves-2024-09-05) (descriptions from [an older copy](https://archive.org/details/gamefaqs_savegames)) and other collections on Archive.org, [Zophar's Domain](https://www.zophar.net/savestates.html), [Marc Robledo's saves](https://www.marcrobledo.com/savegames/), and the GitHub collections [MattKimura/Emulator-Saves](https://github.com/MattKimura/Emulator-Saves) and [madmodder123/retropie_saves](https://github.com/madmodder123/retropie_saves). Only the few files needed are read inside the big archives (HTTP ranges, `src/RemoteZip.cs`). Wikidata gives the game's titles in other languages. `src/SaveFormats.cs` reads the formats of the old accessories (GameShark, Action Replay, DexDrive…) and `src/SaveConvert.cs` turns them into the files emulators expect. No save is included in RetroScrap.
- [GBAtemp](https://gbatemp.net/download/categories/game-saves.88/) asks robots not to download its files, so RetroScrap only links to its pages. `src/gbatemp.tsv` is the list of their titles.
- Videos are encoded with FFmpeg: H.264, 480 px wide, 30 fps, AAC audio. FFmpeg is not bundled: it is looked for next to the program (`tools\ffmpeg.exe`), in `%LOCALAPPDATA%\RetroScrap\tools` and in the `PATH`, or downloaded on demand from gyan.dev with its SHA-256 checksum verified (`src/Ffmpeg.cs`).
- Settings are stored in `%APPDATA%\RetroScrap`; passwords and keys are encrypted with Windows DPAPI, or with a key kept in the Android Keystore. Errors are logged to `%LOCALAPPDATA%\RetroScrap\retroscrap.log`.
- WebView2 is installed on demand with Microsoft's official installer, run only if its Microsoft signature is valid (`src/Windows/WebViewRuntime.cs`).
- Updates (`src/Updater.cs`) come from this repository's GitHub releases. The file's SHA-256 must match the one GitHub publishes. On Windows, the new program then waits for the old one to close, takes its place in one move and starts it again. On Android, the file goes to the system installer. Windows releases are tagged `v1.2.3` and Android ones `android-v1.2.3`: each app only looks at its own.
- Interface texts live in `src/ui/i18n.js` and server messages in `src/Tr.Texts.cs` (French text as the key, then English, German, Spanish, Portuguese, Italian).

### Building

Requires the .NET 10 SDK on Windows.

```powershell
dotnet publish src -c Release -o publish
```

This produces a self-contained `publish/RetroScrap.exe` (version set in `src/RetroScrap.csproj`). For videos, see [Set up videos (FFmpeg)](#set-up-videos-ffmpeg); during development, `publish/tools/ffmpeg.exe` is picked up too.

For Android, install the .NET Android workload (`dotnet workload install android`), the Android SDK and a JDK, then:

```powershell
dotnet publish android -c Release
```

This produces an `.apk` for arm64 devices, signed with a test key: Android won't install it over the official one, so uninstall that first.

To work on the interface in a browser: `RetroScrap.exe --serve --port 5601 --token test`, then open `http://127.0.0.1:5601/?t=test`. Set `RETROSCRAP_DATA` to a folder to use separate settings. The screenshots on this page are made with the scripts in `docs/tools/`.

</details>

---

## ⚖️ Legal

RetroScrap is a personal project, not affiliated with or endorsed by SteamGridDB, Valve (Steam), Libretro, GameFAQs, Zophar's Domain, GBAtemp, Marc Robledo, the Wikimedia Foundation, the Internet Archive, AYN, Google (Android), or the teams behind Cocoon, Knulli, Batocera, ROCKNIX, AmberELEC, ArkOS, RogueOS or PortMaster. All trademarks belong to their owners.

Game artwork, videos and descriptions belong to their owners, and shared saves to the players who made them. RetroScrap only fetches them on demand, for your personal use on your own consoles.

Use at your own risk: RetroScrap changes files on your console. It keeps a backup of each game list (`gamelist.xml.retroscrap.bak`) the first time it changes it, and asks before deleting anything.

The code of this repository is under the MIT licence ([LICENSE](LICENSE)). The system icons come from [es-theme-xmb-fcamod](https://github.com/jovemlcxx/es-theme-xmb-fcamod) by jovemlcxx and keep their own licence (CC BY-NC-SA 4.0, non-commercial). Other components and their licences are listed in [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md). FFmpeg is not distributed with RetroScrap.
