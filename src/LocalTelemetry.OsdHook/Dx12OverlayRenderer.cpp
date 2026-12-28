#include "Dx12OverlayRenderer.h"
#include "HookLog.h"
#include <d3d12.h>
#include <dxgi1_4.h>
#include <MinHook.h>
#include <mutex>
#include <cstdio>

namespace LocalTelemetry::OsdHook
{
    using ExecuteCommandListsFn = void(STDMETHODCALLTYPE*)(ID3D12CommandQueue*, UINT, ID3D12CommandList* const*);
    static ExecuteCommandListsFn g_origExecuteCommandLists = nullptr;
    static ID3D12CommandQueue* g_activeQueue = nullptr;
    static SharedMemReader* g_reader = nullptr;
    static std::mutex g_mutex;

    static void STDMETHODCALLTYPE HookedExecuteCommandLists(
        ID3D12CommandQueue* queue, UINT numCommandLists, ID3D12CommandList* const* commandLists)
    {
        if (queue != nullptr && queue->GetDesc().Type == D3D12_COMMAND_LIST_TYPE_DIRECT)
        {
            g_activeQueue = queue;
        }
        g_origExecuteCommandLists(queue, numCommandLists, commandLists);
    }

    void InitDx12Hooks(SharedMemReader* reader)
    {
        if (GetModuleHandleW(L"d3d12.dll") == nullptr)
        {
            return;
        }

        g_reader = reader;

        ID3D12Device* dev = nullptr;
        if (FAILED(D3D12CreateDevice(nullptr, D3D_FEATURE_LEVEL_11_0, __uuidof(ID3D12Device), reinterpret_cast<void**>(&dev))))
        {
            return;
        }

        D3D12_COMMAND_QUEUE_DESC qd{};
        qd.Type = D3D12_COMMAND_LIST_TYPE_DIRECT;
        ID3D12CommandQueue* queue = nullptr;
        if (SUCCEEDED(dev->CreateCommandQueue(&qd, __uuidof(ID3D12CommandQueue), reinterpret_cast<void**>(&queue))))
        {
            void** vtable = *reinterpret_cast<void***>(queue);
            MH_CreateHook(vtable[10], &HookedExecuteCommandLists, reinterpret_cast<void**>(&g_origExecuteCommandLists));
            MH_EnableHook(vtable[10]);
            queue->Release();
        }

        dev->Release();
    }

    void ShutdownDx12Hooks()
    {
        std::lock_guard<std::mutex> lock(g_mutex);
        g_activeQueue = nullptr;
        g_reader = nullptr;
    }
}
