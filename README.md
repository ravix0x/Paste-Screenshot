<p align="center">
  <img src="docs/images/banner.png" alt="Paste Screenshot — save screenshots straight into any folder from the Windows 11 right-click menu" width="100%">
</p>

<p align="center">
  <img alt="Windows 11" src="https://img.shields.io/badge/Windows-11-0078D4?logo=windows11&logoColor=white">
  <img alt="No dependencies" src="https://img.shields.io/badge/dependencies-none-2ea44f">
  <img alt="Size" src="https://img.shields.io/badge/size-~50%20KB-blue">
  <img alt="License: MIT" src="https://img.shields.io/badge/license-MIT-yellow">
  <a href="https://github.com/ravix0x/Paste-Screenshot/releases/latest"><img alt="Latest release" src="https://img.shields.io/github/v/release/ravix0x/Paste-Screenshot?color=8A2BE2"></a>
</p>

<p align="center">
  <b>Win + Shift + S → open a folder → <kbd>Ctrl</kbd> + <kbd>V</kbd>. That's it.</b><br>
  <sub>Prefer the mouse? Right-click → <i>Paste screenshot here</i>.</sub>
</p>

---

## Why this exists

You take a screenshot with **Win + Shift + S**. Windows puts it on the clipboard and stops there.

You open the folder where it belongs, press **Ctrl + V**, and nothing happens. File Explorer can't paste an image. So you open Paint, paste, click *Save as*, find the folder again, type a name, pick PNG, and save. That's six steps for something that should take one.

**Paste Screenshot gives File Explorer the missing step.** Press **Ctrl + V** in any folder, or right-click and choose **Paste screenshot here**. Your screenshot is saved in that folder as a PNG with a clear, timestamped name.

The menu item sits in the **main Windows 11 right-click menu**, next to *Open in Terminal*, not hidden under *Show more options*. The whole thing is a single, readable C# file (about 500 lines) with no tray icon. It needs no runtime to download and doesn't phone home.

<p align="center">
  <img src="docs/images/context-menu.png" alt="Paste screenshot here in the Windows 11 File Explorer right-click menu, with a freshly pasted screenshot in the folder" width="460">
</p>

## Features

- ⌨️ **Ctrl + V just works.** Press Ctrl + V in a folder or on the desktop, and the screenshot is saved there. Normal copy and paste of files and text is untouched.
- 📋 **One click from clipboard to file.** It saves whatever image is on the clipboard as a lossless PNG.
- 🪟 **Native Windows 11 menu.** It appears in the modern right-click menu, the same way built-in commands do.
- 📁 **Works where you right-click.** Right-click the empty space inside a folder, or right-click a folder's icon to drop the screenshot into it.
- 🕒 **Sensible file names.** Files are named like `Screenshot 2026-12-22 105102.png`, and it never overwrites a file (a second one becomes `... (2).png`).
- 🖼️ **Works with any image source.** It handles Snipping Tool, Print Screen, images copied from a browser, and image files copied with Ctrl + C. It keeps transparency when the source has it.
- 🪶 **Tiny and quiet.** The whole install is about 50 KB. A small helper for the Ctrl + V shortcut starts when you sign in. You can turn it off in **Settings › Apps › Startup**, and the right-click menu still works without it.
- 🔍 **Built on your PC, from source.** The installer compiles the app from the code in this repo with the C# compiler that already ships with Windows. Nothing pre-built is downloaded.

## Install (2 minutes)

> **Requires:** Windows 11 and an account that can approve administrator prompts.

