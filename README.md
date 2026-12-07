# SeriPen

SeriPen is a lightweight Windows screen annotation tool for drawing over apps with a graphics tablet or mouse. It runs in the notification area and can reveal or hide the drawing overlay without taking focus from the active app.

## Run

Open `SeriPen.exe` on Windows 10 or 11 with .NET Framework 4.8 or later. Open **Settings** to change pen pressure, color, size, or shortcut options. The pen and highlighter remember their settings separately.

| Default shortcut | Action |
| --- | --- |
| Ctrl + Alt + P | Show or hide the drawing overlay |
| Ctrl + Alt + W | Open the quick wheel |
| Ctrl + Alt + 1 / 2 / 3 | Select pen / highlighter / eraser |
| Ctrl + Z | Undo ink while the drawing overlay is active |

Hold the wheel shortcut and point toward a color segment, then release to pick it. Use the three circular tool buttons to switch tools. To resize, touch the center and drag up or down while holding the shortcut. The color ring dims during resizing and the center previews the new width.

Closing the launcher leaves SeriPen in the notification area. Use **Exit** from the tray menu to quit.

## Build

Run from the project folder using Windows PowerShell.

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\build.ps1
```

The script uses the .NET Framework compiler and Windows desktop libraries to produce `SeriPen.exe`. The GitHub Actions workflow builds the same executable and makes it available as the **SeriPen-Windows** artifact. For a GitHub Release, attach the executable as a release asset.

## Local data

SeriPen works offline. It has no account, API key, or telemetry. Ink stays in memory for the current session. Tool and shortcut settings are stored locally in `%LOCALAPPDATA%\SeriPen\settings.txt`.
