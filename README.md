# Stream Flow

A Windows desktop control deck with a landscape Android client. The server owns the buttons, ordering, categories and actions in `server/config.json`. Restart the server after editing that file. The client reloads it when it reconnects.

## Run locally

Install Node.js 20 LTS and npm on the PC. From the repository root run

```powershell
npm install
npm run server
```

In another terminal run

```powershell
npm run app
```

Use an Android Expo Go version compatible with SDK 52. Scan the development QR code to open the app. Keep the phone and PC on the same local network. In the app settings enter the PC address and port, for example `192.168.1.10:3001`.

On Windows, run `ipconfig` and find the IPv4 address under the active Wi-Fi or Ethernet adapter. Use that address in the phone settings. The server listens on port 3001 on all interfaces. You can change the port with `$env:PORT = "3002"` before starting the server.

## Windows audio and apps

1. If using NirCmd, obtain `nircmd.exe` from its publisher and place it in `server/` or in a directory on PATH. The server uses it for volume, sound mute and output switching when available. PowerShell provides the audio fallback. A native audio helper is used when script execution is unavailable and for microphone state and control.
2. The server builds the helper using the Windows .NET Framework C# compiler on first use. After starting the server, run the following in PowerShell to list playback device names.

   ```powershell
   $helper = Get-ChildItem .\server\AudioControl-*.exe | Sort-Object LastWriteTime -Descending | Select-Object -First 1
   & $helper.FullName devices
   ```

   Set `audioDevices` in `server/config.json` to two names from that list. The audio button cycles through them.
3. Ensure Steam and Discord are installed and their URI handlers are registered. Install VS Code with its `code` command available on PATH. The Coding macro also launches Windows Terminal through `wt`. Adjust launch commands in the config for your installation.

The server reads the default microphone and playback mute states from Windows and checks them every two seconds.

## Monitoring

RAM uses binary units (bytes divided by 1,073,741,824), matching the usual Windows display of 16 GB. GPU load comes from Windows GPU engine performance counters. The busiest engine is displayed.

For supported AMD GPUs, the server first reads temperature from the installed AMD display driver through ADL. It also supports sensors from [Libre Hardware Monitor](https://github.com/LibreHardwareMonitor/LibreHardwareMonitor) or Open Hardware Monitor while the monitor is running. Unavailable readings display N/A.

## Buttons and macros

Buttons appear in array order. Each button has an `id`, `label`, Material Community icon name, `color`, optional `category` and `action`. Supported actions include `volume`, `toggle`, `audioCycle`, `audioSet`, `launch` and `macro`. Macro steps run in order and can reference a button by ID using `{"ref":"steam"}` or contain an action directly. Changes require no client code edits.

## Connection notes

The server currently has no token or PIN authentication. It exposes configured actions to clients that can reach it. Windows firewall configuration and authentication setup are not included. Action attempts are logged in the server console.
