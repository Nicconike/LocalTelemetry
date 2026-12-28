# :heart: Why LocalTelemetry Exists

I created **LocalTelemetry** out of personal necessity: existing monitors offered basic stats, lacked native Windows 11 taskbar integration, and triggered antivirus false positives.

## :goal: Limitations of Other Tools

When Windows 11 removed legacy taskbar deskbands, existing monitors broke or relied on floating widgets that blocked games and editors. The taskbar is the ideal place for live system metrics-always visible without getting in the way.

## :shield-exclamation-point: Antivirus False Positives at Login

By late 2025, startup monitoring tools began triggering daily `"Malware in Temp folder"` warnings because they dropped unmaintained driver files into `%TEMP%` at every login. In **April 2026**, I decided to build a clean, offline-first solution from scratch.

## :sparkles: Clean Kernel Access

Reading low-level CPU sensors requires a Microsoft-signed kernel-mode driver. I adopted **[PawnIO](https://github.com/namazso/PawnIO)**, a verified signed driver with zero `%TEMP%` file drops and full Secure Boot and HVCI compliance.

---

## :heart-handshake: Help Fund Open Source Code Signing

While **PawnIO** handles signed kernel access, signing the LocalTelemetry app, installer, and Gaming OSD hook requires an **Open Source Code Signing Certificate** under my developer identity. All donations go **100%** toward obtaining and renewing this certificate.

- [**Sponsor on GitHub**](https://github.com/sponsors/nicconike)
- [**View Code Signing Goal, Localization & Support Details →**](./support.md)
