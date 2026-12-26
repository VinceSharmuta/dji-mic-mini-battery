# DJI Mic Mini Battery

An unofficial, lightweight Windows notification-area utility for viewing the reported battery state of up to two DJI Mic Mini transmitters connected to a USB receiver.

A lightweight English-language alternative to Chinese-language DJI Mic Mini battery monitoring tools, featuring live USB battery data and a compact Windows system tray interface.

Compatible with DJI Mic Mini 1 & 2 (separate hardware testing of both models is still pending).

Only one matching USB receiver has been hardware-tested so far; compatibility with both models and all firmware versions has not been independently confirmed.

![Tray battery indicator examples](docs/tray-preview.png)

![Example transmitter panel (synthetic data)](docs/panel-preview.png)

## Quick start

1. Use Windows 10 or 11 (x64) with .NET Framework 4.8 or later 4.x installed. Windows 10 x64 was used for development and hardware verification; Windows 11 is an intended target, not separately hardware-tested.
2. Connect the receiver directly to the PC by USB and switch the transmitters on.
3. Verify that only the receiver's vendor-specific interface, `USB\VID_2CA3&PID_4011&MI_06`, uses Microsoft's built-in WinUSB. See [Driver setup](#driver-setup) below if the app reports a WinUSB or missing-interface error.
4. Extract the release ZIP and launch `DJI_Mic_Mini_Battery_v1.1.0.exe`. Keep `THIRD_PARTY_NOTICES.txt` with distributed copies.

Normal use does not require the official DJI application, Python, a separate service, a network connection or a bundled third-party driver. The monitor is read-only with respect to the receiver's settings. The executable is unsigned; verify its SHA-256 against the release checksum and use your organization's usual software-security policy. Do not disable Defender, SmartScreen, Secure Boot or driver-signature enforcement.

## Critical battery notifications

The bell next to the information button turns Windows notifications on or off. A crossed-out bell means alerts are muted. The app remembers this setting in the current Windows profile.

With alerts enabled, right-click the tray icon and select **Test battery notification**. A real warning shows the transmitter and its estimated charge, for example **TX 1 — Critical low (≈5%)**. Click the notification to open the panel. If no banner appears, check Windows notification settings and Focus Assist.

The monitor tracks each transmitter separately. It skips charging and unknown readings. A higher battery reading resets the warning for that transmitter. Starting the app or turning alerts back on while a microphone is critically low can trigger a new warning.

## Using the monitor

- Left-click or double-click the tray icon to restore the window; closing or minimizing hides it into the tray.
- The middle title-bar button pins the compact panel to the current monitor's bottom-right working-area edge. Press it again to unpin. The tray menu also offers pin/unpin, always-on-top, Open and Exit.
- A small information button in the upper-right corner of the receiver status row opens About. Its GitHub link is opened only when clicked, and repository access depends on its visibility and your permissions.
- A known TX's percentage is a coarse estimate from the device's seven-level gauge. The tray displays the lowest available transmitter estimate, or `?` if neither is known. Hover the tray icon for both TX statuses.
- RX connection indicates receiving status messages; the app does not claim to measure the receiver's battery.

| Raw gauge | Approximate displayed level | Label | Bars |
| --- | ---: | --- | ---: |
| 1 | 100% | Full | 7 |
| 2 | 85% | High | 6 |
| 3 | 70% | High | 5 |
| 4 | 55% | Medium | 4 |
| 5 | 40% | Medium | 3 |
| 6 | 20% | Low | 2 |
| 7 | 5% | Critical low | 1 |
| 0 | Unknown | Charge unknown | 0 |

The percentages are not battery-cell measurements. A missing, unsupported or stale reading is never asserted to be 0%. The program understands the v2 status-push frame format; other firmware and product IDs are not necessarily compatible. It was tested against one actual owner receiver with matching USB identifiers and transmitters; compatibility with every DJI Mic Mini / Mic Mini 2 kit, firmware or Windows 11 installation has not been established. It is not a firmware updater or microphone control application.

## Driver setup

**Do not install or replace a driver if the app already works.** The USB composite device has separate functions. Only the exact `MI_06` vendor interface may be changed for monitoring. Do not select the whole composite device, the USB audio interface, HID, or any device whose hardware ID does not match exactly.

1. Close this monitor with Exit and close any other software actively claiming the receiver's vendor-control interface. Disconnect other matching receivers.
2. Open Device Manager. Find the receiver's specific interface (possibly under Other devices or Universal Serial Bus devices). Open **Properties → Details → Hardware Ids** and confirm an exact `USB\VID_2CA3&PID_4011&MI_06` match. IDs with an additional `\` instance suffix and hardware IDs with a revision of the same interface are normal. Other `MI_` values are out of scope.
3. If this specific device already has Microsoft WinUSB as its driver, leave the driver in place. Otherwise, as administrator select **Update driver → Browse my computer → Let me pick from a list of available drivers → Universal Serial Bus devices → WinUSB Device**. Where available, the built-in Microsoft INF is `%windir%\INF\winusb.inf`. Stop if the matching interface or signed Microsoft driver is not available; do not install an unsigned alternative or force a mismatched hardware driver.
4. The app searches for device interface GUID `{A5DCBF10-6530-11D2-901F-00C04FB951ED}`. If it reports `WinUSB path missing: MI_06` despite the correct binding, follow the [Microsoft WinUSB manual interface-registration guidance](https://learn.microsoft.com/en-us/windows-hardware/drivers/usbcon/winusb-installation#installing-winusb-by-specifying-the-system-provided-device-class), using this application's expected GUID on the exact MI_06 instance only. Preserve existing GUID values. This is an administrative, advanced, port-specific operation; do not change unrelated keys. Reconnect in the same USB port after registration.
5. Verify the microphone remains available as a normal Windows audio input and that the receiver reports data in the app. If there is a problem, exit the monitor and use Device Manager's Roll Back Driver option (if available) on the same MI_06 interface, or restore its previous driver. Do not remove the Windows WinUSB driver globally.

The tested setup uses Microsoft WinUSB (`winusb.inf`); the monitor opens bulk-IN endpoint `0x86` and performs no USB writes. No vendor driver, INF, certificate, driver-signing script, DLL or third-party executable is bundled. Driver installation is deliberately manual because installations vary and changing the wrong USB function could interrupt audio.

## Build and tests

From the extracted source package or repository root on Windows x64, run PowerShell:

```powershell
.\build.ps1
.\build.ps1 -Test
```

The build uses the in-box .NET Framework C# compiler, System.Windows.Forms, System.Drawing and Windows system libraries. It embeds `assets/BatteryLogo.ico` as both the executable icon and managed resource. No NuGet, Python or Internet download is needed. The executable and notices are produced in `bin/`.

The optional tests use synthetic, checksum-valid status frames and an isolated Windows desktop with the real WinForms controls. They exercise fragmented/corrupt/multi-TX decoding, all seven battery codes, unknown/disconnected states, text and icon bounds, tray input handling, docking, title hover, critical battery warnings, the mute control, and the About dialog. They do not open the real USB receiver, do not click the GitHub link and do not test physical Explorer tray clicks. A logged machine may have a different count of monitor-dependent assertions. The legacy compiler is not deterministic; rebuilding the same code can generate a different MVID and PE timestamp. The published SHA-256 identifies the exact distributed binary, not every local rebuild.

## Attribution and licensing

Maintainer: VinceSharmuta.

Repository: https://github.com/VinceSharmuta/dji-mic-mini-battery (access requires permission).

The device protocol decoder draws on [DJI Mic Mini Monitor](https://github.com/hogancv/dji-mic-mini-monitor) by Hogan, licensed under MIT. See [THIRD_PARTY_NOTICES.txt](THIRD_PARTY_NOTICES.txt) for the full copyright and license text. This repository does not include that project's Python source, installer, binary, or artwork.

DJI and DJI Mic Mini are trademarks of their respective owner. This is an independent utility and is not affiliated with or endorsed by DJI. No project-wide license is declared for this release. The upstream MIT notice continues to apply to the adapted portions.

## Troubleshooting

- `MI_06 missing`: ensure the USB data cable is connected and the exact interface is visible in Device Manager.
- `WinUSB required` or `WinUSB path missing`: review the targeted Microsoft WinUSB setup above.
- `USB busy or access denied`: exit other utilities using this same vendor interface and retry; do not change the audio-device driver or run the monitor as administrator by default.
- `No data`: switch on/readily connect transmitters; incompatible firmware or a lost stream can also be the cause. The app retries after stale data or disconnection.
