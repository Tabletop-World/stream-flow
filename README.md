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

- **My deck** shows the buttons as they appear on the phone. Click one to edit or delete it, drag to rearrange (or press Ctrl with the left or right arrow), and use **Add button** or drop an executable or Windows shortcut to add one.
- **Sound** lists playback and recording devices. **Use now** switches the PC to a device. The switches choose what the phone's switch-speakers button moves between, and stay on while a device is disconnected. With fewer than two of them available, it uses all active devices.
- **Phone** shows the QR code, pairing code and PC address, and sets up USB.

Choose **Save** to write the configuration and send it to connected phones immediately. Buttons can change the volume, mute sound or the microphone, switch playback devices, or open an app, file or link. Steam game URIs use Steam's launcher when available.

The app icon lives in `desktop/Assets` and `app/assets`. Rebuild the Android app after changing it.

## Connection

Phones must send the pairing code shown on the Phone page. Scanning the QR code fills it in, or type it into the phone's Connection settings once. The code is stored in `%LOCALAPPDATA%\StreamFlow\pairing-code.txt`. To unpair every phone, exit the app, delete that file and start the app again. Traffic is plain HTTP, so the code does not protect against someone capturing traffic on the same network.

The desktop listens on TCP port `3001` on all interfaces and sends a UDP discovery beacon to port `3002` every two seconds. These are the TCP and UDP ports used for Windows firewall access on the local network. The Phone page displays the address to use on the phone.

In mobile **Connection settings**, choose **Wi-Fi Auto** to discover PCs, **Wi-Fi Manual** to enter an address such as `192.168.1.10:3001`, or **USB** for the local USB connection. Wi-Fi Auto requires the Android development build. When multiple PCs are discovered, select one in Connection settings. Scanning the desktop QR code opens a local page with the address. An installed Stream Flow Android build can open the address through the page's **Open Stream Flow** link. Otherwise copy the address into Wi-Fi Manual.

For USB, connect an Android device with USB debugging enabled and make `adb` available on PATH. Use **Set up USB** on the Phone page, or run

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

Send the pairing code in the `X-Stream-Flow-Code` header. Requests without it get status 401, except the landing page and icons.

The desktop provides `GET /api/config`, `POST /api/actions/{id}` and `WS /ws`. WebSocket messages have `type` and `data` fields. The types are `audio`, `metrics` and `config`. Configuration is sent on connection and after each save. Metrics and audio state are sampled approximately every two seconds.

## Checks

Run the service checks on Windows with

```powershell
dotnet run --project tests/StreamFlow.Tests
```

Add `-- --integration` to also start the embedded server and verify live configuration and metrics over WebSocket. Port 3001 must be available.
