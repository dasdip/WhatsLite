# WhatsLite v1.4 — Lightweight Native Desktop Client for WhatsApp Web
> **Created & Developed by [Mr. Dipendu Das](https://github.com/dasdip)**

[![Release](https://img.shields.io/badge/Release-v1.4-brightgreen.svg)](https://github.com/dasdip/WhatsLite/releases)
[![Platform](https://img.shields.io/badge/Platform-Windows%2010%20%2F%2011-blue.svg)](https://microsoft.com)
[![Engine](https://img.shields.io/badge/Engine-Microsoft%20WebView2-teal.svg)](https://developer.microsoft.com/microsoft-edge/webview2/)
[![RAM Usage](https://img.shields.io/badge/RAM%20Usage-%3C%2015%20MB-success.svg)](https://github.com/dasdip/WhatsLite)
[![Installer Size](https://img.shields.io/badge/Installer%20Size-~402%20KB-orange.svg)](https://github.com/dasdip/WhatsLite/releases)
[![License](https://img.shields.io/badge/License-MIT-lightgrey.svg)](LICENSE)

**WhatsLite** is an ultra-fast, lightweight native Windows desktop client for WhatsApp Web built using Microsoft's evergreen **WebView2** runtime. 

Unlike traditional Electron-based wrappers that bundle a full 200+ MB Chromium browser and consume 400+ MB of RAM, WhatsLite taps directly into the high-performance WebView2 runtime already built into Windows 10 and 11. It delivers sub-second instant startup, near-zero idle memory consumption (< 15 MB), true multi-account isolation, and seamless native Windows integration.

---

## ⚡ Electron vs. WhatsLite Comparison

| Feature | Standard Electron Apps | WhatsLite v1.4 |
|---|:---:|:---:|
| **Installer Size** | 150 MB – 250 MB | **~385 KB** |
| **Installed Disk Footprint** | 350 MB – 500 MB | **< 2 MB** |
| **RAM Usage (Idle)** | 400 MB – 650 MB | **< 15 MB** |
| **Startup Time** | 3 – 6 seconds | **< 1 second** |
| **Multi-Account Support** | ❌ None (or clumsy tabs) | **✔️ True isolated accounts** |
| **Active-Only Notifications** | ❌ Background noise from all | **✔️ Mutes background accounts** |
| **Windows Theme Sync** | ❌ Inconsistent / manual | **✔️ Real-time Light/Dark sync** |
| **Offline Handling** | ❌ Ugly browser dinosaur | **✔️ Custom WhatsApp-themed page** |

---

## ✨ Complete Feature Breakdown

### 👥 1. True Multi-Account Management
* **100% Session Isolation**: Run multiple independent WhatsApp accounts (e.g. *Personal*, *Work*, *Client*) simultaneously. Each account has its own isolated cookie jar, local storage, and cache directory.
* **Smart Login Detection**:
  * Automatically detects unlinked accounts (`No Account Logged In`).
  * Prompt dialog pops up the moment a QR code is scanned, letting you name the account immediately.
  * The `➕ Add Account...` option only appears once your first account is linked.
* **Account Controls**:
  * `✏️ Edit User Name`: Easily rename accounts at any time.
  * `🗑️ Delete Account`: Completely clears stored login sessions and cookies with one click.
* **Minimalist Interface**:
  * Main window title displays strictly `WhatsLite` (or `(N) WhatsLite` when unread messages arrive).
  * In-app menu bar displays strictly `Switch Account ▾`. Account names only appear inside dropdown menus.

### 🌓 2. Dynamic Windows Light / Dark Theme Synchronization
* **Adaptive Title Bar & Menu Header**:
  * Automatically queries Windows color mode (`AppsUseLightTheme`).
  * **Dark Mode**: Activates native Windows immersive dark title bar (`DWMWA_USE_IMMERSIVE_DARK_MODE`) with dark `#182229` in-app header and dark dropdowns.
  * **Light Mode**: Automatically flips to clean white title bar with matching `#f0f2f5` light header and light dropdowns.
* **Live Real-Time Switching**: Listens to Windows `WM_SETTINGCHANGE` and `WM_THEMECHANGED` messages to switch themes in real-time when you toggle Dark/Light mode in Windows Settings — no restart required.
* **Unified Dialogs**: Modal windows (**About WhatsLite**, **Edit User Name**) automatically match the active Windows theme.

### 🌐 3. Dedicated Zero-Latency Offline Experience
* **Custom No-Internet Screen**:
  * When disconnected, WhatsLite completely suppresses Chromium's default dinosaur/error page (`IsBuiltInErrorPageEnabled = false`).
  * Displays an app-themed dark screen: *"Not Connected to the Internet — Click Reload when you Have Active Internet"*.
  * Features an emerald **Reload** button with automatic reconnect detection when network connectivity returns.
* **Instant 0 ms Pre-Flight Check**: Checks network interface availability before navigating, eliminating browser connection timeouts when offline.

### 🔕 4. Smart Notifications & Dual Mute Controls
* **Zero Background Interruptions**:
  * Audio chimes, Windows desktop toasts, taskbar flashing, and badge increments trigger **strictly for the active account**.
  * Inactive background accounts are automatically muted and have their web notification APIs silenced.
* **Quick Header Mute/Unmute Button**:
  * Added a dedicated mute toggle right in the header bar (just to the left of the minimize button):
    * `🔊  Sound` (WhatsApp Green): Notification audio enabled.
    * `🔇  Muted` (Coral Red): Notification audio silenced.
  * Click anytime to instantly toggle sound without opening menus.
* **Tray Icon "Mute Notification Sound" Toggle**:
  * Right-click the system tray icon anytime to toggle sound with a persistent checkmark.
  * Silences incoming message chimes and audio alerts while preserving visual unread badges and desktop toasts.
  * Preference is automatically saved and remembered across restarts.

### 🖥️ 5. Native Windows Desktop Integration
* **Permanent System Tray Presence**:
  * The WhatsLite icon stays **always visible in the system tray** from the moment the app starts, regardless of whether the main window is open, minimized, or hidden.
  * It remains running safely in the tray until you explicitly choose **Quit WhatsLite** from the tray icon menu.
  * Left-clicking the tray icon smoothly toggles the window between front and tray.
* **Clean Lifecycle Management**:
  * Minimize (`[-]`) minimizes normally to the taskbar.
  * Close (`[X]`) hides silently to the System Tray to keep receiving messages in the background.
* **Dynamic Badges**: Real-time unread message counts are overlaid directly onto both the Taskbar icon and System Tray icon.
* **Automatic Memory Optimizer**: Trims the application's working set memory whenever minimized to tray.

### 🛡️ 6. 100% Ban-Safe & Clean-Safe Architecture
* **Zero Ban Risk**: Connects directly to the official `https://web.whatsapp.com/` endpoint using Microsoft's official Chromium engine with standard Edge User-Agents. No reverse-engineered APIs or modified APKs.
* **Cleaner Protected**: Session logins are stored safely in `%APPDATA%\WhatsLite\`, which is whitelisted by Windows Disk Cleanup and third-party cleaners (CCleaner, BleachBit).

### ℹ️ 7. In-App About Screen & Credits
* Accessible directly from the menu below account management.
* Displays Creator & Developer attribution: **Mr. Dipendu Das**.
* Features detailed technical specifications and a convenient **`[ ← Back ]`** button to return cleanly to chats.

### 🔒 8. Privacy Blur Mode (`Ctrl+Shift+B`)
* **One-Click Header & Tray Toggle**: Toggle `👁 Blur Off` / `🔒 Blur On` right in the top bar (or press `Ctrl+Shift+B`) to blur chat names, profile photos, and messages on screen.
* **Hover to Reveal**: Simply move your mouse over any chat row, contact header, or message bubble to temporarily unblur and read it cleanly.

### 💬 9. Message Unsaved Numbers & `whatsapp://` Links (`Ctrl+N`)
* **Direct Click-to-Chat**: Click **`💬 New Chat`** (or press `Ctrl+N`) to enter any phone number with country code and open a WhatsApp chat without saving it to your contacts.
* **`whatsapp://` Protocol Support**: Links clicked in Chrome/Edge (`whatsapp://send?...`, `wa.me/...`) route seamlessly into your running WhatsLite window.

### 🔄 10. Automatic GitHub Releases Updates
* Checks `https://github.com/dasdip/WhatsLite/releases` silently on startup (or manually via **Check for Updates...**).
* Automatically downloads and applies updates in-place for both installed (`WhatsLiteSetup.exe`) and portable (`WhatsLite.exe`) setups while preserving all your WhatsApp sessions.

---

## 📦 Downloads & Installation

| Package | Size | Description |
|---|---|---|
| **[WhatsLiteSetup.exe](WhatsLiteSetup.exe)** | **~402 KB** | **Recommended.** Standalone wizard installer. Creates Desktop & Start Menu shortcuts, registers `whatsapp://` links, and registers in Windows Settings > Apps with a clean uninstaller. |
| **[WhatsLite.exe](WhatsLite.exe)** | **~182 KB** | **Portable Executable.** Direct standalone executable with zero installation needed. |
| **[WhatsLite-v1.4.0.zip](WhatsLite-v1.4.0.zip)** | **~674 KB** | **Full Release Archive.** Includes executables, runtimes, uninstaller, and icon. |
| **[WhatsLite-v1.4.0-Source.zip](WhatsLite-v1.4.0-Source.zip)** | **~306 KB** | **Source Code Archive.** Complete project source code (.cs), assets, manifests, and build scripts. |

---

## 🚀 Release History & Changelog

### 🌟 v1.4 — Privacy Blur, Unsaved Number Messaging & Auto-Updater
* Added **Privacy Blur Mode** (`🔒 Blur On` / `👁 Blur Off` header button, tray option, and `Ctrl+Shift+B` shortcut) with hover-to-reveal CSS.
* Added **💬 Message Unsaved Number** dialog (`Ctrl+N`) to open chats without saving contacts.
* Added **`whatsapp://` Protocol Handler** registration and single-instance link routing from external browsers.
* Added **GitHub Releases Auto-Updater** (`dasdip/WhatsLite`) supporting one-click in-place updates for both installed and portable setups.
* Fixed JSON backslash-escaping issue in multi-account storage (`AccountManager`).

### 🌟 v1.3 — Dynamic Windows Theme Synchronization & Dual Sound Controls
* Added dynamic Windows Light/Dark theme synchronization for title bar & in-app header.
* Implemented real-time `WM_SETTINGCHANGE` detection for on-the-fly theme switching.
* Synchronized title bars for modal dialogs (**About**, **Rename Account**).
* Added quick Mute/Unmute audio button directly on the right side of the header bar.
* Added "Mute Notification Sound" toggle to the system tray context menu with persistent state.
* Upgraded system tray icon to remain permanently visible until explicitly closed via tray.
* Added standalone source code archive package (`WhatsLite-v1.3.0-Source.zip`).

### 🌟 v1.2 — Dedicated Offline Mode & Creator Credits
* Replaced default browser error screens with a custom WhatsApp-styled offline screen.
* Added zero-delay (`0 ms`) pre-flight network checks and auto-reconnection on restore.
* Added the **About WhatsLite** section featuring Creator credits: **Mr. Dipendu Das**.
* Refined high-DPI scaling layout for 125% and 150% Windows display scaling.

### 🌟 v1.1 — Multi-Account Architecture & Active Notifications
* Implemented isolated multi-account architecture with separate data storage.
* Added smart QR code login detection with account naming popup.
* Added account rename (`✏️ Edit User Name`) and session wipe (`🗑️ Delete Account`).
* Implemented active-account-only notifications, muting background accounts.
* Streamlined header labels: strictly `WhatsLite` and `Switch Account ▾`.

### 🌟 v1.0 — Initial Release (The Foundation)
* Built lightweight evergreen WebView2 architecture (< 400 KB installer, < 15 MB RAM).
* Implemented window lifecycle (minimize to taskbar, close to system tray).
* Added real-time unread badges for Taskbar and System Tray.
* Integrated memory trimming optimizer on tray minimize.
* Built standalone installer with Add/Remove Programs integration and uninstaller.

---

## 🛠️ Building from Source

WhatsLite compiles directly with the native C# compiler included with Windows (`csc.exe` in .NET Framework 4.8) — no heavy IDE or Visual Studio installation required!

1. **Clone the repository**:
   ```cmd
   git clone https://github.com/dasdip/WhatsLite.git
   cd WhatsLite
   ```

2. **Build the portable application (`WhatsLite.exe`)**:
   ```cmd
   build.bat
   ```

3. **Build the standalone installer (`WhatsLiteSetup.exe`)**:
   ```cmd
   build_installer.bat
   ```

4. **One-Click GitHub Sync**:
   ```cmd
   setup_git_and_push.bat
   ```

---

## 📄 License & Disclaimer

* **License**: Released under the [MIT License](LICENSE). Free for personal and commercial use.
* **Disclaimer**: WhatsLite is an independent open-source project and is not affiliated with, endorsed by, or sponsored by WhatsApp or Meta. All trademarks belong to their respective owners.
