<p align="center">
<a href="https://github.com/yipianguying/Pane/releases/latest"><picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/images/hero-dark.jpg">
  <img src="docs/images/hero-light.jpg" alt="Pane: a frosted-glass productivity tool for Windows 11 — launcher, clipboard, screenshot, mouse gestures, super panel, AI, memos, word splitter, file dialog jump, batch rename, power timer, and Pane Cloud sync across PCs, the web and iPhone" width="100%">
</picture></a>
</p>

<p align="center">
  <a href="https://github.com/yipianguying/Pane/releases/latest"><img src="https://img.shields.io/github/v/release/yipianguying/Pane?style=flat-square&color=5874c9&label=release" alt="Latest release"></a>
  <img src="https://img.shields.io/badge/Windows%20x64-11%20recommended%20%C2%B7%2010%20supported-5874c9?style=flat-square" alt="Windows x64: Windows 11 recommended, Windows 10 supported">
  <img src="https://img.shields.io/badge/UI-%E7%AE%80%E4%BD%93%20%C2%B7%20%E7%B9%81%E9%AB%94-5874c9?style=flat-square" alt="UI: Simplified and Traditional Chinese">
  <a href="LICENSE"><img src="https://img.shields.io/badge/license-GPL--3.0-5874c9?style=flat-square" alt="License GPL-3.0"></a>
</p>

<p align="center">
  <a href="README.md">简体中文</a> · <b>English</b><br>
  <a href="https://github.com/yipianguying/Pane/releases/latest"><b>Download</b></a> ·
  <a href="#capabilities">Capabilities</a> ·
  <a href="#pane-cloud">Pane Cloud</a> ·
  <a href="#install">Install</a> ·
  <a href="#privacy">Privacy</a> ·
  <a href="#build-from-source">Build</a>
</p>

<p align="center">
  A small resident app that brings a launcher, clipboard history, screenshots and mouse gestures together<br>
  in one frosted-glass interface — large corners, thin highlight edges, soft shadows, following the system light / dark theme.<br>
  Only the features you actually use, with a low resident footprint.<br>
  <sub>This repository is a fork of <a href="https://github.com/LBEILC/Pane">LBEILC/Pane</a> with official Windows 10 2004+ support (verified on real hardware), kept in sync with upstream and tuned for low-spec PCs.</sub>
</p>

> [!NOTE]
> The interface is available in Simplified and Traditional Chinese only. The screenshots below are in Chinese.

<p><a name="capabilities"></a><picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/images/section-features-dark.png">
  <img src="docs/images/section-features-light.png" alt="01 / CAPABILITIES" width="100%">
</picture></p>

Each block is a *capability* you can turn on or off in **Settings → Capabilities**. A disabled capability registers no hotkeys and installs no hooks.

| | Capability | What it does | Default |
|:-:|---|---|---|
| <img src="docs/images/icons/search.svg" width="22" alt=""> | Launcher | Search apps and files, calculate, run system commands, search the web, translate or ask AI about any text | `Alt+Space` |
| <img src="docs/images/icons/clipboard.svg" width="22" alt=""> | Clipboard | Keeps copied text, images and files; search, pin, tag and paste again | `Alt+V`, can replace `Win+V` |
| <img src="docs/images/icons/scissors.svg" width="22" alt=""> | Screenshot | Freeze the screen, select a region or snap to a window, annotate, then copy, save or pin it on screen | `Ctrl+F1` |
| <img src="docs/images/icons/gesture.svg" width="22" alt=""> | Mouse gestures | Hold the right button and draw directions to send shortcuts or manage windows; imports WGestures 1 / 2 configs | Right-drag |
| <img src="docs/images/icons/pointer.svg" width="22" alt=""> | Super panel | Act on selected text or files in place; shows folders in file dialogs and favourite apps elsewhere | Long-press mouse Back button |
| <img src="docs/images/icons/ai.svg" width="22" alt=""> | AI & image recognition | Translate, ask, polish, recognize text in images — with your own API key or ChatGPT account | In launcher, clipboard, super panel |
| <img src="docs/images/icons/memo.svg" width="22" alt=""> | Memos | Quick notes saved as `.md` files; the first line is the title; tags and Markdown preview | `bw <text>` in launcher |
| <img src="docs/images/icons/words.svg" width="22" alt=""> | Word splitter | Split text into word chips, pick a few and copy | `Ctrl+B` on a clipboard text item |
| <img src="docs/images/icons/folder.svg" width="22" alt=""> | File dialog jump | Jump an Open / Save As dialog to a folder already open in Explorer | `Ctrl+G` |
| <img src="docs/images/icons/pencil.svg" width="22" alt=""> | Batch rename | Replace text, add numbers, change extensions — preview first, undo afterwards | Type “重命名” in launcher |
| <img src="docs/images/icons/timer.svg" width="22" alt=""> | Power timer | Shut down, restart or sleep at a set time, with a one-minute warning | Type “30分钟后关机” in launcher |
| <img src="docs/images/icons/cloud.svg" width="22" alt=""> | Pane Cloud | Optional end-to-end encrypted sync of clipboard, memos and settings across PCs, the web and iPhone | Settings → Account |

<p align="center"><picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/images/feat-launcher-dark.jpg">
  <img src="docs/images/feat-launcher-light.jpg" alt="Launcher: searching files, with an action row for the typed text" width="49%">
