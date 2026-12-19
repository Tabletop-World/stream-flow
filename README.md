# Stream Flow

Stream Flow is a Windows desktop companion and a landscape Expo Android control deck. The WPF app runs the HTTP and WebSocket server in the same process as its tray icon. The mobile app remains in `app/`.

## Windows companion

Install the .NET 8 SDK, then run from the repository root.

```powershell
dotnet run --project desktop/StreamFlow.csproj
```

To publish a framework-dependent Windows x64 build, run

```powershell
dotnet publish desktop/StreamFlow.csproj -c Release -r win-x64 --self-contained false
```

Run `StreamFlow.exe` from the publish directory. The machine needs the .NET 8 Windows Desktop and ASP.NET Core runtimes. Keep `config.json` beside the published application in a writable directory. During development, the app reads and saves `desktop/config.json` from the repository.

Closing or minimizing the window hides it in the tray. Double-click the tray icon to reopen it, or use its menu to exit.

## Configure the deck

- **Buttons** adds, edits, deletes and reorders actions. Drop an executable or Windows shortcut onto the window to prefill a launch action.
- **Macros** builds sequences from existing buttons and delay steps in milliseconds. References follow button IDs.
- **Audio** lists active Windows playback and recording devices. Select playback devices for the cycle action and save the selection. With no selection, cycling uses all active playback devices. Device-specific actions can use the configured list.
- **Connection** shows the PC address, client count, beacon status and QR code. Copy the address or QR image from this tab.

Choose **Save changes** to write the configuration and send it to connected phones immediately. Button actions support volume, sound and microphone mute, audio cycling, a selected playback device, application or URI launching, and macros. Steam game URIs use Steam's launcher when available.

The initial Gaming macro cycles the active playback device. Select your preferred devices in Audio and edit the macro to use a specific device if needed.

## Connection

The desktop listens on TCP port `3001` on all interfaces and sends a UDP discovery beacon to port `3002` every two seconds. These are the TCP and UDP ports used for Windows firewall access on the local network. The Connection tab displays the address to use on the phone.

In mobile **Connection settings**, choose **Wi-Fi Auto** to discover PCs, **Wi-Fi Manual** to enter an address such as `192.168.1.10:3001`, or **USB** for the local USB connection. Wi-Fi Auto requires the Android development build. When multiple PCs are discovered, select one in Connection settings. Scanning the desktop QR code opens a local page with the address. An installed Stream Flow Android build can open the address through the page's **Open Stream Flow** link. Otherwise copy the address into Wi-Fi Manual.

For USB, connect an Android device with USB debugging enabled and make `adb` available on PATH. Use **Set up USB with adb** in Connection, or run

```powershell
adb reverse tcp:3001 tcp:3001
```

Then choose **USB** in the phone's Connection settings. The address is `127.0.0.1:3001`. The desktop button uses the default connected adb device.

## Mobile development

Install the JavaScript dependencies from the repository root.

```powershell
npm install
npm run app
```

Use an Expo Go version compatible with SDK 52 for manual and USB connections. Expo Go does not contain this project's native UDP listener or register its custom `streamflow` scheme. For Android automatic discovery and the QR page's app link, build the local native module into an Android development build. Install the Android SDK and a compatible JDK, then run from `app/`

```powershell
npx expo run:android
```

The build includes the local module under `app/modules/stream-flow-discovery`. Rebuild after native module changes. Discovery requires the phone to receive the PC's UDP broadcasts on the same local network. Manual entry remains available if discovery is unavailable.

## Monitoring

CPU and RAM readings come from Windows system APIs. GPU utilization uses persistent Windows GPU engine performance counters, with WMI and AMD ADL Overdrive 6/5 fallbacks. The busiest engine or AMD adapter is displayed. GPU temperature first uses AMD ADL Overdrive 6/5 when available, then Libre Hardware Monitor or Open Hardware Monitor WMI sensors if the corresponding monitor is running. Unavailable readings display N/A.

## API

The desktop provides `GET /api/config`, `POST /api/actions/{id}` and `WS /ws`. WebSocket messages have `type` and `data` fields. The types are `audio`, `metrics` and `config`. Configuration is sent on connection and after each save. Metrics and audio state are sampled approximately every two seconds.

## Checks

Run the service checks on Windows with

```powershell
dotnet run --project tests/StreamFlow.Tests
```

Add `-- --integration` to also start the embedded server and verify live configuration and metrics over WebSocket. Port 3001 must be available.
