#pragma once

#include "SharedMemReader.h"

namespace LocalTelemetry::OsdHook
{
    void InitOpenGlHooks(SharedMemReader* reader);
    void ShutdownOpenGlHooks();
}
