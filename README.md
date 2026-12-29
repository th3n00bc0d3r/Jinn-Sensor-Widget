# Jinn Sensor Widget

A small Windows desktop widget that shows CPU and graphics card temperature, power and load, fan or pump speed, RAM use, and live graphs, with a volume bar. Part of **Jinn Widgets**.

| Desktop PC | Laptop without fan sensor or graphics temperature |
|:---:|:---:|
| ![Widget with all tiles](docs/widget.png) | ![Widget with CPU and GPU tiles](docs/widget-laptop.png) |

Pictures use made-up readings.

## Install

1. Download `JinnSensorWidget-Setup-x.y.z.exe` from [Releases](https://github.com/th3n00bc0d3r/Jinn-Sensor-Widget/releases).
2. Run it. The installer is not signed yet, so Windows may show "Windows protected your PC". Choose **More info**, then **Run anyway**.
3. Leave the sensor driver ticked if you want CPU and fan readings.

Needs 64-bit Windows 10 (1809 or newer) or Windows 11 on an Intel or AMD processor. .NET is included. Windows on ARM is not supported.

## What works on which PC

The widget finds the sensors by itself and hides tiles for parts your PC does not report.

| Part | Support |
|---|---|
| CPU | Intel and AMD, through [LibreHardwareMonitor](https://github.com/LibreHardwareMonitor/LibreHardwareMonitor) |
| Graphics | NVIDIA, AMD and Intel. With more than one, the one with the most memory of its own is used, or choose one in the settings |
| Fan or pump | Motherboards whose sensor chip LibreHardwareMonitor knows. Many laptops do not report fans |
| Power supply | Corsair HXi and RMi over USB. Read only |

If a CPU or graphics chip reports no temperature, its tile shows the load instead. This is common for graphics inside a CPU, and for very new CPUs.

AMD Threadripper 9000 also shows load, because LibreHardwareMonitor 0.9.6 reads its temperature about 45 degrees too high ([issue 2085](https://github.com/LibreHardwareMonitor/LibreHardwareMonitor/issues/2085)).

**How it was tested**

- On real hardware: Windows 11, Intel Core i9-13900KF, NVIDIA RTX 3090, ASUS Z790 board, Corsair HX1200i (2023).
- The sensor choices were run against more than 100 public LibreHardwareMonitor reports from Intel and AMD PCs, including laptops and AMD, Intel and NVIDIA graphics.
- Every release is installed, run and removed on clean Windows Server 2022 and 2025 machines, which share their base with Windows 10 and 11.

It has not been run on a real AMD PC, a laptop or Windows 10 itself yet. Reports are welcome.

## RAM

The bar shows RAM in use, cached and free, counted as in Task Manager. **Clear RAM** empties the file cache and then asks every program to hand back memory it is not using. Nothing is closed.

Windows already gives cached memory to programs that need it, so clearing rarely makes a PC faster, and programs can be a little slow for a moment afterwards. It helps when RAM is nearly full or a program left a lot behind.

## Volume

Drag, click or scroll on the bar to change the Windows volume. Click the speaker to mute, and again to unmute. Moving the bar also unmutes. It controls the playback device that Windows uses, and follows the volume keys and the taskbar.

## Settings

Use the gear button, or right-click the widget. You can change the update interval, warning limits, which card and fan to show, opacity, size, visible tiles, always on top, start with Windows, and a daily CSV log.

Settings are in `%APPDATA%\Jinn Widgets\Sensor Widget`. Uninstalling leaves that folder in place.

## Administrator rights and the driver

Windows only lets administrators read CPU and motherboard sensors, so the widget runs as administrator. Those sensors also need [PawnIO](https://pawnio.eu/), a separate signed driver. The installer downloads it from its official GitHub release and checks its SHA-256. Uninstalling the widget leaves PawnIO in place, because other programs may use it. Remove it from Windows Settings, Apps.

The widget has no telemetry and does not use the network.

## Something is missing or wrong

Run this in a terminal opened as administrator, and attach the file to an issue. It lists hardware names and readings, no serial numbers.

```
& "C:\Program Files\Jinn Widgets\Sensor Widget\JinnSensorWidget.exe" --report "$HOME\Desktop\sensors.txt"
```

## Build

Needs the .NET 10 SDK and Inno Setup 6. `./build.ps1 -Version 1.2.0` runs the tests and puts the installer in `dist`. Pushing a tag such as `v1.0.0` builds and publishes a release.

## License

MIT. See [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md) for the libraries it uses.
