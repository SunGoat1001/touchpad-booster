# Touchpad Booster

Makes your touchpad cursor faster than the Windows 11 maximum speed.

`dist\TouchpadBooster.exe` is one portable file (~135 KB). It needs no install, no admin rights and no extra runtime, because it uses the .NET Framework 4.8 that ships with Windows 11.

## Use

1. Run `TouchpadBooster.exe`.
2. Drag **Speed boost** to set how much faster than the Windows maximum the cursor moves (1.0× to 8.0×). Changes apply at once.
3. **Slow-movement precision** keeps small, slow movements close to normal speed so you can still hit small targets, while fast swipes get the full boost. Set it to *Off* for the same boost at every speed.
4. **Touchpad only** (the default) leaves a USB or Bluetooth mouse at normal speed. **All pointing devices** boosts the mouse too.
5. Close the window to keep it running in the tray. **Ctrl+Alt+B** turns the boost on or off from anywhere. Right-click the tray icon for quick presets.
6. Tick **Start with Windows** to have it start silently in the tray when you sign in.

Settings are saved in `%APPDATA%\TouchpadBooster\settings.ini`.

## How it works

- Windows applies its own touchpad speed and acceleration first, already at the maximum.
- A low-level mouse hook then takes each finished cursor move, multiplies it by the boost and places the cursor itself.
- Fractions of a pixel carry over to the next move. Small movements are never lost and the cursor does not jitter.
- Speed is lightly smoothed, and the precision curve is a smooth ramp, so the output speed always rises with the input speed. There are no sudden jumps.
- To tell the touchpad from a mouse, the app listens to the Precision Touchpad's raw HID reports. Moves made while a finger is on the touchpad are boosted; the rest are left alone.
- Pen and touchscreen input, input sent by other programs (for example remote desktop) and large jumps are never scaled.
- All work is in physical pixels, so mixed display scaling across monitors works correctly.
- A watchdog puts the hook back if Windows ever drops it, for example under heavy load.
- Games that read raw mouse input are not affected.

## Limits

- **Touchpad only** needs a Windows Precision Touchpad. The app tells you if none is found; in that case use **All pointing devices**.
- Windows may not let a normal program move the cursor while an app running as administrator (such as Task Manager) is focused. If the boost pauses there, run Touchpad Booster as administrator.

## Build from source

```powershell
powershell -ExecutionPolicy Bypass -File build.ps1
```

Source is in `src\`. The build draws the icon from `tools\MakeIcon.cs`.
