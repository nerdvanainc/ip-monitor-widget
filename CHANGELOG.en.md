# Changelog

English (this page) · 한국어: [CHANGELOG.md](CHANGELOG.md)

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
