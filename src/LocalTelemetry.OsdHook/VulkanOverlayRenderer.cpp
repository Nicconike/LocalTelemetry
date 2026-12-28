#include "VulkanOverlayRenderer.h"
#include "HookLog.h"
#include <MinHook.h>
#include <cstring>

namespace LocalTelemetry::OsdHook
{
    using VkResult = int32_t;
    static constexpr VkResult VK_SUCCESS_VAL = 0;
    static constexpr VkResult VK_ERROR_INITIALIZATION_FAILED_VAL = -3;
    static constexpr uint32_t VK_LAYER_LINK_INFO_VAL = 0;
    static constexpr uint32_t VK_STRUCTURE_TYPE_LOADER_INSTANCE_CREATE_INFO_VAL = 47;
    static constexpr uint32_t VK_STRUCTURE_TYPE_LOADER_DEVICE_CREATE_INFO_VAL = 48;

    using PfnVoid = void(__stdcall*)();
    using VkGetInstanceProcAddrFn = PfnVoid(__stdcall*)(void* instance, const char* pName);
    using VkGetDeviceProcAddrFn = PfnVoid(__stdcall*)(void* device, const char* pName);
    using VkCreateInstanceFn = VkResult(__stdcall*)(const void* pCreateInfo, const void* pAllocator, void** pInstance);
    using VkCreateDeviceFn = VkResult(__stdcall*)(void* physicalDevice, const void* pCreateInfo, const void* pAllocator, void** pDevice);
    using VkQueuePresentKhrFn = VkResult(__stdcall*)(void* queue, const void* presentInfo);

    struct VkBaseInStructure
    {
        uint32_t sType;
        const void* pNext;
    };

    struct VkLayerInstanceLink
    {
        VkLayerInstanceLink* pNext;
        VkGetInstanceProcAddrFn pfnNextGetInstanceProcAddr;
        PfnVoid pfnNextGetPhysicalDeviceProcAddr;
    };

    struct VkLayerInstanceCreateInfo
    {
        uint32_t sType;
        const void* pNext;
        uint32_t function;
        union
        {
            VkLayerInstanceLink* pLayerInfo;
        } u;
    };

    struct VkLayerDeviceLink
    {
        VkLayerDeviceLink* pNext;
        VkGetInstanceProcAddrFn pfnNextGetInstanceProcAddr;
        VkGetDeviceProcAddrFn pfnNextGetDeviceProcAddr;
    };

    struct VkLayerDeviceCreateInfo
    {
        uint32_t sType;
        const void* pNext;
        uint32_t function;
        union
        {
            VkLayerDeviceLink* pLayerInfo;
        } u;
    };

    struct VkNegotiateLayerInterface
    {
        uint32_t sType;
        void* pNext;
        uint32_t loaderLayerInterfaceVersion;
        VkGetInstanceProcAddrFn pfnGetInstanceProcAddr;
        VkGetDeviceProcAddrFn pfnGetDeviceProcAddr;
        PfnVoid pfnGetPhysicalDeviceProcAddr;
    };

    static VkQueuePresentKhrFn g_origQueuePresent = nullptr;
    static VkGetInstanceProcAddrFn g_nextGetInstanceProcAddr = nullptr;
    static VkGetDeviceProcAddrFn g_nextGetDeviceProcAddr = nullptr;
    static SharedMemReader* g_reader = nullptr;

    static VkResult __stdcall HookedVkQueuePresentKHR(void* queue, const void* presentInfo)
    {
        if (g_reader != nullptr)
        {
            g_reader->RecordPresentedFrame("Vulkan");
            OsdFrameHeader hdr{};
            std::vector<uint8_t> pixels;
            bool updated = false;
            g_reader->ReadLatestFrame(hdr, pixels, updated);
        }
        return g_origQueuePresent != nullptr ? g_origQueuePresent(queue, presentInfo) : VK_SUCCESS_VAL;
    }

