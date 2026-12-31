# Online Televizor

![Icon](https://raw.github.com/petrj/OnlineTelevizor/master/Graphics/Icon.png)

Android and Windows (.NET MAUI) application for playing live TV and internet radio through the following sources:
- **SledovaniTV** (Czech commercial IPTV provider)
- **Kuki** (Czech commercial IPTV provider)
- **Free-TV** (public M3U playlist)
- **iptv-org** (public M3U playlist with custom URL support)
- **CESNET Icecast (czech)** (`icecast2 play.cz`)
- **Czech streams (petrjanousek.net)** (`http://www.petrjanousek.net/iradio/stations.json`)
<br/>
- this is not an official application of SledovaniTV.cz or Kuki
<br/>

- supporting external keyboards and remote controls connected as keyboard (USB, Bluetooth)
- possibility to play selected channel after application start
- user can change font size for better readability on tablet or TV
- on Android using internal player (libVLCSharp) or installed external player
- on Windows using internal player (libVLCSharp)
- only live broadcasting
- possibility to record stream to file (Android)
- Android TV support
- Chromecast support (Android)
- switching audio track
- user defined favourite channels and filtering by type and group
- quick jump to channel number from the application menu
- application shutdown timer
- remote access from other device
- multi-language UI (21 languages)

## Technical Information

### Platform & Frameworks
- **Framework:** .NET 10 / .NET MAUI (`OnlineTelevizor.MAUI`)
- **Targets:**
  - **Android:** `net10.0-android` (minimum API 23 / Android 6.0; ABIs: `android-arm`, `android-arm64`, `android-x86`, `android-x64`; 16 KB page support enabled)
  - **Windows:** `net10.0-windows10.0.26100.0` (minimum Windows 10 `10.0.19041.0`)

### Solution Structure
- `OnlineTelevizor/OnlineTelevizor.MAUI` — MAUI UI (`Views`), MVVM `ViewModels`, `Services`, `Models`, platform-specific configuration/services (`Platforms/Android`, `Platforms/Windows`), and localized `Resources/Strings/*.resx` (21 languages).
- `TVAPI` — Shared `ITVAPI` abstraction and data models (`Channel`, `EPGItem`, `Quality`, `StatusEnum`).
- `M3UTVAPI` — Public playlist and radio APIs (`M3UTV` for Free-TV / iptv-org / custom M3U, `IcecastTV` for CESNET Icecast JSON, `CzechStreamsTV` for `stations.json`).
- `SledovaniTVApi` — SledovaniTV provider client.
- `KUKITVAPI` — Kuki provider client.
- `O2TVAPI` — O2TV provider client.

### Key Dependencies
- **Media Playback & Casting:** `LibVLCSharp` / `LibVLCSharp.MAUI` / `LibVLCSharp.WinUI` (`3.10.0`), `VideoLAN.LibVLC.Android` (`3.6.5`), `VideoLAN.LibVLC.Windows` (`3.0.23.1`)
- **UI & MVVM:** `CommunityToolkit.Maui` (`15.0.0`), `CommunityToolkit.Mvvm` (`8.4.2`)
- **In-App Billing:** `Plugin.InAppBilling` (`10.0.0`)
- **Logging, Serialization & Remote Control:** `NLog` (`6.1.4`), `LoggerService` (`1.0.4`), `Newtonsoft.Json` (`13.0.4`), `RemoteAccessService` (`1.0.4`)

### Build
- **Android (Linux/macOS/Windows):**
  ```bash
  dotnet build OnlineTelevizor/OnlineTelevizor.MAUI/OnlineTelevizor.MAUI.csproj -f net10.0-android -c Debug -p:AndroidSdkDirectory="<android-sdk>" -p:JavaSdkDirectory="<jdk>"
  ```
- **Release Deployment Scripts:** `MAUI-Deploy-Linux-aab.ps1` and `MAUI-Deploy-Windows-aab.ps1`

<img src="https://raw.github.com/petrj/OnlineTelevizor/master/Graphics/Screenshot.png" width="400" alt="Screenshot"/>
<img src="https://raw.github.com/petrj/OnlineTelevizor/master/Graphics/Screenshot2.png" width="400" alt="Screenshot2"/>
<img src="https://raw.github.com/petrj/OnlineTelevizor/master/Graphics/Screenshot3.png" width="400" alt="Screenshot3"/>
<img src="https://raw.github.com/petrj/OnlineTelevizor/master/Graphics/Screenshot4.png" width="400" alt="Screenshot4"/>
<img src="https://raw.github.com/petrj/OnlineTelevizor/master/Graphics/Screenshot5.png" width="400" alt="Screenshot5"/>
<img src="https://raw.github.com/petrj/OnlineTelevizor/master/Graphics/Screenshot6.png" width="400" alt="Screenshot6"/>
<img src="https://raw.github.com/petrj/OnlineTelevizor/master/Graphics/Screenshot7.png" width="400" alt="Screenshot7"/>
<img src="https://raw.github.com/petrj/OnlineTelevizor/master/Graphics/Screenshot8.png" width="400" alt="Screenshot8"/>
<img src="https://raw.github.com/petrj/OnlineTelevizor/master/Graphics/Screenshot9.png" width="400" alt="Screenshot9"/>
<img src="https://raw.github.com/petrj/OnlineTelevizor/master/Graphics/Screenshot10.png" width="400" alt="Screenshot10"/>

https://play.google.com/store/apps/details?id=net.petrjanousek.OnlineTelevizor
<br/>
https://onlinetelevizor.petrjanousek.net
