<p align="center">
  <img src="src/ui/logo.png" alt="RetroScrap" width="280">
</p>

<h3 align="center">Make your retro handheld's game menu look great.</h3>

<p align="center">
  Pictures, logos, videos and descriptions for every game, chosen from your Windows PC<br>
  and sent to your console over Wi-Fi or straight to its SD card.
</p>

<p align="center">
  <a href="#-quick-start">Quick start</a> ·
  <a href="#-how-do-i">How do I…?</a> ·
  <a href="#-something-went-wrong">Troubleshooting</a>
</p>

![RetroScrap](docs/screenshots/en/main.png)

<p align="center">
  <a href="https://github.com/badcats72/RetroScrap/releases/latest"><b>⬇️ Download RetroScrap.exe</b></a><br>
  <sub>Windows 10 / 11 (64-bit) · portable, nothing to install</sub>
</p>

> 🚧 **Preview version (0.10).** Tested on Knulli and ROCKNIX. Feedback is welcome!

---

## ✨ What it does

- ✨ **Fills in everything by itself:** one click finds the missing pictures, logos, videos and descriptions for all your games.
- 🖼️ **Adds artwork to your games:** a picture, a logo and a short video for each game, so your console's menu looks like a real game library.
- 📝 **Adds descriptions and release dates**, found automatically.
- 👀 **Lets you choose:** prefer to pick them yourself? See every suggestion, game by game, before anything is changed.
- 📦 **Copies games for you:** drag ROMs or PortMaster ports onto the window.
- 🧰 **Takes care of the rest:** rename, hide or delete games, and look at the files on your SD card.

No account is needed to get started, and nothing is installed on your console.

---

## ✅ What you need

