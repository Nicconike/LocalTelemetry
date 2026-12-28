#pragma once

#include <Windows.h>
#include <cstdint>
#include <vector>

namespace LocalTelemetry::OsdHook
{
    struct OsdFrameHeader
    {
        int32_t Sequence;
        int32_t Visible;
        int32_t Width;
        int32_t Height;
        int32_t PosX;
        int32_t PosY;
    };

    struct HookFpsStats
    {
        uint32_t ProcessId;
        float CurrentFps;
        float FrameTimeMs;
        uint64_t LastUpdateMs;
        char ApiName[12];
    };

    class SharedMemReader
    {
    public:
        ~SharedMemReader();

        bool ReadLatestFrame(OsdFrameHeader& outHeader, std::vector<uint8_t>& outPixels, bool& outUpdated);
        void RecordPresentedFrame(const char* apiName);

    private:
        bool EnsureMapped();
        bool EnsureFpsMapped();
        void Close();

        HANDLE _mapping = nullptr;
        const uint8_t* _view = nullptr;
        HANDLE _fpsMapping = nullptr;
        HookFpsStats* _fpsView = nullptr;
        int32_t _lastSequence = -1;
        uint64_t _lastUpdateTickMs = 0;
        uint64_t _screenshotHideUntilTickMs = 0;

        int64_t _qpcFreq = 0;
        int64_t _qpcLast = 0;
        int64_t _qpcWindowStart = 0;
        uint32_t _windowFrames = 0;
    };
}
