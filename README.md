# MicBlinker

Windows .NET app that monitors microphone activity and blinks a blink(1) mk3 while input is active.

> **What is blink(1) mk3?**
> The blink(1) mk3 is a tiny USB RGB status light (with a built-in button) that software can control for visual notifications.
> Product page: https://blink1.thingm.com/

## Features
- Microphone activity detection via Windows Core Audio (`NAudio`).
- Direct blink(1) HID control (`HidSharp`, VID/PID `0x27B8:0x01ED`) via blink(1) mk3: https://blink1.thingm.com/.
- Tray mode with:
  - pause/resume monitoring
  - live threshold slider
  - reset-to-default threshold
- Windows Service mode (`--service`) for background/headless operation.

## Build
```powershell
cd .\MicBlinker
dotnet build
```

## Tray Mode (interactive)
```powershell
cd .\MicBlinker
dotnet run
```

This starts the tray icon app. Right-click the icon to pause/resume and adjust threshold.
You can also use `Microphone` in that menu to choose a specific input device, or switch back to `Auto (use default)`.

## Service Mode
Run manually in service mode:
```powershell
cd .\MicBlinker
dotnet run -- --service
```

Publish for install:
```powershell
cd .\MicBlinker
dotnet publish -c Release -r win-x64 --self-contained false
```

Install service (Admin PowerShell):
```powershell
$exe = "C:\projects\mic-blinker\MicBlinker\bin\Release\net8.0-windows\win-x64\publish\MicBlinker.exe"
sc.exe create MicBlinker binPath= "\"$exe\" --service" start= auto
sc.exe start MicBlinker
```

Stop/remove service:
```powershell
sc.exe stop MicBlinker
sc.exe delete MicBlinker
```

## Config
Edit `MicBlinker\appsettings.json`:

```json
{
  "MicBlinker": {
    "PollIntervalMs": 120,
    "BlinkIntervalMs": 320,
    "ActivePeakThreshold": 0.03,
    "RequireActiveSession": true,
    "UseCommunicationsRole": false,
    "Red": 255,
    "Green": 0,
    "Blue": 0
  }
}
```

Notes:
- Increase `ActivePeakThreshold` if it triggers too easily.
- Set `RequireActiveSession` to `false` if your audio driver does not expose capture sessions.
- Set `UseCommunicationsRole` to `true` to track communications-default mic.
- Tray slider sets a runtime override; `Use Default` returns to `appsettings.json` value.
- Do not run tray mode and service mode at the same time on the same machine.