| | |
|---|---|
| 💻 **A Windows 10 or 11 PC (64-bit)** | RetroScrap is a single program: nothing to install. |
| 🎮 **A handheld running one of these systems** | Knulli · Batocera · ROCKNIX · AmberELEC · ArkOS / dArkOS · RogueOS |
| 📶 **Wi-Fi** or 💾 **an SD card reader** | Over Wi-Fi, the console and the PC must be on the same network. |
| 🎬 **FFmpeg**, only for videos | A free tool. RetroScrap installs it for you in one click the first time you make a video. [More details](#set-up-videos-ffmpeg). |

> ℹ️ RetroScrap's window uses **Microsoft Edge WebView2**, which is built into Windows 11 and most up-to-date Windows 10 PCs. If the window stays blank, see [the window is blank](#the-window-is-blank-or-opens-in-my-web-browser).
>
> ℹ️ muOS is not supported yet: it stores its pictures in a different way.

---

## 🚀 Quick start

1. **[Download `RetroScrap.exe`](https://github.com/badcats72/RetroScrap/releases/latest) and double-click it.** The first time, Windows may warn you ([see why](#starting-retroscrap)), and the **⚙ Settings** window opens by itself.
2. **Add your console:** give it a name, choose its system (Knulli, ROCKNIX…), then fill in its IP address and password. See [how to connect over Wi-Fi](#connect-my-console-over-wi-fi) if you're not sure.
3. Click **✨ Auto scrape** above the game list, choose what you want (pictures, logos…) and for which systems, then click **Start**.
4. When it's done, click **⟳ Reload the console**. Your console's menu now shows the new pictures.

That's it! A game wasn't found, or you'd like another picture? Click the game, then a box (*Image*, *Logo* or *Video*), and pick the suggestion you like. The rest of this page explains each feature in detail.

---

## 📖 How do I…?

### Connect my console over Wi-Fi

RetroScrap talks to your console with **SSH**, a standard way to reach a Linux device over the network.

1. **Turn on Wi-Fi on the console** and connect it to the same network as your PC.
2. **Find the console's IP address.** It's shown in the console's network settings and looks like `192.168.1.42`.
3. **Make sure SSH is on.** It is on by default on Knulli and Batocera. On other systems, look for an option called *SSH* or *Remote services* in the network settings.
4. In RetroScrap, open **⚙ Settings → Add a console**, choose **Wi-Fi (SSH)**, and type the IP address.
5. Click **🔍 Detect**: RetroScrap recognises the system and fills in the folders for you.
6. Type the password, then click **Test the connection**.

<img src="docs/screenshots/en/crop-settings.png" alt="Adding a console in Settings" width="720">

Most systems use these default logins. RetroScrap shows the default password as a hint, but you type it yourself:

| System | User | Default password |
|---|---|---|
| Knulli, Batocera | `root` | `linux` |
| ROCKNIX | `root` | `rocknix` |
| AmberELEC | `root` | `351elec` |
| ArkOS / dArkOS | `ark` | `ark` |

> 🔒 Your password is encrypted with your Windows account and never leaves your PC.

### Use the SD card instead of Wi-Fi

No Wi-Fi? Put the console's SD card in your PC. In **⚙ Settings**, add a console, choose **SD card plugged into the PC**, and pick the card's `roms` folder (for example `E:\roms`).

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

**The easy way:** the first time you open the **Video** box (or in **⚙ Settings → Image sources → Videos (FFmpeg)**), click **Install FFmpeg**. RetroScrap downloads the official Windows build from [gyan.dev](https://www.gyan.dev/ffmpeg/builds/) (about 120 MB), checks that the file isn't damaged, and keeps only `ffmpeg.exe` (in `%LOCALAPPDATA%\RetroScrap\tools`). It takes one or two minutes.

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

![Dropping games onto the list](docs/screenshots/en/upload.png)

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

1. Sign in on [steamgriddb.com](https://www.steamgriddb.com/) (with a Steam account).
2. Open your profile **Preferences → API** and copy your key.
3. Paste it in RetroScrap: **⚙ Settings → Image sources → SteamGridDB API key**, then click **Test the key**.

### Change the language

**⚙ Settings → 🌐**, top right. RetroScrap speaks English, French, German, Spanish, Portuguese and Italian. Descriptions are also searched in that language.

---

## 🆘 Something went wrong?

Most problems have a simple fix. If yours isn't listed, **⚙ Settings → Image sources → Error log** opens the folder of RetroScrap's log file (`retroscrap.log`): attach it when you report a problem.

### Starting RetroScrap

**“Windows protected your PC” when opening RetroScrap**
RetroScrap isn't signed with a paid certificate, so Windows SmartScreen doesn't know it yet. Click **More info**, then **Run anyway**.

**My antivirus blocks RetroScrap or FFmpeg**
Some antivirus programs distrust new programs. Allow `RetroScrap.exe` (and `ffmpeg.exe` if needed) in your antivirus, then start it again. If FFmpeg was removed, reinstall it from **⚙ Settings → Image sources**.

#### The window is blank, or opens in my web browser

RetroScrap's window needs **Microsoft Edge WebView2**. If it's missing, RetroScrap opens in your web browser instead (keep the small RetroScrap window open while you use it). To fix it for good, install the **Evergreen Bootstrapper** from [Microsoft's WebView2 page](https://developer.microsoft.com/en-us/microsoft-edge/webview2/), then restart RetroScrap.

**“RetroScrap is already open”**
Only one RetroScrap window can run at a time. Look for it in the taskbar.

### Connecting to the console

**“Can't reach 192.168.x.x”**
- The console is off, asleep, or not connected to Wi-Fi: wake it up and check its network settings.
- Its IP address changed (this happens after a restart): check it again in the console's network settings and update it in **⚙ Settings**. Tip: your router's settings usually let you give the console a fixed address (*DHCP reservation*).
- The console and the PC aren't on the same network. Guest Wi-Fi networks often block devices from talking to each other.
- SSH is off on the console (see [Connect my console over Wi-Fi](#connect-my-console-over-wi-fi)).

**“Connection refused: wrong user, password or key”**
Check the user and password in **⚙ Settings** (see the [default logins](#connect-my-console-over-wi-fi)). If you changed the console's password, type the new one.

**“This console's SSH fingerprint has changed”**
That's normal after reinstalling the console's system or changing its SD card. Click **Accept the new fingerprint**. If you didn't change anything, another device may be using that address: check the IP first.

**“The connection to the console was lost”**
The console went to sleep or left the Wi-Fi in the middle of a task. Wake it up and try again. During long copies, turn off the console's sleep mode.

**“Detect” says the system isn't recognised**
Choose the system yourself in the **System** list. If it isn't there, pick **Other** and fill in the ROMs folder under **Advanced options**.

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

### Other questions

**Does RetroScrap take space on my PC?**
It keeps downloaded pictures and videos so they load faster next time: at most 1 GB of pictures and 1 GB of videos. **⚙ Settings → Image sources → Clear the cache** empties it. Nothing on your consoles is affected.

**Where are my settings? How do I start from scratch?**
Settings are in `%APPDATA%\RetroScrap`, and the cache, log and FFmpeg in `%LOCALAPPDATA%\RetroScrap`. Close RetroScrap and delete these folders to start fresh.

**How do I uninstall RetroScrap?**
Delete `RetroScrap.exe`, then the two folders above. Nothing else was installed.

---

## 🛠️ For developers

<details>
<summary>How it works, building from source, credits</summary>

### How it works

- A single Windows program (C#/.NET 10). Its window shows a local web interface (WebView2) that only listens on `127.0.0.1` and is protected by a random token.
- The console is reached over SSH/SFTP ([SSH.NET](https://github.com/sshnet/SSH.NET)), or as a plain folder when the SD card is in the PC.
- Pictures go to `images/` and videos to `videos/` in each system folder; `gamelist.xml` is updated in place.
- Auto scrape (`src/AutoScrap.cs`) handles four games at a time and saves the game list in small batches. Names are compared in `src/NameMatch.cs`: regions, acronyms, roman numerals and episode numbers are taken into account, and a doubtful match is refused.
- Libretro pictures come from `thumbnails.libretro.com`, or from the project's GitHub mirror when that server doesn't answer. File lists are kept for two weeks in `%LOCALAPPDATA%\RetroScrap\libretro`.
- Videos are encoded with FFmpeg: H.264, 480 px wide, 30 fps, AAC audio. FFmpeg is not bundled: it is looked for next to the program (`tools\ffmpeg.exe`), in `%LOCALAPPDATA%\RetroScrap\tools` and in the `PATH`, or downloaded on demand from gyan.dev with its SHA-256 checksum verified (`src/Ffmpeg.cs`).
- Settings are stored in `%APPDATA%\RetroScrap`; passwords and keys are encrypted with Windows DPAPI. Errors are logged to `%LOCALAPPDATA%\RetroScrap\retroscrap.log`.
- Interface texts live in `src/ui/i18n.js` and server messages in `src/Tr.Texts.cs` (French text as the key, then English, German, Spanish, Portuguese, Italian).

### Building

Requires the .NET 10 SDK on Windows.

```powershell
dotnet publish src -c Release -o publish
```

This produces a self-contained `publish/RetroScrap.exe` (version set in `src/RetroScrap.csproj`). For videos, see [Set up videos (FFmpeg)](#set-up-videos-ffmpeg); during development, `publish/tools/ffmpeg.exe` is picked up too.

To work on the interface in a browser: `RetroScrap.exe --serve --port 5601 --token test`, then open `http://127.0.0.1:5601/?t=test`. Set `RETROSCRAP_DATA` to a folder to use separate settings. The screenshots on this page are made with the scripts in `docs/tools/`.

</details>

---

## ⚖️ Legal

RetroScrap is a personal project, not affiliated with or endorsed by SteamGridDB, Valve (Steam), Libretro, the Wikimedia Foundation, the Internet Archive, or the teams behind Knulli, Batocera, ROCKNIX, AmberELEC, ArkOS, RogueOS or PortMaster. All trademarks belong to their owners.

Game artwork, videos and descriptions belong to their owners. RetroScrap only fetches them on demand, for your personal use on your own consoles.

Use at your own risk: RetroScrap changes files on your console. It keeps a backup of each game list (`gamelist.xml.retroscrap.bak`) the first time it changes it, and asks before deleting anything.

The code of this repository is under the MIT licence ([LICENSE](LICENSE)). The system icons come from [es-theme-xmb-fcamod](https://github.com/jovemlcxx/es-theme-xmb-fcamod) by jovemlcxx and keep their own licence (CC BY-NC-SA 4.0, non-commercial). Other components and their licences are listed in [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md). FFmpeg is not distributed with RetroScrap.
