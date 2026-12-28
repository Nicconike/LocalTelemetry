#include "SharedMemReader.h"
#include "HookLog.h"
#include <cstring>
#include <cstdio>

namespace LocalTelemetry::OsdHook
{
    static constexpr wchar_t MapName[] = L"Local\\LocalTelemetry_OsdSharedMem";
    static constexpr wchar_t FpsMapName[] = L"Local\\LocalTelemetry_OsdHookFps";
    static constexpr size_t HeaderBytes = 24;
    static constexpr int32_t MaxWidth = 1920;
    static constexpr int32_t MaxHeight = 1080;

    SharedMemReader::~SharedMemReader()
    {
        Close();
    }

    bool SharedMemReader::EnsureMapped()
    {
        if (_view != nullptr)
        {
            return true;
        }

        _mapping = OpenFileMappingW(FILE_MAP_READ, FALSE, MapName);
        if (_mapping == nullptr)
        {
            static bool loggedErr = false;
            if (!loggedErr)
            {
                loggedErr = true;
                char buf[128]{};
                std::snprintf(buf, sizeof(buf), "SharedMemReader: OpenFileMappingW failed (err=%lu)", GetLastError());
                WriteHookLog("ERROR", buf);
            }
            return false;
        }

        _view = static_cast<const uint8_t*>(MapViewOfFile(_mapping, FILE_MAP_READ, 0, 0, 0));
        if (_view == nullptr)
        {
            static bool loggedViewErr = false;
            if (!loggedViewErr)
            {
                loggedViewErr = true;
                char buf[128]{};
                std::snprintf(buf, sizeof(buf), "SharedMemReader: MapViewOfFile failed (err=%lu)", GetLastError());
                WriteHookLog("ERROR", buf);
            }
            CloseHandle(_mapping);
            _mapping = nullptr;
            return false;
        }

        return true;
    }

    void SharedMemReader::Close()
    {
        if (_view != nullptr)
        {
            UnmapViewOfFile(_view);
            _view = nullptr;
        }
        if (_mapping != nullptr)
        {
            CloseHandle(_mapping);
            _mapping = nullptr;
        }
        if (_fpsView != nullptr)
        {
            UnmapViewOfFile(_fpsView);
            _fpsView = nullptr;
        }
        if (_fpsMapping != nullptr)
        {
            CloseHandle(_fpsMapping);
            _fpsMapping = nullptr;
        }
    }

    bool SharedMemReader::EnsureFpsMapped()
    {
        if (_fpsView != nullptr)
        {
            return true;
        }

        _fpsMapping = CreateFileMappingW(
            INVALID_HANDLE_VALUE,
            nullptr,
            PAGE_READWRITE,
            0,
            sizeof(HookFpsStats),
            FpsMapName);
        if (_fpsMapping == nullptr)
        {
            return false;
        }

        _fpsView = static_cast<HookFpsStats*>(MapViewOfFile(_fpsMapping, FILE_MAP_WRITE, 0, 0, sizeof(HookFpsStats)));
        if (_fpsView == nullptr)
        {
            CloseHandle(_fpsMapping);
            _fpsMapping = nullptr;
            return false;
        }

        return true;
    }

    void SharedMemReader::RecordPresentedFrame(const char* apiName)
    {
        LARGE_INTEGER now{};
        if (!QueryPerformanceCounter(&now))
        {
            return;
        }

        if (_qpcFreq == 0)
        {
            LARGE_INTEGER freq{};
            if (!QueryPerformanceFrequency(&freq) || freq.QuadPart <= 0)
            {
                return;
            }
            _qpcFreq = freq.QuadPart;
            _qpcLast = now.QuadPart;
            _qpcWindowStart = now.QuadPart;
            _windowFrames = 0;
            return;
        }

        _windowFrames++;
        const double elapsedSec = static_cast<double>(now.QuadPart - _qpcWindowStart) / static_cast<double>(_qpcFreq);
        _qpcLast = now.QuadPart;

        if (elapsedSec < 0.25)
        {
            return;
        }

        if (EnsureFpsMapped())
        {
            const float fps = static_cast<float>(_windowFrames / elapsedSec);
            const float frameMs = fps > 0.0f ? (1000.0f / fps) : 0.0f;
            _fpsView->ProcessId = GetCurrentProcessId();
            _fpsView->CurrentFps = fps;
            _fpsView->FrameTimeMs = frameMs;
            _fpsView->LastUpdateMs = GetTickCount64();
            std::memset(_fpsView->ApiName, 0, sizeof(_fpsView->ApiName));
            if (apiName != nullptr)
            {
                std::strncpy(_fpsView->ApiName, apiName, sizeof(_fpsView->ApiName) - 1);
            }
        }

        _qpcWindowStart = now.QuadPart;
        _windowFrames = 0;
    }

    bool SharedMemReader::ReadLatestFrame(OsdFrameHeader& outHeader, std::vector<uint8_t>& outPixels, bool& outUpdated)
    {
        outUpdated = false;
        if (!EnsureMapped())
        {
            return false;
        }

        std::memcpy(&outHeader, _view, sizeof(OsdFrameHeader));
        const bool isVisible = (outHeader.Visible & 0x1) != 0;
        const bool hideOnScreenshot = (outHeader.Visible & 0x2) != 0;
        if (!isVisible ||
            outHeader.Width <= 0 || outHeader.Height <= 0 ||
            outHeader.Width > MaxWidth || outHeader.Height > MaxHeight)
        {
            return false;
        }

        const uint64_t nowMs = GetTickCount64();
        if (hideOnScreenshot)
        {
            if ((GetAsyncKeyState(VK_SNAPSHOT) & 0x8000) != 0 || (GetAsyncKeyState(VK_F12) & 0x8000) != 0)
            {
                _screenshotHideUntilTickMs = nowMs + 1500;
            }
            if (nowMs < _screenshotHideUntilTickMs)
            {
                return false;
            }
        }
        if (outHeader.Sequence != _lastSequence)
        {
            const size_t byteCount = static_cast<size_t>(outHeader.Width) * static_cast<size_t>(outHeader.Height) * 4;
            outPixels.resize(byteCount);
            std::memcpy(outPixels.data(), _view + HeaderBytes, byteCount);
            _lastSequence = outHeader.Sequence;
            _lastUpdateTickMs = nowMs;
            outUpdated = true;
        }
        else if (_lastUpdateTickMs != 0 && (nowMs - _lastUpdateTickMs) > 10000)
        {
            _lastSequence = -1;
            _lastUpdateTickMs = 0;
            Close();
            return false;
        }

        return true;
    }
}
