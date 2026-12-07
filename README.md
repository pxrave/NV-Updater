# NV Updater (modernized fork)

NV Updater is a free tool designed to simplify the process of updating Nvidia GeForce graphics card drivers. 

## Advantages

* **No NVIDIA Account Required:** Unlike the official method through GeForce Experience, NV Updater doesn't need an NVIDIA account.
* **No GeForce Experience Installation:** GeForce Experience is often considered bloated. NV Updater doesn't install this additional software.
* **Component Control:** NV Updater allows you to remove unwanted components like telemetry or GeForce Experience during the driver installation.

## How it Works

1. **Driver Detection:** NV Updater automatically detects your graphics card and installed operating system.
2. **Driver Selection:** It displays available driver versions, including:
    * Studio Drivers (for optimal stability) 
    * Game Ready Drivers (for the latest games)
3. **Installation:** The selected driver is downloaded and installed. You can remove unwanted components during this process.

## What changed in this version (0.7.0.0)

* **Studio-only mode works:** tick *Studio driver* in the options and the app only ever offers Studio drivers. It no longer
  needs the DCH box to be unticked (that combination sent an invalid request to NVIDIA and ended the app). If NVIDIA returns
  no Studio driver, you get a notification - a Game Ready driver is never offered as a replacement.
* **New driver lookup:** uses NVIDIA's JSON driver service instead of scraping two web pages (less breakage, fewer requests).
* **Studio or Game Ready via a dropdown;** the old DCH switch is gone (current drivers are DCH only).
* **New "Package Options" page:** every removable installer component with description, dependencies, presets and
  automatic dependency handling. See [docs/SETUP-PAKETOPTIONEN.md](docs/SETUP-PAKETOPTIONEN.md) (German).
* **Auto-update:** checks the latest GitHub release, downloads the ZIP, replaces the files and restarts the program.
  See [docs/AUTO-UPDATE.md](docs/AUTO-UPDATE.md) (German).
* **No more hard exits:** errors are shown as notifications and written to the error log, the tray app keeps running.
* **More accurate graphics card detection** (e.g. `RTX 4070` is no longer matched to `RTX 4070 Ti SUPER`) and numeric
  driver version comparison.
* **Ported to .NET 8** (`net8.0-windows`), SDK-style project, no `packages.config`, no Newtonsoft.Json.
* The online self-update (`sw.wsc.update`, a library that was never part of this repository) was removed.

## Build

Requires Windows and the [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0).

```
dotnet build nv_updater\nv_updater.vbproj -c Release
dotnet publish nv_updater\nv_updater.vbproj -c Release -r win-x64 --self-contained false
dotnet run --project tests\CoreTests
```

## Important Notes

* **.NET 8 Desktop Runtime required** (or publish with `--self-contained true`).
* **Manual Installation:** NV Updater offers the option to manually install the downloaded driver if the automatic installation fails.
* **Backup:** It's recommended to create a backup of your current driver before updating.

## Alternatives

* **NVIDIA App:** The official method from NVIDIA, but it requires an NVIDIA account and installs GeForce Experience.
* **Manual Driver Update:** You can also download the driver directly from the NVIDIA website and install it manually. This requires more technical knowledge.
* **TinyNvidiaUpdateChecker:** Sweet tool from ElPumpo (https://github.com/ElPumpo/TinyNvidiaUpdateChecker)
* **NVCleanstall:** Updater and slimmer (https://www.techpowerup.com/download/techpowerup-nvcleanstall)

## Conclusion

NV Updater is a convenient alternative for users who want to update their Nvidia drivers without an NVIDIA account or GeForce Experience. It offers more control over the installation process and removes unwanted components.

## Disclaimer

Please note that driver updates can sometimes lead to problems. Always create a backup before updating drivers, and use NV Updater at your own risk.

