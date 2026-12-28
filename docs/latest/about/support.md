# :shield-check: Code Signing, Localization & Support

LocalTelemetry is free and open-source under the **GNU GPLv3 license**. This page outlines ongoing goals for code signing, multi-language support, and community contributions.

## :key-round: Open Source Code Signing

Here is what LocalTelemetry already handles and what a code signing certificate adds:

- **Kernel Telemetry (Already Covered)**: Low-level CPU sensor access is already handled by the Microsoft-signed **PawnIO** driver.
- **Direct Gaming OSD Hook**: `LocalTelemetry.OsdHook.dll` hooks DirectX 9/11/12, OpenGL, and Vulkan in user mode for exclusive fullscreen games, alongside borderless windowed mode and RTSS integration.
- **Why Code Signing Is Needed**: Signing `LocalTelemetrySetup.exe`, `LocalTelemetry.exe`, `LocalTelemetry.Notifier.exe`, and `LocalTelemetry.OsdHook.dll` under my own developer identity eliminates antivirus false positives and builds Windows SmartScreen reputation.
- **Anti-Cheat Reality**: An **Individual Open Source Code Signing Certificate** works for all non-anti-cheat exclusive fullscreen games without company registration overhead. Games with strict kernel anti-cheats block any un-allowlisted DLL injection regardless of certificate, so borderless windowed mode or RTSS is recommended there.

> [!IMPORTANT]
> All community donations dedicated to code signing go **100% toward the open-source code signing certificate and renewal costs** with full transparency.

<div class="signing-goal-card">
    <div class="signing-goal-header">
        <div class="signing-goal-title-wrap">
            <span class="signing-goal-title">Code Signing Goal Progress</span>
            <span class="signing-goal-badge">100% Dedicated to Code Signing</span>
        </div>
        <span class="signing-goal-pct">0%</span>
    </div>
    <div class="signing-goal-track">
        <div class="signing-goal-fill" style="width: 0%;"></div>
    </div>
    <div class="signing-goal-footer">
        <div class="signing-goal-milestones">
            <span class="signing-goal-chip">1. Certificate Issuance</span>
            <span class="signing-goal-chip">2. Signed Releases &amp; OsdHook</span>
            <span class="signing-goal-chip">3. Annual Renewals</span>
        </div>
        <a class="signing-goal-btn" href="https://github.com/sponsors/nicconike" target="_blank" rel="noreferrer">
            Sponsor on GitHub
        </a>
    </div>
</div>

## :languages: Multi-Language Localization

I welcome community contributors to help translate both the **documentation** and the **application UI** into native languages so more users can use LocalTelemetry comfortably.

## :message-square: Get Involved

- **Suggest Signing Options or Help Translate**: Share ideas on [**GitHub Discussions**](https://github.com/Nicconike/LocalTelemetry/discussions).
- **Join Discord**: Chat live and get help on [**Discord**](https://discord.gg/M2QevSgW3S).
- **Report Issues**: Open bug reports or feature requests on [**GitHub Issues**](https://github.com/Nicconike/LocalTelemetry/issues).