    static VkResult __stdcall LayerCreateInstance(const void* pCreateInfo, const void* pAllocator, void** pInstance)
    {
        auto* chainInfo = reinterpret_cast<VkLayerInstanceCreateInfo*>(const_cast<void*>(pCreateInfo));
        while (chainInfo != nullptr &&
               (chainInfo->sType != VK_STRUCTURE_TYPE_LOADER_INSTANCE_CREATE_INFO_VAL ||
                chainInfo->function != VK_LAYER_LINK_INFO_VAL))
        {
            chainInfo = reinterpret_cast<VkLayerInstanceCreateInfo*>(const_cast<void*>(chainInfo->pNext));
        }
        if (chainInfo == nullptr || chainInfo->u.pLayerInfo == nullptr)
        {
            return VK_ERROR_INITIALIZATION_FAILED_VAL;
        }

        VkGetInstanceProcAddrFn nextGipa = chainInfo->u.pLayerInfo->pfnNextGetInstanceProcAddr;
        chainInfo->u.pLayerInfo = chainInfo->u.pLayerInfo->pNext;
        g_nextGetInstanceProcAddr = nextGipa;

        auto nextCreateInstance = reinterpret_cast<VkCreateInstanceFn>(nextGipa(nullptr, "vkCreateInstance"));
        if (nextCreateInstance == nullptr)
        {
            return VK_ERROR_INITIALIZATION_FAILED_VAL;
        }
        return nextCreateInstance(pCreateInfo, pAllocator, pInstance);
    }

    static VkResult __stdcall LayerCreateDevice(void* physicalDevice, const void* pCreateInfo, const void* pAllocator, void** pDevice)
    {
        auto* chainInfo = reinterpret_cast<VkLayerDeviceCreateInfo*>(const_cast<void*>(pCreateInfo));
        while (chainInfo != nullptr &&
               (chainInfo->sType != VK_STRUCTURE_TYPE_LOADER_DEVICE_CREATE_INFO_VAL ||
                chainInfo->function != VK_LAYER_LINK_INFO_VAL))
        {
            chainInfo = reinterpret_cast<VkLayerDeviceCreateInfo*>(const_cast<void*>(chainInfo->pNext));
        }
        if (chainInfo == nullptr || chainInfo->u.pLayerInfo == nullptr)
        {
            return VK_ERROR_INITIALIZATION_FAILED_VAL;
        }

        VkGetInstanceProcAddrFn nextGipa = chainInfo->u.pLayerInfo->pfnNextGetInstanceProcAddr;
        VkGetDeviceProcAddrFn nextGdpa = chainInfo->u.pLayerInfo->pfnNextGetDeviceProcAddr;
        chainInfo->u.pLayerInfo = chainInfo->u.pLayerInfo->pNext;
        g_nextGetInstanceProcAddr = nextGipa;
        g_nextGetDeviceProcAddr = nextGdpa;

        auto nextCreateDevice = reinterpret_cast<VkCreateDeviceFn>(nextGipa(nullptr, "vkCreateDevice"));
        if (nextCreateDevice == nullptr)
        {
            return VK_ERROR_INITIALIZATION_FAILED_VAL;
        }
        return nextCreateDevice(physicalDevice, pCreateInfo, pAllocator, pDevice);
    }

    void InitVulkanHooks(SharedMemReader* reader)
    {
        g_reader = reader;
        HMODULE vkMod = GetModuleHandleW(L"vulkan-1.dll");
        if (vkMod == nullptr)
        {
            return;
        }

        void* proc = reinterpret_cast<void*>(GetProcAddress(vkMod, "vkQueuePresentKHR"));
        if (proc != nullptr && g_origQueuePresent == nullptr)
        {
            MH_CreateHook(proc, &HookedVkQueuePresentKHR, reinterpret_cast<void**>(&g_origQueuePresent));
            MH_EnableHook(proc);
        }
    }

