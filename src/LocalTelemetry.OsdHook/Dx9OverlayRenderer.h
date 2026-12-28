#pragma once

#include "SharedMemReader.h"

namespace LocalTelemetry::OsdHook
{
    void InitDx9Hooks(SharedMemReader* reader);
    void ShutdownDx9Hooks();
}
