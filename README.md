# InputOS

Current version: **v1.2.4**.

- Website : https://somnyfr.github.io/InputOS/
- Discord : https://dsc.gg/input-os

## Organisation du projet

- `Views/Windows/` : fenêtres principales, testeur et personnalisation.
- `Views/Windows/ControllerSuggestion/` : parcours de configuration des manettes.
- `Models/` : données et profils.
- `Services/Controllers/` : détection, calibration, profils, diagnostics et personnalisation des manettes.
- `Services/Settings/` et `Services/Updates/` : paramètres, démarrage avec Windows et mises à jour.
- `Services/` : traductions et journal des événements.
- `Config/` : configuration du service de diagnostic.
- `Assets/` : icônes et images.
- `Themes/` : styles de l’interface, effet verre et transitions entre les pages.
- `Languages/` : traductions de l’interface.
- `Properties/` : informations d’assembly et imports communs.

Les points d’entrée `App.xaml` et `Program.cs` restent à la racine avec `InputOS.csproj`.
Le fichier `Config/diagnostic-settings.json` est copié à côté de l’exécutable sous le nom `diagnostic-settings.json`.

InputOS is a Windows application designed to detect, identify, and test PlayStation and Xbox controllers.

The project aims to provide a simple interface for checking controller inputs and, over time, centralize more controller configuration features.

---

## 🆕 New in v1.2.4

Updates now ask first.

- When a new version is found, InputOS asks whether to **download** it. Nothing is downloaded without your answer.
- Once downloaded, InputOS asks whether to **install** it now. Nothing is installed at startup or on exit without your click. Settings has matching **Download the update** and **Install and restart** buttons.
- As before, while an update is declined only the controller tester stays available (plus Settings, to install the update, and the polling rate reset). The choice is remembered when InputOS restarts.
- Small fixes can be published as **silent fixes**: they are downloaded in the background and installed the next time InputOS starts, without any prompt. This starts with the first update released after v1.2.4; a silent fix is only applied to a copy that is already on the latest version that asked.
- New **Debug mode** in Settings: logs the detected devices and USB plug events in the log, and adds a **Controller diagnostic report** you can read and copy yourself. Nothing is sent.
- The interface is in English by default on a fresh installation (change it in Settings).

---

## 🎛️ Controller customization

Hover a compatible controller card and click **Customize**. Settings are saved automatically, per controller model and connection.

| Page | What it does |
|---|---|
| **Controller readings** | Live tester laid out like a controller, analog L2/R2 gauges, measured polling rate and report interval |
| **Buttons** | Assign a key or shortcut, mouse click, wheel, key macro or program to each button |
| **Light bar** | Color palette and last five colors, brightness, solid, pulse, blink, rainbow, follow PC sound, microphone mute indicator; player LEDs and microphone LED modes |
| **Touchpad** | Use the touchpad as a mouse: pointer, tap to click, two-finger scroll |
| **Gyro** | Aim with the mouse by moving the controller, always or while holding L2, R2 or the touchpad |
| **Triggers** | DualSense adaptive triggers: resistance, weapon click or vibration, set separately for L2 and R2 |
| **Vibration** | Motor strength with a short test |
| **Advanced** | Custom controller name, measured rate, polling rate change (see below), reset |
| **Log** | Events and setting changes, one log file per launch |

**Axes** (dead zones and curves) is shown but not available yet.

### Where customization is available

- **DualSense over USB (`054C:0CE6`)**: all pages above.
- **Xbox controllers** (experimental, please report problems): Buttons, Vibration (including trigger motors), name, rate measurement and Log. Exactly one Xbox controller must be connected for button assignments; the Xbox button, Share button and paddles are not available.
- **DualShock 4, DualSense Edge and Bluetooth connections**: controller readings, name, rate measurement and Log only.

### What games see

Lights, LEDs, adaptive triggers, vibration and polling rate are applied to the controller itself; a game or Steam may override them. Button assignments, touchpad and gyro act on the **Windows keyboard and mouse**: games still receive the controller as well. InputOS does not create a virtual controller and installs no driver.

### Background use

- Effects, button assignments, touchpad and gyro keep working while InputOS is running in the system tray.
- Optional **Start with Windows, in the background** (off by default).
- Starting InputOS a second time shows the running window.
- Quitting InputOS returns adaptive triggers and animated lights to rest.

### Polling rate (optional, advanced)

