# Developer guide

This document describes the current repository layout and the main application flows. It is intended as a map for maintenance; the source remains authoritative when behavior changes.

## Product and runtime

Online Televizor is a .NET 10 MAUI application for Android and Windows. It loads live TV and radio channels from provider adapters and plays them through LibVLCSharp or, when configured, an external player. The solution also contains provider clients and a shared `TVAPI` contract.

```mermaid
flowchart LR
    UI[MAUI Views] <--> VM[ViewModels]
    VM --> S[TVService]
    S --> C[ITVAPI]
    C --> P1[SledovaniTVAPI]
    C --> P2[KUKITVAPI]
    C --> P3[O2TVAPI]
    C --> P4[M3UTVAPI]
    VM --> CFG[IOnlineTelevizorConfiguration]
    CFG --> A[Android SharedPreferences]
    CFG --> W[Windows local settings]
    UI --> VLC[LibVLCSharp MediaPlayer / VideoView]
    UI --> PLAT[Platform integrations]
```

## Repository map

| Path | Responsibility |
| --- | --- |
| `OnlineTelevizor/OnlineTelevizor.MAUI/Views` | MAUI pages and view code-behind. `MainPage.xaml` owns the channel list, EPG details, video surface, no-video placeholder, and playback gestures. |
| `OnlineTelevizor/OnlineTelevizor.MAUI/ViewModels` | UI state, commands, filtering, channel selection, EPG state, settings, and playback requests. `MainPageViewModel` is the main screen's state holder. |
| `OnlineTelevizor/OnlineTelevizor.MAUI/Models` | UI models and platform configuration contract. `ChannelItem` is the UI-facing channel and EPG model. |
| `OnlineTelevizor/OnlineTelevizor.MAUI/Services` | Provider selection/facade (`TVService`), messaging, dialogs, localization, and background command scheduling. |
| `OnlineTelevizor/OnlineTelevizor.MAUI/Platforms/Android` | Android activity, service, preferences-backed configuration, and notifications. |
| `OnlineTelevizor/OnlineTelevizor.MAUI/Platforms/Windows` | Windows configuration and custom LibVLC video handler. The handler embeds VLC output in the MAUI window and receives position/visibility messages. |
| `OnlineTelevizor/OnlineTelevizor.MAUI/Resources/Strings` | ResX localization resources. |
| `TVAPI` | Provider-neutral `ITVAPI` interface and common channel, EPG, quality, connection, and status types. |
| `M3UTVAPI`, `KUKITVAPI`, `O2TVAPI`, `SledovaniTVApi` | Source-specific implementations of channel and EPG retrieval and provider operations. |
| `OnlineTelevizor.sln` | Full solution. The MAUI project references the API projects. |

Startup is registered in `MauiProgram`: MAUI, CommunityToolkit, LibVLCSharp, platform configuration, logging, and the Windows `VideoViewHandler`. `App` creates the navigation root and `MainPage`.

## Core data shapes

### Provider boundary

```mermaid
classDiagram
    class ITVAPI {
      +Login(force)
      +GetChannels(quality)
      +GetChannelsEPG()
      +GetStreamQualities()
      +Stop()
      +Status
    }
    class TVService {
      -ITVAPI service
      +GetChannels()
      +GetEPG()
      +GetStreamQualities()
    }
    class Channel {
      +ChannelNumber
      +Name
      +Url
      +Id
      +Type
      +Group
      +LogoUrl
      +SubTitles
    }
    class ChannelItem {
      +ChannelNumber
      +Name
      +Url
      +Id
      +Type
      +Group
      +AudioTracks
      +VideoTrackDescription
      +EPGItems
    }
    TVService --> ITVAPI : delegates
    ITVAPI ..> Channel : returns
    ChannelItem ..> Channel : mapped from
```

Providers implement `TVAPI.ITVAPI`. `TVService` selects one implementation based on `IOnlineTelevizorConfiguration.TVApi`, initializes credentials or source URLs, and exposes app-oriented channel/EPG methods. `MainPageViewModel` converts provider `Channel` objects to `ChannelItem` and adds UI state such as favorites, recording/casting indicators, and EPG-derived properties.

`IOnlineTelevizorConfiguration` is the shared settings contract. Android implements it with `CustomSharedPreferencesObject`; Windows uses its Windows configuration implementation. Keep platform-specific persistence behind this contract.

