# :heart: Why LocalTelemetry Exists

**LocalTelemetry** was created out of personal necessity. Other monitoring tools only offered basic stats, lacked native Windows 11 taskbar integration, and suffered from driver false positives.

LocalTelemetry was built to solve these problems: a **lightweight, privacy-first hardware and network monitor** docked natively into the Windows taskbar.

---

## :goal: Limitations of Other Tools

Many existing taskbar monitoring utilities offered only limited data:

- CPU and GPU load percentages
- Basic core temperatures
- Simple network upload and download speeds

When **Windows 11** removed support for legacy deskbands, existing tools broke. Some tools required third-party shell injectors. Others relied on floating desktop gadgets that obstructed games, editors, and full-screen work.

The taskbar is the ideal location for system telemetry. It remains accessible without obstructing your workspace.

---

## :shield-exclamation-point: Antivirus False Positives at Login

By late 2025, another frustrating issue appeared. Every day at Windows login, antivirus software triggered security warnings:

> *"Threat detected: Malware in Temp folder"*

Investigating the flagged files revealed the cause: the monitor running at startup repeatedly dropped driver files into the `%TEMP%` folder. This triggered security heuristics on every login.

In **April 2026**, tired of daily false positives, I decided to build a clean solution from scratch.

---

## :sparkles: Kernel Drivers & Choosing PawnIO

Building LocalTelemetry required direct kernel access:

1. **Kernel Access Is Required**: Reading CPU Model-Specific Registers (**MSR**) and AMD **SMU** vitals requires a kernel-mode driver.
2. **Code-Signing Certificates**: Microsoft requires kernel drivers to be signed with an Extended Validation (EV) certificate. These certificates cost hundreds of dollars every year. Free independent utilities often cut corners by dropping unmaintained drivers into temp folders.
3. **The Clean Solution**: While researching sustainable architectures, I adopted **[PawnIO](https://github.com/namazso/PawnIO)**. PawnIO is a modern, officially signed kernel driver trusted by established projects like LibreHardwareMonitor.

PawnIO installs as a verified system driver. It gives LocalTelemetry direct kernel access with **zero temporary file drops**, **zero antivirus false positives**, and **full Secure Boot and HVCI compliance**.

---

## :rocket: Complete Hardware Monitoring

LocalTelemetry implements a complete set of practical capabilities:

- **True Wattage**: Measures package power draw in **Watts** for CPU and GPU directly from hardware registers.
- **Disk Activity**: Live read and write throughput directly beside CPU and GPU metrics.
- **Battery Health**: Real-time charge and discharge rates in **Watts**, wear levels, and cycle counts on laptops.
- **Gapless Network History**: Imports past daily records from the Windows System Resource Usage Monitor (**SRUM**) database into local **JSON Lines** files.
- **Flexible Appearance**: Dock on either side of the taskbar, with automatic vendor brand colors (**Intel, AMD, NVIDIA, Corsair, Samsung**) and drag-and-drop layout ordering.
- **Game-Safe Alerts**: Notifications run through an isolated helper process over **Named Pipes** so toasts never minimize full-screen games.
- **Offline Privacy**: Zero analytics, zero tracking, and zero cloud calls. All data stays strictly on your computer.

---

## :heart-pulse: Support the Project

LocalTelemetry is free and open-source under the **GNU GPLv3 license**. If LocalTelemetry improves your daily workflow:

- :star: **Star on GitHub**: Star [**LocalTelemetry on GitHub**](https://github.com/Nicconike/LocalTelemetry).
- :heart: **Review on AlternativeTo**: Upvote and review [**LocalTelemetry on AlternativeTo**](https://alternativeto.net/software/localtelemetry/about/?utm_source=badge&utm_medium=referral).
- :message-square: **Join Discord**: Chat live with the developer on the [**Discord Server**](https://discord.gg/M2QevSgW3S).
- :bug: **Suggest Features**: Open an issue or suggestion on our [**GitHub Issue Tracker**](https://github.com/Nicconike/LocalTelemetry/issues).
