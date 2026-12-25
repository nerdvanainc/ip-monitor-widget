# Changelog

English (this page) · 한국어: [CHANGELOG.md](CHANGELOG.md)

## 0.1.5 (2026-12-25)

- When several devices go silent at almost the same time, wait up to about 30 seconds before reporting them as disconnected. This reduces repeated disconnect and connect notices when the Wi-Fi pauses briefly.

## 0.1.4 (2026-12-25)

- Notification when a device connects for the first time (off by default, can be filtered by vendor or MAC). Clicking a connect notice copies the IP.
- Connect with SSH or Telnet from the card. The program can be changed in the settings.
- Devices answering on the same IP address are marked and reported.
- Connection history and disconnect counts for each device.
- Up to 8 more TCP ports to check.
- Search by alias, IP, MAC, hostname, vendor or service (Ctrl+F).
- Export and import of aliases and SSH user names as CSV.
- Fixed: starting the app a second time could fail to bring up the existing window (macOS, Linux).

## 0.1.3 (2026-12-25)

- The settings show the version, the maker and links to the company website, product page and GitHub.

## 0.1.2 (no packages, included in 0.1.3)

- The settings also list adapters that can't be scanned, dimmed and with the reason (not connected, no IP address assigned and so on).

## 0.1.1 (no packages, included in 0.1.3)

- Connection notices also show the hostname, MAC address and vendor.
- Connection notices play a sound. On by default, can be turned off in the settings.
- Connected devices are checked every 2 seconds, so disconnects show up sooner (about 10 seconds on Windows).

## 0.1.0 (2026-12-25)

First public version.

- Scans the local network continuously with many threads and lists devices by connection time, newest first, with IP and MAC addresses. Click an IP to copy it.
- Configurable scan range (CIDR, start-end, single IP, or several).
- Aliases tied to the MAC address, so they survive IP changes.
- Per-device notifications when it connects or disconnects (off by default).
- A PING window per device: response time, loss, min/avg/max.
- Hostnames (mDNS, NetBIOS, router DNS).
- Labels for open SSH, Telnet and HTTP ports.
- Vendor names from the MAC address, with a built-in list that can be updated from IEEE.
- Tray icon, auto-start, always on top, global hotkey (Windows), English and Korean interface, `--demo` mode.
- Self-contained packages for Windows, Linux and macOS. macOS has not been tested on a real machine.