### Screen state

`PlayingStateEnum` values are `Stopped`, `PlayingInternal`, `PlayingInPreview`, and `Casting`. `MainPageViewModel.PlayingChannel` identifies the requested/current channel; `SelectedItem` can be a different row. Do not assume the selected list item is the one currently playing.

Messages use `AppMessenger`, a typed wrapper around `WeakReferenceMessenger`. Windows video-window messages are in `Messages/VideoWindowMessages.cs`: video position, visibility, and gesture events.

## Main screen and playback

```mermaid
sequenceDiagram
    actor User
    participant Page as MainPage
    participant VM as MainPageViewModel
    participant VLC as LibVLC MediaPlayer
    participant Surface as VideoView / platform surface
    User->>Page: Select channel and Play
    Page->>VM: PlaySelectedChannel()
    VM->>Page: MSG_PlayInternal(channel)
    Page->>Page: Reset session token; cancel prior startup
    Page->>Page: Stop, detach, dispose prior player and view
    Page->>VLC: Create player and media
    Page->>Surface: Attach fresh VideoView (video channels)
    Page->>Page: Show no-video placeholder during open/buffering
    Page->>VLC: Play(media)
    VLC-->>Page: Playing / track state changes
    Page->>Page: CheckStream polls state and video-track availability
    alt Video track available
        Page->>Surface: Show VideoView; hide placeholder
    else Radio, audio-only, opening, or unavailable
        Page->>Page: Keep channel placeholder visible
    end
```

`MainPageViewModel` owns channel selection and sends playback intents. `MainPage` owns native playback objects and the UI lifecycle. This split is deliberate: the ViewModel requests a channel, while the page coordinates `MediaPlayer`, `Media`, `VideoView`, platform surfaces, and view visibility.

### Playback state and rendering rules

1. A play request advances `_playSessionId` and cancels the previous startup token. Async work checks both before attaching or starting a player, so stale requests cannot replace a newer channel.
2. The previous player is stopped while its view is still attached, then its view is detached, and player/media are disposed. A new player is created for the next channel to release codec and native surface state between channels.
3. Radio channels use the no-video layout. Video channels also start on that layout while VLC opens, buffers, or has not yet exposed an active video track. The OSD runs `VideoLoadingIndicator` during this startup interval and hides it when video output is detected; radio/audio-only presentation uses the existing logo pulse instead.
4. `CheckStream` is registered on a short repeating background-command interval and also requested when VLC reports `Playing`. The video surface is shown only when `MediaPlayer.IsPlaying` and `VideoTrackCount > 0`; an audio-only stream remains on the no-video layout.
5. In preview mode the video and placeholder share normalized `AbsoluteLayout` bounds. `PreviewVideoBordersFix` may apply a measured aspect-ratio rectangle; the stopped state restores normalized full-screen bounds before another playback starts.
6. Stopping invalidates the session, hides platform video output, clears the active channel, and asynchronously stops, detaches, and disposes native playback resources.

For black-screen reports, inspect the session ID, `MediaPlayer.State`, `IsPlaying`, `VideoTrackCount`, view attachment/handler lifecycle, and Windows visibility/position messages. A VLC `Playing` event alone does not prove that a video track or rendered frame is ready.

## UI and command flow

```mermaid
flowchart TD
    Input[Touch, keyboard, remote, toolbar] --> PageEvent[MainPage event/gesture]
    PageEvent --> Command[MainPageViewModel command]
    Command --> Service[TVService/provider]
    Command --> Message[AppMessenger playback or navigation intent]
    Message --> PageAction[MainPage playback/platform action]
    Service --> Models[ChannelItem and EPG state]
    Models --> UI[MAUI bindings and collection views]
```

The channel list and EPG detail are in `MainPage.xaml`. `MainPage.xaml.cs` handles navigation, platform window/surface behavior, and playback gestures. Other feature pages follow the `Views/*Page.xaml` and `ViewModels/*ViewModel.cs` pairing. Background refresh and notification work is scheduled through `BackgroundCommandWorker`.

## Android TV and remote-only page design

Android TV is a first-class target. Every page must remain usable with only a remote's **Up, Down, Left, Right, OK/Select, and Back** buttons. A touch-friendly layout is not enough: all actionable controls need a predictable directional route, a visible focused state, an OK action, and a Back exit path.

