# Pocketbars

An unofficial Windows app for the ZTE U30 Pro mobile router (MU5358). It shows signal and network in the notification area and changes the router's settings without opening its web page.

![Home page](assets/screenshot.png)

- One file, about 300 KB. Uses the .NET Framework that is already part of Windows 10 and 11.
- Covers connection, Wi-Fi, devices, messages, SIM, data limit, power, local network, updates and radio settings.
- Light and dark, following Windows.
- Graphs of data use and signal for the last hour, day, week and month.
- Click the icon for a small panel; double-click it for the window.
- Warns about a low battery, a lost connection, new devices, and data that will not last the month.
- Helps find the best spot for the router with a live signal reading.
- Can appear when the PC joins the router's hotspot and disappear when it leaves (App settings).

Not made, endorsed or supported by ZTE. ZTE is a trademark of its owner, named here only to say which router the app works with. Written for firmware `U30Pro_GEN_EEAV1.0.0B10`; other versions may differ. Changes to settings have so far been tested against a simulated router only.

## Download

Get `Pocketbars.exe` from [Releases](https://github.com/simopaso/pocketbars/releases/latest), put it in a folder of your choice and start it. The file is not signed, so Windows may warn about an unknown publisher the first time: choose More info, then Run anyway. To check the file, compare its SHA-256 with the one on the release page:

```powershell
Get-FileHash .\Pocketbars.exe
```

To update, choose Exit from the icon and replace the file. Up to version 1.1.0 the app was called ZTE Router; Pocketbars takes over its settings and history the first time it starts, and `ZteRouter.exe` can then be deleted.

## Build and run

```powershell
.\build.ps1
.\Pocketbars.exe
```

Nothing has to be installed. The app asks for the router's admin password once.

## Your password

The password is saved only if you allow it, in `%APPDATA%\Pocketbars`, encrypted for your Windows account. The app talks to the router, and once a day asks GitHub whether there is a newer version. That can be turned off in App settings. The router itself uses plain HTTP, so other parts of the traffic are not encrypted; the app encrypts passwords, PINs and messages the same way the router's own page does.

## What is stored

`%APPDATA%\Pocketbars` holds two small text files: your settings, and the history behind the graphs. The history covers two months and stays below 1 MB, with a hard limit of 25 MB. It is kept in memory and written about twice an hour, when a new device joins, and on exit, so it causes next to no wear on an SSD. It includes the MAC addresses of devices that have joined the router, and never leaves your PC. There are no log files.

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
| `src/Usage.cs` | Data use and signal over time, and their graphs |
| `src/Store.cs` | Saves the history and groups it into days and weeks |
| `src/Warnings.cs`, `src/Updates.cs` | Notifications, and the check for a newer version |
| `src/Panel.cs`, `src/Spot.cs` | The panel from the icon, and the search for the best spot |
| `src/Tray.cs` | Notification-area icon |

The code is C# 5, because that is what the compiler included in Windows understands.

## License

[MIT](LICENSE)
