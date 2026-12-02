# Folder Navigator

**Hold right-click. Go anywhere.**

A tiny Windows tray tool, like iPhone's AssistiveTouch for your folders. Hold the right mouse button, a wheel of your 6 favourite folders appears around the cursor, drag towards one and let go. It opens.

[![Watch the demo](docs/demo.jpg)](docs/demo.mp4)

*Click the image to watch the 21-second demo.*

## Features

- **Radial folder wheel:** hold right-click anywhere (default 2 s, adjustable) to open a wheel of 6 folders. Drag and release to open one.
- **Fast:** asks the running Windows shell to open the folder instead of starting a new `explorer.exe`, so it opens in well under a second.
- **No duplicates:** if the folder is already open in an Explorer window, that window is brought to the front instead. This also works if you've gone into a subfolder in that window. A folder that contains your other folders (like Desktop) only reuses a window showing exactly that folder.
- **Normal right-click still works:** a quick click shows the usual context menu, and right-dragging (e.g. copying files in Explorer) passes straight through.
- **Cancel any time:** release in the centre ✕ or left-click.
- **Easy settings:** double-click the tray icon to set each folder (type a path, Browse…, or drag a folder from Explorer onto the path box). The name fills in from the folder automatically.
- **Start with Windows** and an **Enabled** switch, both in settings and the tray menu.
- Slots can also point at a file, a program or a web address.

## Build

No installs needed. It's a single C# file built with the compiler that ships with Windows (.NET Framework 4.x):

```powershell
.\build.ps1
```

This builds `FolderNavigator.exe` and installs a copy in `%LOCALAPPDATA%\Programs\FolderNavigator`, then starts it. Look for the icon in the system tray. The installed copy is the one that starts with Windows. Windows can skip startup programs stored in a OneDrive folder.

## Command line

```powershell
FolderNavigator.exe --open "C:\some\folder"
```

Opens the folder (or brings its window to the front) and exits. Handy for desktop or taskbar shortcuts.

## Notes

- Settings are saved in `%APPDATA%\FolderNavigator\config.txt`.
- Windows running as administrator may not receive the replayed right-click while the tool is running. Run Folder Navigator as administrator too, or switch it off from the tray menu.
- With Windows 11 Explorer tabs, a folder that is open in a background tab can't be switched to, so it opens normally instead.
- Some antivirus products may flag unsigned home-built tools that watch the mouse. If yours does, ask your IT team to allow the file rather than working around it.

## License

[MIT](LICENSE)
