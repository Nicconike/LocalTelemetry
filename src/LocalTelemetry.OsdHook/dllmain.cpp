#include <Windows.h>
#include <MinHook.h>
#include <cstdio>
#include "HookLog.h"
#include "SharedMemReader.h"
#include "Dx9OverlayRenderer.h"
#include "Dx11OverlayRenderer.h"
#include "Dx12OverlayRenderer.h"
#include "OpenGlOverlayRenderer.h"
#include "VulkanOverlayRenderer.h"

namespace
{
    LocalTelemetry::OsdHook::SharedMemReader g_reader;

    DWORD WINAPI InitThreadProc(LPVOID)
    {
        if (MH_Initialize() != MH_OK)
        {
            LocalTelemetry::OsdHook::WriteHookLog("ERROR", "Fullscreen OSD hook failed to initialize");
            return 1;
        }

        LocalTelemetry::OsdHook::InitDx9Hooks(&g_reader);
        LocalTelemetry::OsdHook::InitDx11Hooks(&g_reader);
        LocalTelemetry::OsdHook::InitDx12Hooks(&g_reader);
        LocalTelemetry::OsdHook::InitOpenGlHooks(&g_reader);
        LocalTelemetry::OsdHook::InitVulkanHooks(&g_reader);
        return 0;
    }
}

BOOL APIENTRY DllMain(HMODULE hModule, DWORD ulReasonForCall, LPVOID)
{
    if (ulReasonForCall == DLL_PROCESS_ATTACH)
    {
        DisableThreadLibraryCalls(hModule);
        HANDLE hThread = CreateThread(nullptr, 0, InitThreadProc, nullptr, 0, nullptr);
        if (hThread != nullptr)
        {
            CloseHandle(hThread);
        }
    }
    else if (ulReasonForCall == DLL_PROCESS_DETACH)
    {
        LocalTelemetry::OsdHook::ShutdownVulkanHooks();
        LocalTelemetry::OsdHook::ShutdownOpenGlHooks();
        LocalTelemetry::OsdHook::ShutdownDx12Hooks();
        LocalTelemetry::OsdHook::ShutdownDx11Hooks();
        LocalTelemetry::OsdHook::ShutdownDx9Hooks();
        MH_DisableHook(MH_ALL_HOOKS);
        MH_Uninitialize();
    }

    return TRUE;
}
