#pragma once

#include "SharedMemReader.h"

namespace LocalTelemetry::OsdHook
{
    void InitDx12Hooks(SharedMemReader* reader);
    void ShutdownDx12Hooks();
}