**Step 1: Download.** Get **`Paste-Screenshot-v1.1.0.zip`** from the [latest release](https://github.com/ravix0x/Paste-Screenshot/releases/latest). Or click the green **Code** button, then **Download ZIP**, or clone it:

```powershell
git clone https://github.com/ravix0x/Paste-Screenshot.git
```

**Step 2: Extract.** Right-click the downloaded ZIP, choose **Extract All…**, then **Extract**.

**Step 3: Run the installer.** Open the extracted folder and double-click **`Install.cmd`**.
If Windows asks *"Do you want to run this file?"*, click **Run**.

**Step 4: Approve.** Windows asks *"Do you want to allow this app to make changes to your device?"* Click **Yes**. ([Why admin rights?](#why-does-the-installer-need-admin-rights))

**Step 5: Done.** A window shows the four install steps and closes by itself. You can delete the downloaded folder afterwards. The app lives in `%LOCALAPPDATA%\Programs\PasteScreenshot`.

## How to use it

1. **Take a screenshot.** Press **Win + Shift + S**, then drag over the area you want. Print Screen, or copying any image, works too.
2. **Open the folder** where the screenshot should go, or go to the desktop.
3. **Paste it**, with either the keyboard or the mouse:
   - ⌨️ Click an empty spot in the file list and press **Ctrl + V**.
   - 🖱️ Right-click the empty space (or a folder's icon) and click **Paste screenshot here**.

The PNG appears right away. With the right-click menu, if the clipboard has no image, you get a short reminder to take a screenshot first.

> **How Ctrl + V stays safe:** the shortcut only steps in when the clipboard holds an image *and no files*, and the file list (not the address bar, the search box or a file you're renaming) has focus. In every other case, Ctrl + V does exactly what it always did.

## How it works

Windows 11's new right-click menu only accepts commands from apps that have a **package identity**. Paste Screenshot gets one with a tiny *identity-only* package (a "sparse package") that points at the app installed in your user folder:

```mermaid
flowchart LR
    A["You right-click<br/>in a folder"] --> B["File Explorer<br/>(Windows 11 menu)"]
    B -- "asks for the command<br/>(IExplorerCommand via COM)" --> C["PasteScreenshot.exe<br/>-Embedding"]
    C -- "title + icon" --> B
    B -- "you click it:<br/>Invoke(folder)" --> C
    C --> D["Reads the clipboard image"]
    D --> E["Saves Screenshot &lt;date time&gt;.png<br/>into that folder"]
```

| Piece | What it does |
| --- | --- |
| [`src/PasteScreenshot.cs`](src/PasteScreenshot.cs) | The whole app: a small out-of-process COM server that implements `IExplorerCommand`, the Ctrl + V helper (a keyboard hook that only acts in Explorer's file list), and the clipboard-to-PNG saver. |
| [`src/AppxManifest.xml`](src/AppxManifest.xml) | Declares the package identity, the COM server and the `windows.fileExplorerContextMenus` entries for folders and folder backgrounds. |
| [`build.ps1`](build.ps1) | Draws the icon, compiles the app with the built-in .NET Framework `csc.exe`, and assembles the identity package. No Windows SDK is needed. |
| [`install.ps1`](install.ps1) / [`uninstall.ps1`](uninstall.ps1) | Copy the app into place and register or remove the package. `Install.cmd` and `Uninstall.cmd` are double-click wrappers. |

## Uninstall

Double-click **`Uninstall.cmd`** in the downloaded folder and click **Yes** on the prompt. Or run this:

```powershell
powershell -ExecutionPolicy Bypass -File "$env:LOCALAPPDATA\Programs\PasteScreenshot\uninstall.ps1"
```

This removes the menu entry, the Ctrl + V helper, the package and the app folder.

## FAQ

### Why does the installer need admin rights?
Paste Screenshot isn't signed with a paid code-signing certificate. Windows 11 lets you install an *unsigned* app package, but only with administrator approval when the package includes a program. In exchange, you can read every line that runs, and the installer compiles it on your machine. It asks for admin rights once, and only to register the package.

### "Paste screenshot here" doesn't show up
- Restart File Explorer: press **Ctrl + Shift + Esc**, find **Windows Explorer**, and click **Restart**. Or sign out and back in. The installer does this automatically when you reinstall.
- Make sure you're on **Windows 11**. Windows 10 doesn't have the new menu.
- Check that the package is registered: `Get-AppxPackage PasteScreenshot`.

### Nothing happens when I click it
Make sure an image is on the clipboard. Look at `%LOCALAPPDATA%\Programs\PasteScreenshot\log.txt`, which records each save and any error.

### Ctrl + V doesn't paste the screenshot
- Click an empty spot in the file list first, so the list (not the address bar) has focus.
- If you copied an image *file*, Ctrl + V copies the file as usual. The shortcut is only for image data, such as a fresh screenshot.
- The helper starts at sign-in. After installing, it runs right away. If you turned it off, re-enable **PasteScreenshot** in **Settings › Apps › Startup**, then sign out and back in.

### How do I turn off the Ctrl + V shortcut?
Turn off **PasteScreenshot** in **Settings › Apps › Startup**, then sign out and back in. The right-click menu keeps working.

### Can I choose the file name or format?
Not yet. Files are always saved as PNG with a timestamped name, which avoids a dialog and keeps things in order. Ideas and PRs are welcome.

### Does it send anything anywhere?
No. It has no network code at all. The Ctrl + V helper looks only at whether Ctrl + V was pressed. It never records or stores what you type. The app reads the clipboard only when you paste, and writes one file to the folder you chose.

## Build from source

The installer builds everything for you. To build without installing:

```powershell
powershell -ExecutionPolicy Bypass -File .\build.ps1
```

The output goes to `dist\`: `PasteScreenshot.exe`, the identity package `PasteScreenshot.msix`, and the logo assets.

## Contributing

Issues and pull requests are welcome, especially for these:

- A setting for the file name pattern or format (JPG/WebP)
- Showing the item only when an image is on the clipboard
- Translations of the menu text

---

<p align="center">
  If Paste Screenshot saved you a few clicks, please consider giving it a ⭐. It helps other people find it.
</p>

<p align="center">
  <a href="LICENSE">MIT License</a> · Made for everyone who has ever pressed Ctrl + V in File Explorer and waited.
</p>
