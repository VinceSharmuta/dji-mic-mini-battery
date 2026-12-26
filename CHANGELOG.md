# Changelog

## 1.1.0 — Critical battery notifications

- Windows now warns you when a transmitter reaches **Critical low** (approximately 5%). The alert identifies TX 1 or TX 2. If both reach the threshold together, you get one notification.
- Click the **bell** next to the information button to mute or enable alerts. Notifications are on by default, and your choice is saved across restarts.
- Right-click the tray icon and choose **Test battery notification** to preview an alert. Click a notification to open the monitor.
- Charging transmitters and missing readings do not trigger warnings. Repeated readings at the same critical level do not generate more alerts.
- The receiver status area now fits beside the bell, with a shorter USB access error message.

## 1.0.0 — Initial release

- Compact English-language Windows notification-area battery monitor for up to two transmitters.
- Seven reported battery steps with honest approximate percentages and five status categories; separate unknown and disconnected states.
- Numeric tray icon displaying the lowest available transmitter estimate, individual status/charging indicators, and full two-transmitter hover details.
- Left-click and double-click reveal, keyboard-accessible information button, About with maintainer and private GitHub repository link, and single-instance reveal.
- Pin/unpin to the visible bottom-right working-area edge on either monitor, always-on-top preference and nonactivating title hover hint.
- Automatic reconnection and stale-data handling, CRC verification and safer icon/resource disposal.
- Native-size pixel-aligned battery icons, static multi-resolution application icon, no extra runtime dependencies.
- Documentation for targeted Microsoft WinUSB setup, source build, regression tests, release checksums and third-party MIT credit.

This first packaged release includes the functionality of the preceding internal development builds. The 1.0 numbering is intentional.