</picture>
<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/images/feat-clipboard-dark.jpg">
  <img src="docs/images/feat-clipboard-light.jpg" alt="Clipboard history with pinned items, tags and images" width="49%">
</picture>
<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/images/feat-screenshot-dark.jpg">
  <img src="docs/images/feat-screenshot-light.jpg" alt="Screenshot with rectangle, arrow, text, numbered and highlighter annotations, plus the toolbar" width="49%">
</picture>
<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/images/feat-ocr-dark.jpg">
  <img src="docs/images/feat-ocr-light.jpg" alt="Image recognition window: the captured image on the left, the recognized text on the right" width="49%">
</picture></p>

<p><a name="pane-cloud"></a><picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/images/section-cloud-dark.png">
  <img src="docs/images/section-cloud-light.png" alt="02 / PANE CLOUD" width="100%">
</picture></p>

**Pane Cloud** is an optional paid service that syncs settings, usage history, clipboard and memos between your PCs. Every local feature works without signing in.

<p align="center"><picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/images/sync-dark.jpg">
  <img src="docs/images/sync-light.jpg" alt="Pane Cloud on the web and on iPhone: clipboard items labelled with the device they came from" width="100%">
</picture></p>

- **End-to-end encryption**: content is encrypted on your device with a key derived from your password; the server only stores ciphertext.
- **Web app**: sign in at [pane.lubeiluchen.com/app/](https://pane.lubeiluchen.com/app/) to view and copy your clipboard, edit memos, manage tags and send text or images to your PC.
- **iPhone**: a TestFlight beta is coming soon — view your PC clipboard and memos, and send text or images to your PC from the share sheet or Shortcuts.
- Servers are in Hong Kong. Pricing and FAQ: [pane.lubeiluchen.com](https://pane.lubeiluchen.com/pricing.html).

<p><a name="install"></a><picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/images/section-install-dark.png">
  <img src="docs/images/section-install-light.png" alt="03 / INSTALL" width="100%">
</picture></p>

**System**: Windows 11 x64 is recommended for the full frosted-glass look and screenshot experience. Windows 10 2004 (build 19041) or later x64 is supported: Pane switches to solid light / dark window backgrounds and GDI screenshots; recording, long screenshots, pins and other features all work (verified on a real Windows 10 machine in this fork). Frosted glass and system rounded corners are Windows 11 only and rendered as solid windows on Windows 10.

1. Download `Pane-Setup-<version>.exe` (installer, recommended) or `Pane-Portable-<version>.zip` from [Releases](https://github.com/yipianguying/Pane/releases/latest).
2. The installer is not code-signed. If SmartScreen shows “Windows protected your PC”, click **More info → Run anyway**.
3. The installer installs per user to `%LOCALAPPDATA%\Programs\Pane` without admin rights; data lives in `%APPDATA%\Pane`. The portable build keeps everything in a `data` folder next to the program.

Pane updates itself in the background (GitHub, Mirror酱 or Pane Cloud as the source). Optional: [Everything](https://www.voidtools.com/) 1.4+ for file search, your own AI API key or ChatGPT account. The official installer and portable build bundle a common-character subset of [MiSans](https://hyperos.mi.com/font) for the default UI font; a full MiSans VF installed on your PC takes precedence.

<p><a name="privacy"></a><picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/images/section-privacy-dark.png">
  <img src="docs/images/section-privacy-light.png" alt="04 / PRIVACY" width="100%">
</picture></p>

- No sign-in required for any local feature, and no usage telemetry.
- Clipboard history and screenshots stay on your PC; content marked “exclude from history” by password managers is never recorded.
- Pane only goes online to check for updates, to call the AI service you configured, to fetch search suggestions for web-search keywords (can be turned off), and — if you opt in — for Pane Cloud.

<p><a name="build-from-source"></a><picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/images/section-community-dark.png">
  <img src="docs/images/section-community-light.png" alt="05 / COMMUNITY" width="100%">
</picture></p>

Questions and feature requests: [Issues](https://github.com/LBEILC/Pane/issues) or the QQ group [1131911368](https://qm.qq.com/q/x1BlWfEO2e). Security reports: see [SECURITY.md](SECURITY.md).

Requires Windows 11, the .NET 10 SDK and Visual Studio 2022 with the “Desktop development with C++” workload.

```powershell
# Development build (JIT), output in src/Pane.App/bin/jit
powershell -ExecutionPolicy Bypass -File src/Pane.App/scripts/build.ps1 -Mode jit

# Installer (NativeAOT), output in dist/
powershell -ExecutionPolicy Bypass -File scripts/package.ps1
```

Licensed under [GPL-3.0](LICENSE) with a Section 7 exception for Microsoft runtime components ([LICENSE-EXCEPTION.md](LICENSE-EXCEPTION.md)). Third-party notices: [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md). Icons from [Lucide](https://lucide.dev) (ISC). The MiSans subset shipped in official binaries is © Xiaomi Inc., distributed under the MiSans Font IP License Agreement (`ThirdParty\MiSans-LICENSE.pdf`, `MiSans-NOTICE.txt`); it is not part of this repository and is not licensed under GPL-3.0.

The visual style is inspired by MyDockFinder; interactions draw on uTools, WGestures, TieZ and PixPin (interaction only, no code from them).
