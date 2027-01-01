# FlashLAN

**Instant PC-to-PC LAN & Offline File Transfer. Zero Setup.**

[![Download](https://img.shields.io/badge/Download-Windows_x64-C9794A?style=for-the-badge&logo=windows)](https://github.com/abdulrahmannet/FlashLAN/releases/latest/download/FlashLAN.exe)
[![Arabic](https://img.shields.io/badge/Language-Arabic-5A3E2B?style=for-the-badge)](README.ar.md)

FlashLAN connects two or more Windows PCs with an Ethernet cable or a local network and sends files between them. No internet or router is needed.

## Features
- **Instant direct connection:** assigns local addresses (192.168.50.x) automatically.
- **File and folder transfer:** drag and drop, with accept/reject, progress and speed.
- **Device discovery:** lists other PCs running FlashLAN, with live ping.
- **Leaves Wi-Fi alone:** only the Ethernet adapter is changed.
- **One-click return to DHCP** when you are done.
- **Arabic and English** interface, light and dark themes.
- **FlightGear multiplayer:** two players directly, or more through a built-in relay.

## Requirements
Windows 10 or 11 (64-bit) and administrator rights.

## Quick start
1. Connect the two PCs with an Ethernet cable.
2. Run FlashLAN on both.
3. Press **Instant PC-to-PC Connect** on both.
4. Drag a file or folder into the app and accept it on the other PC.
5. Press **Internet / DHCP Mode** when done.

Received files are saved in `Documents\FlashLAN Received`.

## Good to know
- Transfers are **not encrypted**. Use only networks you trust.
- The app is not code-signed, so Windows SmartScreen may show a warning.
- Ports used: TCP 47756 (files), UDP 47755 (discovery), UDP 5000 (FlightGear).

## Build from source
```
dotnet test tests
dotnet publish src -c Release -r win-x64 --self-contained -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o out
```
