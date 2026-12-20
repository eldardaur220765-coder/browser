# NEXORA Browser

A lightweight Windows desktop browser built with WPF and Microsoft Edge WebView2.

## Features
- Custom dark browser UI with Nebula, Inferno, and Violet themes.
- Tabs, address/search bar, navigation controls, and custom window buttons.
- Game Mode that suspends inactive tabs.
- Lazy WebView2 initialization and a shared browser environment.
- Windows x64 self-contained publish through GitHub Actions.
- SHA-256 checksum generated for every build.

## Requirements
- Windows 10/11 x64.
- Microsoft Edge WebView2 Evergreen Runtime.

The .NET application is published self-contained. The WebView2 Runtime remains a system prerequisite to avoid bundling a second browser engine and increasing the download size.

## Build
Push to main or run the Build NEXORA workflow manually. The workflow publishes a Windows x64 ZIP containing NEXORA.exe and NEXORA.exe.sha256.