### Creating Android release builds

Use the deploy script for the build host. Running it without parameters creates the standard Android release. In Windows PowerShell:

```powershell
.\MAUI-Deploy-Windows-aab.ps1
```

On Linux:

```powershell
pwsh -File ./MAUI-Deploy-Linux-aab.ps1
```

To create an Android TV release, pass `-AndroidTV` and a distinct numeric version with `-AndroidTVVersion`:

```powershell
.\MAUI-Deploy-Windows-aab.ps1 -AndroidTV -AndroidTVVersion 2027002
```

```powershell
pwsh -File ./MAUI-Deploy-Linux-aab.ps1 -AndroidTV -AndroidTVVersion 2027002
```

The TV version is used for both `ApplicationVersion` and `ApplicationDisplayVersion`. The TV build selects `Platforms/Android/AndroidTVManifest.xml` (Leanback required, touchscreen and faketouch optional) and the Leanback launcher activity configuration. Standard Android builds retain the normal manifest and activity configuration. Every TV release artifact filename receives an `.AndroidTV` suffix before its extension (for example, `net.petrjanousek.OnlineTelevizor.2027002-Signed.AndroidTV.aab`). Keep the two version codes distinct as well.

### Key dispatch

`MainActivity` forwards Android key events to the app. `MainPage.OnKeyDown` is the application-level router. It maps platform key names through `KeyboardDeterminer.GetKeyAction`, then forwards keys to the page at the top of the navigation stack when that page implements `IOnKeyDown`. This means a pushed page must implement `IOnKeyDown`; otherwise it will block the main page's navigation but receive no usable remote behavior.

`IOnKeyDown` has two responsibilities:

- `OnKeyDown(string key, bool longPress)` handles directional navigation, OK, and Back.
- `OnTextSent(string text)` accepts text sent from a remote keyboard/text-entry integration when the page has text fields.

`KeyboardDeterminer` normalizes platform key names to `KeyboardNavigationActionEnum` (`Up`, `Down`, `Left`, `Right`, `OK`, `Back`, `Special`, or `Unknown`). Page handlers should switch on this action instead of duplicating Android/Windows key-name matching.

```mermaid
flowchart LR
    R[Android TV remote] --> A[MainActivity key event]
    A --> M[MainPage.OnKeyDown]
    M --> K[KeyboardDeterminer]
    K --> T{Top navigation page}
    T -->|IOnKeyDown| P[Page.OnKeyDown]
    T -->|MainPage| H[Main screen navigation]
    P --> F[Focus model / page actions]
    P -->|Back| N[Pop or close page]
    P -->|OK| X[Activate focused control]
```

### Pages with a linear focus model

For forms and simple pages, use `KeyboardFocusableItemList` and `KeyboardFocusableItem` rather than relying on platform-native focus order:

1. Implement `IOnKeyDown` on the page.
2. Name every logical stop and build the list in the intended order in `BuildFocusableItems()`. Call `KeyboardFocusableItem.CreateFrom(name, views)` for each stop. A logical stop can group a label/`BoxView` with its corresponding `Picker`, `Entry`, or `Switch`.
3. Subscribe to `OnItemFocusedEvent`. Scroll the containing `ScrollView` so the focused item is visible. If an item is unavailable because of a setting or selected provider, move to the next/previous valid item from this event instead of leaving focus on a hidden control.
4. On appearing, clear stale visual focus as appropriate. `FocusNextItem()` starts at the first item when there is no current focus; `FocusPreviousItem()` starts at the last. Both wrap at the ends.
5. In `OnKeyDown`, map with `KeyboardDeterminer.GetKeyAction`. Move focus on directional keys, invoke/toggle/focus the current control on OK, and pop the page on Back.
6. Implement `OnTextSent` for pages with `Entry` fields. `CreateFrom` automatically enables app key dispatch while an `Entry` is focused and disables it when the entry loses focus.

