# ZTE U30 Pro for Windows

A small Windows app for the ZTE U30 Pro mobile router (MU5358). It shows signal and network in the notification area and changes the router's settings without opening its web page.

![Home page](assets/screenshot.png)

- One file, about 230 KB. Uses the .NET Framework that is already part of Windows 10 and 11.
- Covers connection, Wi-Fi, devices, messages, SIM, data limit, power, local network, updates and radio settings.
- Light and dark, following Windows.
- Can appear when the PC joins the router's hotspot and disappear when it leaves (App settings).

Not made or endorsed by ZTE. Written for firmware `U30Pro_GEN_EEAV1.0.0B10`; other versions may differ. Changes to settings have so far been tested against a simulated router only.

## Build and run

```powershell
.\build.ps1
.\ZteRouter.exe
```

Nothing has to be installed. The app asks for the router's admin password once.

## Your password

The password is saved only if you allow it, in `%APPDATA%\ZteRouterClient`, encrypted for your Windows account. With a saved password the app stays logged in, so it can show each device's data use. The router allows one login at a time: to use its web page, right-click the icon and choose Exit first. The app talks only to the router. The router itself uses plain HTTP, so other parts of the traffic are not encrypted; the app encrypts passwords, PINs and messages the same way the router's own page does.

## Tests

```powershell
.\tests\run.ps1
```

Runs the client and the real window against a pretend router (`tests/mock_router.py`). Needs Python with the `cryptography` package. Pictures of every page are saved in `tests\out`.

## Code

| File | Contents |
| --- | --- |
| `src/RouterApi.cs` | The router's web API: login, encryption, all settings |
| `src/App.cs` | Start-up, saved settings, window, status polling, dialogs |
| `src/Pages.cs`, `src/PagesMore.cs` | The pages |
| `src/Ui.cs`, `src/Theme.xaml` | Colours, controls and styles |
| `src/Usage.cs` | The last hour of data use and signal, and their graphs |
| `src/Tray.cs` | Notification-area icon |

The code is C# 5, because that is what the compiler included in Windows understands.

## License

[MIT](LICENSE)
