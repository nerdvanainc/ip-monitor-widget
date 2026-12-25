# IP Monitor Widget: find the IP of the board you just powered on

English (this page) · 한국어: [README.md](README.md)

Made and maintained by [Nerdvana Inc.](https://nerdvana.co.kr) · [Product page](https://nerdvana.co.kr/en/ip-monitor-widget/) · MIT License · [Notice](NOTICE.en.md)

When you develop boards that join the network over DHCP, you keep opening the router's admin page just to learn which address the board got. IP Monitor Widget scans your local network continuously and shows newly connected devices, with their IP and MAC addresses, at the top of a small window. Click an IP to copy it.

![IP Monitor Widget demo with made-up devices](docs/images/widget-demo.en.png)

*Shown in `--demo` mode. All devices and aliases are made up.*

## What it does

- **Newest devices first.** The list is sorted by connection time. Devices that connected within the last 5 minutes are marked NEW (adjustable, 1 to 120 minutes).
- **Aliases.** Name any device. The alias is stored against the MAC address, so it stays with the device when DHCP hands out a different IP.
- **PING test.** Each device gets its own window, sending once per second and showing response time, loss, and min/avg/max. You can test several devices at once.
- **Connection notifications** per device. When a chosen device connects or disconnects, a notice at the bottom right of the screen shows its IP address, hostname, MAC address and vendor, with a sound. Off by default; the sound can be turned off in the settings.
- **New device notifications**, when turned on, tell you about devices the widget has never seen. Filter them by vendor name or the start of the MAC address. Click the notice to copy the IP. Off by default.
- **IP conflicts.** If two devices answer on the same IP, both cards are marked and you get a notice.
- **Connection history** for each device, so you can see how often a board under test dropped out overnight.
- **Hostnames** are shown for devices that provide one.
- **SSH, Telnet and HTTP** labels appear when those ports are open. Click SSH or Telnet to connect in a terminal, or HTTP to open the device in your browser. You can add up to 8 more ports, such as Modbus (502) or MQTT (1883).
- **Vendor names** looked up from the MAC address. The list is built in, and you can update it from IEEE in the settings.
- **Search** by alias, IP, MAC, hostname, vendor or service. Aliases can be exported to and imported from CSV.
- Devices that stop responding move to a collapsed "Not connected" group.
- No administrator rights needed. The interface is available in English and Korean.

## Screenshots

All taken in `--demo` mode. The devices and addresses are made up.

<table>
<tr>
<td width="50%" valign="top"><b>Connection notices</b><br>Shown at the bottom right when a chosen device connects or disconnects. Click a connect notice to copy the IP.<br><img src="docs/images/notice.en.png" width="380" alt="Connect and disconnect notices for a motor controller with IP address, hostname, MAC address and vendor"></td>
<td width="50%" valign="top"><b>PING test</b><br>One ping per second, with response time, loss and min/avg/max.<br><img src="docs/images/ping.en.png" width="380" alt="PING window with packets sent, loss, a response time bar chart and a log"></td>
</tr>
<tr>
<td width="50%" valign="top"><b>Connection history</b><br>Shows when a device dropped out and how long it had been connected.<br><img src="docs/images/history.en.png" width="380" alt="History window with disconnect counts for 24 hours and 7 days and a list of connect and disconnect times"></td>
<td width="50%" valign="top"><b>Search</b><br>Find devices by alias, IP, MAC, hostname, vendor or service.<br><img src="docs/images/search.en.png" width="380" alt="List filtered by esp, showing two Espressif devices"></td>
</tr>
<tr>
<td width="50%" valign="top"><b>IP conflict</b><br>Both devices answering on the same IP are marked.<br><img src="docs/images/conflict.en.png" width="380" alt="Two cards sharing 192.0.2.44, each with an IP conflict label"></td>
<td width="50%" valign="top"><b>SSH</b><br>The user name is asked once and remembered per device.<br><img src="docs/images/ssh.en.png" width="380" alt="Dialog asking for the SSH user name"></td>
</tr>
</table>

<details>
<summary>Show the settings</summary>

<table>
<tr>
<td width="50%" valign="top"><b>Settings: notifications, services and connections</b><br><img src="docs/images/settings-notices.en.png" width="380" alt="Notification settings, extra TCP ports, and SSH and Telnet commands"></td>
<td width="50%" valign="top"><b>Settings: language, hotkey and scan range</b><br><img src="docs/images/settings-scan.en.png" width="380" alt="Highlight time, language, hotkey, thread count and scan range settings"></td>
</tr>
<tr>
<td width="50%" valign="top"><b>Settings: adapters and vendor list</b><br><img src="docs/images/settings-network.en.png" width="380" alt="Network adapters to scan and the vendor list update. Adapters that cannot be scanned are dimmed, with the reason"></td>
<td width="50%" valign="top"><b>Settings: alias export and import</b><br><img src="docs/images/settings-aliases.en.png" width="380" alt="Saved aliases, export and import buttons, and program information"></td>
</tr>
</table>

</details>

## Supported systems

| OS | Version | What has been tested |
|---|---|---|
| Windows (x64) | 10, 11 | Tested on a real network with Windows 11 |
| Linux (x64, arm64) | glibc 2.27 or later, X11 or XWayland | x64: runs on WSL2 (Ubuntu 22.04). arm64: tested on a real network with a Raspberry Pi CM5 (Debian 13, virtual display). Not tested on a regular desktop |
| macOS (Apple silicon, Intel) | 15 or later | Not tested on a real Mac. Reports are welcome as issues |

You don't need to install .NET. The global hotkey works on Windows only. On Linux, some desktops don't show the tray icon; if so, run the program again and the existing window comes to the front.

## Download and run

Get the file for your OS from the [Releases page](https://github.com/nerdvanainc/ip-monitor-widget/releases), extract it and run it. You can check the download against `SHA256SUMS.txt`.

- **Windows**: `IpMonitorWidget.exe`. It isn't code-signed, so SmartScreen may show a warning.
- **Linux**: `./IpMonitorWidget`
- **macOS**: `IP Monitor Widget.app`. It isn't notarized, so macOS blocks the first launch; allow it under System Settings > Privacy & Security. If macOS asks for local network access, allow it, or no devices can be found.

## How to use it

| To | Do this |
|---|---|
| Copy an IP | Click the IP on the card |
| Name a device | Click "add alias", type, then press Enter to save or Esc to cancel |
| Ping | Click PING on the card |
| Turn connection notifications on or off | Right-click the card. A bell marks devices with notifications on |
| Connect with SSH or Telnet | Click SSH or TELNET on the card. For SSH, the user name is asked once and remembered per device |
| See the connection history | Right-click the card |
| Find a device | Click the magnifier or press `Ctrl+F`; Esc closes the search |
| Copy the MAC or hostname, open in a browser, check name and services again, forget a device | Right-click the card |
| Hide and reopen the window | Hide it with ✕ and reopen it from the tray icon. On Windows, `Ctrl+Alt+Shift+I` also works |
| Set the scan range, adapters, thread count, ports to check, connection commands, new device notifications, vendor list, alias export and import | Open the settings (⚙) |

Run with `--demo` to try the interface with made-up devices and no network access.

## How quickly new devices appear

Many threads repeatedly send ARP requests to every address in the subnet. On Windows, one pass over 254 addresses (/24) took about 12.7 seconds with 64 threads and about 6.4 seconds with the default 128. A new device usually appears within one or two passes. If you need it faster, raise the thread count in the settings, up to 256.

Connected devices are also checked every 2 seconds. On Windows, a device that stops responding moves to "Not connected" within about 10 seconds. Devices with a random MAC address are usually phones that sleep, so unless you turn on notifications for them, they move only after three full passes in a row without a response (about 20 to 30 seconds). Sleeping devices often miss a few passes, so one that returns with the same IP within 2 minutes keeps its old place and is not marked NEW. If its IP has changed, it is marked NEW right away.

## Limitations

- **Same network only.** Devices behind a router, or on Wi-Fi with client isolation, can't be found.
- **Adapters** can be scanned only while they are connected and have an IP address. Other adapters are dimmed in the settings, with the reason. An address starting with 169.254 is a temporary one used when DHCP gives no address, so it is shown as "No IP address assigned".
- **Random MACs.** Phones and PCs that randomize their MAC address appear as new devices whenever it changes, and show "random MAC" instead of a vendor.
- **Vendor names** may refer to the maker of the network chip or module rather than the product.
- **Hostnames** appear only if the device answers over mDNS or NetBIOS, or the router's DNS knows the name. By default, ESP-IDF's mDNS doesn't answer lookups by address; enable `CONFIG_MDNS_RESPOND_REVERSE_QUERIES` in the firmware.
- **SSH, Telnet and HTTP labels** mean the default port (22, 23 or 80) accepts connections. The widget doesn't check whether you can log in, and can't find services on other ports. It checks four times in the first 3 minutes or so after a device connects, then every 30 minutes, so recent changes may show up late.
- **Disconnect notices** take about 10 seconds on Windows. If every other device on the same adapter is silent too, the problem may be your PC, so the widget waits about 20 to 30 seconds. It also waits up to about 30 seconds when several devices go silent at almost the same time, because the Wi-Fi may have paused briefly. Notices are therefore later if you power off several devices together. A board that reboots faster than that and keeps its IP is not reported. Devices that sleep, such as phones, may cause frequent notices.
- **SSH and Telnet** open programs already on your computer. Windows uses its built-in OpenSSH; Telnet needs the Telnet Client Windows feature or PuTTY. To use another program, enter a command such as `putty -ssh {user}@{ip}` in the settings. Passwords are never asked for or stored. If another board gets the same IP, SSH may refuse to connect because the host key changed.
- **IP conflicts** are found when answers from both devices arrive in turn. If only one device's answers ever arrive, the conflict can't be seen. Servers that combine two network cards may look like a conflict.
- **Connection history** is recorded only while the widget is running and is kept for 90 days. A reboot that finishes before the disconnect is detected is not recorded.
- **New device notifications** report every device at once when you move to another network, because none of them has been seen before.
- **Devices that block ping** can be in the list and still show 100% loss.
- **Subnets larger than /22**: only the /24 containing your own address is scanned. To look elsewhere, enter a scan range in the settings.
- **Scan range**: use `192.0.2.10-50`, `192.0.2.10-192.0.2.50`, `192.0.2.128/25` or `192.0.2.7`, and separate several with commas, up to 4096 addresses in total. Devices outside the range are hidden from the list and return when you clear it. ARP does not cross routers, so a range only works inside subnets your PC is directly connected to.
- **macOS and Linux** read the system's ARP table, so disconnections may be noticed late. macOS may take longer.
- The widget sends ARP requests continuously, which security systems on a company or institutional network may flag as scanning. Use it on networks you manage or have permission to scan.

## Privacy and network use

The device list, aliases, connection history and settings stay on your computer. There is no telemetry and no automatic update check. The internet is used only when you click [Update] for the vendor list in the settings; that downloads the full list from IEEE and never sends your devices' MAC or IP addresses. See [NOTICE.en.md](NOTICE.en.md) for where files are stored.

## Build from source

You need the .NET 10 SDK.

```bash
dotnet build IpMonitor.slnx -c Release
dotnet test IpMonitor.slnx -c Release
dotnet run --project src/IpMonitor.App -- --demo
bash packaging/make_release.sh 0.1.0 win-x64   # writes a package to dist/; use Git Bash on Windows
```

macOS packages can only be built on macOS. Use `tools/BuildVendors` to regenerate the built-in vendor list.

## License

The source code is under the MIT License ([LICENSE](LICENSE)). Third-party components included in the packages are listed in [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md), and changes in [CHANGELOG.en.md](CHANGELOG.en.md).

## Related

[COM Port Widget](https://github.com/nerdvanainc/com-port-widget): a Windows widget that finds the COM port of the device you just plugged in.