    void ShutdownVulkanHooks()
    {
        g_reader = nullptr;
    }
}

extern "C"
{
    LocalTelemetry::OsdHook::PfnVoid __stdcall vkGetDeviceProcAddr(void* device, const char* pName)
    {
        if (pName != nullptr && std::strcmp(pName, "vkQueuePresentKHR") == 0)
        {
            if (LocalTelemetry::OsdHook::g_origQueuePresent == nullptr &&
                LocalTelemetry::OsdHook::g_nextGetDeviceProcAddr != nullptr)
            {
                LocalTelemetry::OsdHook::g_origQueuePresent = reinterpret_cast<LocalTelemetry::OsdHook::VkQueuePresentKhrFn>(
                    LocalTelemetry::OsdHook::g_nextGetDeviceProcAddr(device, "vkQueuePresentKHR"));
            }
            return reinterpret_cast<LocalTelemetry::OsdHook::PfnVoid>(&LocalTelemetry::OsdHook::HookedVkQueuePresentKHR);
        }

        if (LocalTelemetry::OsdHook::g_nextGetDeviceProcAddr != nullptr)
        {
            return LocalTelemetry::OsdHook::g_nextGetDeviceProcAddr(device, pName);
        }
        return nullptr;
    }

    LocalTelemetry::OsdHook::PfnVoid __stdcall vkGetInstanceProcAddr(void* instance, const char* pName)
    {
        if (pName != nullptr)
        {
            if (std::strcmp(pName, "vkGetInstanceProcAddr") == 0)
            {
                return reinterpret_cast<LocalTelemetry::OsdHook::PfnVoid>(&vkGetInstanceProcAddr);
            }
            if (std::strcmp(pName, "vkGetDeviceProcAddr") == 0)
            {
                return reinterpret_cast<LocalTelemetry::OsdHook::PfnVoid>(&vkGetDeviceProcAddr);
            }
            if (std::strcmp(pName, "vkCreateInstance") == 0)
            {
                return reinterpret_cast<LocalTelemetry::OsdHook::PfnVoid>(&LocalTelemetry::OsdHook::LayerCreateInstance);
            }
            if (std::strcmp(pName, "vkCreateDevice") == 0)
            {
                return reinterpret_cast<LocalTelemetry::OsdHook::PfnVoid>(&LocalTelemetry::OsdHook::LayerCreateDevice);
            }
            if (std::strcmp(pName, "vkQueuePresentKHR") == 0)
            {
                return reinterpret_cast<LocalTelemetry::OsdHook::PfnVoid>(&LocalTelemetry::OsdHook::HookedVkQueuePresentKHR);
            }
        }

        if (LocalTelemetry::OsdHook::g_nextGetInstanceProcAddr != nullptr)
        {
            return LocalTelemetry::OsdHook::g_nextGetInstanceProcAddr(instance, pName);
        }
        return nullptr;
    }

    LocalTelemetry::OsdHook::VkResult __stdcall vkNegotiateLoaderLayerInterfaceVersion(
        LocalTelemetry::OsdHook::VkNegotiateLayerInterface* pVersionStruct)
    {
        if (pVersionStruct == nullptr)
        {
            return LocalTelemetry::OsdHook::VK_ERROR_INITIALIZATION_FAILED_VAL;
        }
        if (pVersionStruct->loaderLayerInterfaceVersion > 2)
        {
            pVersionStruct->loaderLayerInterfaceVersion = 2;
        }
        pVersionStruct->pfnGetInstanceProcAddr = &vkGetInstanceProcAddr;
        pVersionStruct->pfnGetDeviceProcAddr = &vkGetDeviceProcAddr;
        pVersionStruct->pfnGetPhysicalDeviceProcAddr = nullptr;
        return LocalTelemetry::OsdHook::VK_SUCCESS_VAL;
    }
}
