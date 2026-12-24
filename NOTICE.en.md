# IP Monitor Widget Notice

English (this page) · 한국어: [NOTICE.md](NOTICE.md)

Made and maintained by: © 2026 Nerdvana Inc., https://nerdvana.co.kr

The license text is in [LICENSE](LICENSE) (MIT).

## No warranty

This software is provided as is, without warranty of any kind. The copyright holder is not liable for damages arising from its use. See [LICENSE](LICENSE) for the exact terms.

## Network scanning and your responsibility

This program continuously sends requests to every address in the subnets of the selected adapters. On Windows it sends ARP requests. On Linux and macOS it sends one-byte UDP packets (port 9), which make the operating system send ARP requests. It also sends these requests to the devices it finds:

- Name lookup: mDNS (UDP 5353) and NetBIOS (UDP 137) to the device, and DNS (UDP 53) to gateways and DNS servers with private addresses.
- Service check: it connects to TCP ports 22, 23 and 80, plus any ports you add in the settings, and disconnects right away. It sends no data and does not try to log in. You can turn this off in the settings. A device that accepts only one connection may refuse another at the moment of the check.

Pings are sent only while you have a PING window running. SSH and Telnet connections are made by programs on your computer, and only when you click them.

Security systems on some networks may flag this as scanning. Use the program only on networks you manage or have permission to scan. That judgment and responsibility are yours.

## Data

- Aliases, SSH user names, device records (MAC, IP, hostname, times) and settings are stored only in `data.json`, and the connection history (time, MAC, IP) only in `history.csv`, in the folder below. Passwords are not stored. A downloaded vendor list and the error log `crash.log` are kept in the same folder.
  - Windows: `%APPDATA%\IpMonitorWidget`
  - Linux: `~/.config/IpMonitorWidget`
  - macOS: `~/Library/Application Support/IpMonitorWidget`
- These files describe the devices on your network. Keep that in mind before attaching them to an issue or sending them to anyone.
- Turning on auto-start registers the program for your user account only: `HKCU\Software\Microsoft\Windows\CurrentVersion\Run` on Windows, `~/.config/autostart` on Linux, `~/Library/LaunchAgents` on macOS. Turn it off in the settings before deleting the program.
- There is no telemetry, automatic update check or error reporting. The internet is used only when you click [Update] for the vendor list, which downloads three files from `standards-oui.ieee.org`. As with any web request, IEEE's server receives your public IP address, along with the program's name and version.

## Unsigned executables

The Windows executable is not code-signed and the macOS app is not notarized, so you may see a warning on first launch. Compare your download with `SHA256SUMS.txt` in the release to check it.

## Vendor names and trademarks

Vendor names come from the MAC address registries published by IEEE and are shown only to describe devices. This software is not affiliated with, sponsored by or endorsed by IEEE or any company shown. All names and trademarks belong to their owners.

## Third-party components

Components included in the packages and their licenses are listed in [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md).
