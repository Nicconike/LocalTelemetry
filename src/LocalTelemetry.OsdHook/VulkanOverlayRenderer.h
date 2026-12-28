#pragma once

#include "SharedMemReader.h"

namespace LocalTelemetry::OsdHook
{
    void InitVulkanHooks(SharedMemReader* reader);
    void ShutdownVulkanHooks();
}
