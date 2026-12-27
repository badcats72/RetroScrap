# Third-party notices

RetroScrap builds on the work of others. These parts are not covered by RetroScrap's MIT license and keep their own licenses.

## Included in RetroScrap

- **System icons** (`src/ui/systems/`): from the theme [es-theme-xmb-fcamod](https://github.com/jovemlcxx/es-theme-xmb-fcamod) by jovemlcxx, resized to 256 px, sharpened and converted to WebP. Licensed [CC BY-NC-SA 4.0](https://creativecommons.org/licenses/by-nc-sa/4.0/): they may not be used commercially, and modified versions must keep the same license.
- **[SSH.NET](https://github.com/sshnet/SSH.NET)**: MIT License.
- **[BouncyCastle.Cryptography](https://github.com/bcgit/bc-csharp)** (used by SSH.NET): MIT License.
- **[.NET runtime](https://github.com/dotnet/runtime)** and **[ASP.NET Core](https://github.com/dotnet/aspnetcore)**, bundled in `RetroScrap.exe` and `RetroScrap.apk`: MIT License.
- **[.NET for Android](https://github.com/dotnet/android)**, only in `RetroScrap.apk`: MIT License.
- **Microsoft Edge WebView2 SDK** (`Microsoft.Web.WebView2`), only in `RetroScrap.exe`, license below.

## Not included

- **[FFmpeg](https://ffmpeg.org/)** is not distributed with RetroScrap. When the user asks for it, RetroScrap downloads the official build by [gyan.dev](https://www.gyan.dev/ffmpeg/builds/) (GPL) to the user's PC.
- **Game artwork, videos and descriptions** belong to their owners. RetroScrap fetches them on demand, for the user's personal use, from SteamGridDB, Steam, the Libretro thumbnails, Wikipedia / Wikidata and Archive.org.

## Microsoft Edge WebView2 SDK license

```
Copyright (C) Microsoft Corporation. All rights reserved.

Redistribution and use in source and binary forms, with or without
modification, are permitted provided that the following conditions are
met:

   * Redistributions of source code must retain the above copyright
notice, this list of conditions and the following disclaimer.
   * Redistributions in binary form must reproduce the above
copyright notice, this list of conditions and the following disclaimer
in the documentation and/or other materials provided with the
distribution.
   * The name of Microsoft Corporation, or the names of its contributors 
may not be used to endorse or promote products derived from this
software without specific prior written permission.

THIS SOFTWARE IS PROVIDED BY THE COPYRIGHT HOLDERS AND CONTRIBUTORS
"AS IS" AND ANY EXPRESS OR IMPLIED WARRANTIES, INCLUDING, BUT NOT
LIMITED TO, THE IMPLIED WARRANTIES OF MERCHANTABILITY AND FITNESS FOR
A PARTICULAR PURPOSE ARE DISCLAIMED. IN NO EVENT SHALL THE COPYRIGHT
OWNER OR CONTRIBUTORS BE LIABLE FOR ANY DIRECT, INDIRECT, INCIDENTAL,
SPECIAL, EXEMPLARY, OR CONSEQUENTIAL DAMAGES (INCLUDING, BUT NOT
LIMITED TO, PROCUREMENT OF SUBSTITUTE GOODS OR SERVICES; LOSS OF USE,
DATA, OR PROFITS; OR BUSINESS INTERRUPTION) HOWEVER CAUSED AND ON ANY
THEORY OF LIABILITY, WHETHER IN CONTRACT, STRICT LIABILITY, OR TORT
(INCLUDING NEGLIGENCE OR OTHERWISE) ARISING IN ANY WAY OUT OF THE USE
OF THIS SOFTWARE, EVEN IF ADVISED OF THE POSSIBILITY OF SUCH DAMAGE.
```