```csharp
private KeyboardFocusableItemList _focusItems;

private void BuildFocusableItems()
{
    _focusItems = new KeyboardFocusableItemList();
    _focusItems
        .AddItem(KeyboardFocusableItem.CreateFrom("Provider", new List<View>
            { ProviderBoxView, ProviderPicker }))
        .AddItem(KeyboardFocusableItem.CreateFrom("Save", new List<View>
            { SaveButton }));
    _focusItems.OnItemFocusedEvent += OnItemFocused;
}

public async void OnKeyDown(string key, bool longPress)
{
    switch (KeyboardDeterminer.GetKeyAction(key))
    {
        case KeyboardNavigationActionEnum.Down:
        case KeyboardNavigationActionEnum.Right:
            _focusItems.FocusNextItem();
            break;
        case KeyboardNavigationActionEnum.Up:
        case KeyboardNavigationActionEnum.Left:
            _focusItems.FocusPreviousItem();
            break;
        case KeyboardNavigationActionEnum.OK:
            Activate(_focusItems.FocusedItemName);
            break;
        case KeyboardNavigationActionEnum.Back:
            await Navigation.PopAsync();
            break;
    }
}
```

`KeyboardFocusableItem.Focus()` provides the current focus styling for `BoxView`, `Button`, and `Switch`; `DeFocus()` removes that styling. For other control types, add an explicit, high-contrast focused visual state instead of assuming that an invisible native focus marker will be clear on a TV. The names used in `Activate` should match the names registered by `BuildFocusableItems`.

`SettingsPage` is the richest example: it registers each logical form stop, skips stops hidden for the selected provider/configuration, scrolls the focused item into view, and maps OK to each control's activation behavior. `FilterPage` shows grouped controls and switching between content focus and toolbar focus. `AboutPage` and `TimerPage` are smaller examples.

### Main page navigation

`MainPage` does not use `KeyboardFocusableItemList`; it models focus as `SelectedPartEnum` (`ChannelsList`, `EPGDetail`, or `ToolBar`) plus `SelectedToolbarItemName`. Its `ActionKeyUp/Down/Left/Right` methods define the transitions. Keep that state model in sync with what is visible in portrait/landscape, preview, and full-screen playback. When a region is hidden, directions must route to a visible region instead of leaving an invisible selection active. During internal playback, directional keys change channels; OK controls playback/menu behavior and Back stops playback or follows the app's exit flow.

```mermaid
stateDiagram-v2
    [*] --> ChannelsList
    ChannelsList --> ChannelsList: Up / Down changes channel selection
    ChannelsList --> EPGDetail: Right when EPG is visible
    EPGDetail --> ChannelsList: Left
    ChannelsList --> ToolBar: Left
    EPGDetail --> ToolBar: Right
    ToolBar --> ToolBar: Left / Right changes toolbar item
    ToolBar --> ChannelsList: Down
    ToolBar --> Action: OK activates selected item
    Action --> ChannelsList: return from page/action
```

### Remote usability review

Before adding or changing a page, verify the full flow without touch or a mouse:

- Every interactive control is reachable using directions, with a visible focus indicator.
- Directional behavior is consistent and does not send focus to hidden or disabled controls; scrolling follows focus on long pages.
- OK activates the currently focused item and provides the expected toggle, picker, entry, or command behavior.
- Back consistently dismisses a dialog/page or returns from the current mode.
- Text fields can be entered, edited, and exited with the available remote keyboard flow; `OnTextSent` routes remote text to the active field where supported.
- The same paths work at TV distance, including larger font settings and both relevant orientations/layout modes.

## Platform-specific notes

- Android's internal player uses LibVLCSharp MAUI `VideoView`; playback waits briefly for its native surface to be loaded and sized before calling `Play`.
- Android playback can be internal or delegated to an external player according to settings. Android recording and foreground playback support live under `Platforms/Android` and the main page/service messaging path.
- Windows registers `Platforms/Windows/VideoViewHandler`. It creates an embedded native child window for VLC output and tracks layout/visibility through messenger messages. When changing video layout, preserve updates to both MAUI bounds and the native child window.
- Fullscreen and preview state changes are coordinated by `MainPage.ApplyGUI`. Keep video and no-video overlays synchronized for every `PlayingStateEnum` case.

## Build and change workflow

The project targets `net10.0-android` and, on Windows hosts, `net10.0-windows10.0.26100.0`. Package versions and target-specific LibVLC dependencies are in `OnlineTelevizor.MAUI.csproj`. The root `README.md` contains user-facing product details and deployment commands.

When modifying playback, follow the request through the UI command, messenger, player lifecycle, and platform surface. In particular, preserve cancellation/session checks when doing asynchronous player replacement and keep `StopPlayerSafe`, view detachment, and disposal ordered so old native output cannot cover the new surface.