InputOS can change the polling rate of a controller that is **already filtered by [HIDUSBF](https://github.com/LordOfMice/hidusbf)**, a third-party kernel driver that you install yourself. InputOS does not include or download it.

- DualSense over USB: up to 8000 Hz.
- Xbox Elite Series 2 over USB (experimental): up to 1000 Hz; it is not guaranteed that the Xbox driver honors the setting.
- A warning is shown first, administrator approval is requested, the original value is saved, and it is restored automatically if the controller stops responding.
- Create a Windows restore point first and keep a keyboard and mouse at hand.

**If the controller stops responding:**

1. Use **Reset polling rate** on the Advanced page, or **Reset all controller polling rates** in Settings (shown after a change).
2. If InputOS does not open, run:

```text
InputOS.exe --reset-frequence
```

3. As a last resort, open HIDUSBF's `SETUP.EXE` as administrator, untick **Filter On Device** for the controller, press **Restart**, then unplug and plug the controller back in. If it is still missing, delete the device in Device Manager and scan for hardware changes.

---

## 🎮 Current Compatibility

### PlayStation

- DualShock 4
- DualSense over USB and Bluetooth (054C:0CE6)
- DualSense Edge

### Xbox

- Xbox Elite Series 2 over Bluetooth (045E:0B22) and USB (045E:0B00)
- Xbox Series S/X over USB (045E:0B12). Guide and Share are not exposed by the integrated profile.

### Controllers Without an Official Profile

- Other controllers detected by Windows can be configured through the guided controller suggestion workflow.
- Xbox One / Series controller detection does not guarantee a validated profile for every model.
- A compatible local profile enables testing while official support is pending, over the connection it was configured with (USB, Bluetooth, or wireless).
- Hardware that is not a game controller (arcade stick, wheel, joystick, RC transmitter or drone controller) can be described with the free configuration mode.

The Nintendo Switch Pro controller is still under development and is not supported.

> The tester button layouts of DualShock 4, DualSense Edge and Xbox Elite Series 2 are derived from the verified DualSense and Xbox Series profiles and still need checking on real hardware.

> Compatibility and axis mapping may vary depending on the exact controller model and hardware revision.

---

## ✨ Features

- Integrated DualSense profile (`054C:0CE6`) for USB and Bluetooth, including microphone and touchpad button reading.
- Integrated Xbox Series S/X USB profile (`045E:0B12`), based on two matching controller diagnostics.
- Named inputs in the tester, with joystick axes, analog triggers, stick clicks, and D-Pad mappings supplied by the integrated profiles.
- Redesigned PlayStation and Xbox diagrams in the button configuration workflow: improved silhouettes, balanced control placement, and live button highlighting.
- Vector PlayStation symbols, an updated touchpad, and Xbox button colors and control icons.
- Dark, colorful interface with controller cards.
- DualShock 4 and Xbox controller illustrations on the home screen and in the controller cards.
- Controller names deduced from the VID/PID of integrated profiles, instead of the generic Windows name (for example "HID-compliant game controller" over Bluetooth).
- Interface language selection (French or English) in Settings; the new language is applied after restarting InputOS.
- Suggest Controller no longer requires a USB cable: Bluetooth and wireless connections are detected and stored in the profile.
- Free configuration mode for hardware that is not listed: move an input and InputOS shows which one changed, then name it, ignore it, or mark it as absent. No step is mandatory.
- Controller types: game controller, arcade stick, wheel, joystick or HOTAS, RC transmitter or drone controller, and other, each with its own vector illustration.
- Local profile format v2: controller type, real connection, any number of axes (including throttles without a center), axis names, inversion, and dead zone. Profiles saved with v1.2.0 and earlier remain readable.
- Diagnostic submission shows a preview of the exact data before sending, always shows the result, and explains why the service refused a profile.
- Input readers are chosen per controller model, with the standard Windows reading as a fallback.
- Drop-down menus and check boxes use the dark style of the application.

The Xbox Series S/X profile includes 16 mapped commands. **Xbox/Guide and Share are unavailable in the submitted diagnostics** and are listed as unavailable in the tester.

Controller profiles depend on the identifiers and input layout exposed by Windows. The Xbox Series profile currently covers the USB layout from the submitted diagnostics; other connections or hardware revisions may require a separate profile.

### Guided Controller Configuration

When a controller has no compatible profile, InputOS displays a warning and a **Suggest Controller** button.

The guided workflow includes:

- Controller model selection.
- Automatic detection of available buttons, axes, and switches.
- Visual joystick calibration: center, right, left, up, and down for each stick.
- Automatic button mapping without confirming every button, with duplicate assignments prevented.
- Trigger and stick-click mapping, including L3/R3.
- DualSense microphone button detection.
- A controller diagram adapted to the selected model and live feedback for mapped inputs.
- The Xbox/Guide button is not requested for Xbox controllers.

Configuration works over USB, Bluetooth, or wireless connections. Local profiles are stored per connection: a profile saved over USB is not applied over Bluetooth. Displayed values during configuration are approximate and will be refined when the official profile is validated by the developers.

### Local Profiles

Use **Save** to store your configured profile automatically in:

```text
Documents\InputOS\profils
```

InputOS loads compatible local profiles so you can use the controller tester while official support is pending. When a future update provides an official profile, that profile takes priority.

Canceling an unfinished configuration discards its temporary configuration data.

When an official profile applies to a controller, its temporary local profile is moved to an `archive` folder instead of being deleted.

### Diagnostic Submission

Use **Send Diagnostic** to submit the controller configuration directly from InputOS. No browser or manual GitHub issue creation is required.

The diagnostic service creates a public GitHub issue to help developers review the proposed profile. Diagnostics contain controller identifiers and input mappings; Windows device names and device paths are excluded.

Before sending, InputOS shows the exact data that will be transmitted, and you can cancel. A short local log of send attempts (date, VID/PID, and result; no account name, device path, or IP address) is kept in `%APPDATA%\InputOS`.

### Settings Cache

The **Cache** category in Settings lets you manage:

- Saved profiles
- Logs (including the event logs in `%APPDATA%\InputOS\journaux`, last 30 kept)
- Controller customizations (`Documents\InputOS\personnalisations`)
- Miscellaneous settings

Each item displays its stored size, and a warning is shown before deletion.

### Automatic Updates

- Checks for updates at startup and periodically while InputOS is running.
- From v1.2.4, InputOS asks before downloading and again before installing; nothing happens without your click. While an update is declined, only the controller tester stays available (plus Settings, to install the update, and the polling rate reset). Without a network connection InputOS keeps working.
- Small fixes released as silent fixes are downloaded in the background and installed at the next start, without a prompt.
- Provides update controls in Settings.

Automatic updates require the installed version. The portable version does not use this update workflow.

---

### Controller Detection

InputOS automatically detects connected controllers and displays information such as:

- Controller name
- VID
- PID
- Button count
- Axis count
- Switch count

---

### Controller Tester

The controller tester, in **Customize → Controller readings**, allows you to monitor inputs in real time:

- Buttons
- Left joystick
- Right joystick
- L2 / LT
- R2 / RT
- D-Pad
- Raw axis values

Each joystick also includes an option to visually invert its Y axis independently.

---

### Battery Information

Battery information is currently supported for:

- DualShock 4

InputOS can display:

- Approximate battery percentage
- Charging state
- Fully charged state
- Certain charging errors

Battery support for additional controllers may be added in future versions.

---

### System Tray

InputOS can continue running in the Windows system tray.

Available features include:

- Minimize to background
- Double-click the tray icon to reopen InputOS
- Right-click tray menu
- Open InputOS
- Quit InputOS
- Display the selected controller
- Display the number of detected controllers

---

## 🖥️ Requirements

- Windows 10 or Windows 11
- 64-bit system
- USB or another compatible controller connection

The InputOS installer includes the components required to run the application.

---

## 📦 Installation

Download the latest version from the **Releases** section of this repository and run:

```text
InputOS-win-Setup.exe
```

### Updating from v1.2.3 or earlier

Installed copies are offered the update automatically once v1.2.4 is published as a stable release (v1.2.3 downloads it in the background and then asks to install it). You can also check for updates in Settings or run `InputOS-win-Setup.exe`.

From v1.2.4, InputOS asks before downloading and before installing. While an update is declined, only the controller tester stays available (plus Settings, to install the update, and the polling rate reset).

### Upgrading from v1.0.0

Run the migration installer `InputOS-Setup-v1.2.1.exe` from the v1.2.1 release (close InputOS with its system tray icon first), then let InputOS update itself. Your settings and profiles in `Documents\InputOS\profils` are preserved.

---

## Planned

**Manual Detection** is planned for a later version and is not included in v1.2.4.
