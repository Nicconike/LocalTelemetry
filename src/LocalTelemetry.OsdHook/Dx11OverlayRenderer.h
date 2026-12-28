#pragma once

#include "SharedMemReader.h"

namespace LocalTelemetry::OsdHook
{
    void InitDx11Hooks(SharedMemReader* reader);
    void ShutdownDx11Hooks();
}
