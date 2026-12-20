# NEXORA Browser

NEXORA is a Windows desktop browser application with its own WPF shell, local browser data, privacy controls, and resource-management logic.

## Browser features

- Tabbed browsing with lazy WebView2 creation and a shared browser environment.
- Persistent bookmarks, browsing history, and session restoration.
- Download manager with progress, pause, resume, cancel, and open actions.
- Tracker protection using WebView2's built-in tracking prevention plus an additional curated request filter.
- Memory saver that suspends inactive tabs, avoids suspending tabs playing audio/video in normal mode, and exposes browser-process memory statistics.
- Game Mode that immediately suspends inactive tabs.
- Search engine selection: Bing, Google, and DuckDuckGo.
- Three themes: Nebula, Inferno, and Violet.
- Custom window controls and keyboard shortcuts.

## Engine and resource use

NEXORA does not bundle a second browser engine. It uses the installed Microsoft Edge WebView2 Runtime, while NEXORA owns the browser shell, profile data, bookmarks, history, downloads, protection settings, and tab lifecycle. WebView2's documented suspend/resume APIs are used for background-tab memory savings. Actual RAM use depends on the pages opened and must be measured on the target Windows device.

## Requirements

- Windows 10/11 x64.
- Microsoft Edge WebView2 Evergreen Runtime.

## Build

Push to main or run the Build NEXORA workflow in GitHub Actions. The workflow publishes a Windows x64 ZIP containing NEXORA.exe and NEXORA.exe.sha256.

## Data locations

- Browser profile: %LOCALAPPDATA%\NEXORA\Profile
- Browser settings, bookmarks, history, and session: %LOCALAPPDATA%\NEXORA\browser-state.json
- Downloads: %USERPROFILE%\Downloads\NEXORA
