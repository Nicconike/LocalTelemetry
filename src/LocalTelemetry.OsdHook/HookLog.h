#pragma once

#include <Windows.h>
#include <cstdio>
#include <cstring>

namespace LocalTelemetry::OsdHook
{
    inline void WriteHookLog(const char* level, const char* msg)
    {
        wchar_t path[MAX_PATH]{};
        HMODULE mod = nullptr;
        if (GetModuleHandleExW(
                GET_MODULE_HANDLE_EX_FLAG_FROM_ADDRESS | GET_MODULE_HANDLE_EX_FLAG_UNCHANGED_REFCOUNT,
                reinterpret_cast<LPCWSTR>(&WriteHookLog),
                &mod) &&
            mod != nullptr &&
            GetModuleFileNameW(mod, path, MAX_PATH) > 0)
        {
            wchar_t* slash = wcsrchr(path, L'\\');
            if (slash != nullptr)
            {
                *(slash + 1) = L'\0';
                wcscat_s(path, L"logs");
                CreateDirectoryW(path, nullptr);
                wcscat_s(path, L"\\lt_system.log");
            }
        }

        HANDLE h = INVALID_HANDLE_VALUE;
        if (path[0] != L'\0')
        {
            h = CreateFileW(path, FILE_APPEND_DATA, FILE_SHARE_READ | FILE_SHARE_WRITE, nullptr, OPEN_ALWAYS, FILE_ATTRIBUTE_NORMAL, nullptr);
        }

        if (h == INVALID_HANDLE_VALUE)
        {
            wchar_t localAppData[MAX_PATH]{};
            if (GetEnvironmentVariableW(L"LOCALAPPDATA", localAppData, MAX_PATH) > 0)
            {
                wcscat_s(localAppData, L"\\LocalTelemetry");
                CreateDirectoryW(localAppData, nullptr);
                wcscat_s(localAppData, L"\\logs");
                CreateDirectoryW(localAppData, nullptr);
                wcscat_s(localAppData, L"\\lt_system.log");
                h = CreateFileW(localAppData, FILE_APPEND_DATA, FILE_SHARE_READ | FILE_SHARE_WRITE, nullptr, OPEN_ALWAYS, FILE_ATTRIBUTE_NORMAL, nullptr);
            }
        }

        if (h == INVALID_HANDLE_VALUE)
        {
            return;
        }

        SYSTEMTIME st{};
        GetLocalTime(&st);
        const char* ampm = st.wHour >= 12 ? "PM" : "AM";
        int hour12 = st.wHour % 12;
        if (hour12 == 0) hour12 = 12;

        char line[512]{};
        int len = std::snprintf(
            line,
            sizeof(line),
            "%02d-%02d-%04d %02d:%02d:%02d.%03d %s [%s] GamingOSD: %s\r\n",
            st.wDay, st.wMonth, st.wYear,
            hour12, st.wMinute, st.wSecond, st.wMilliseconds, ampm,
            level, msg);
        if (len > 0)
        {
            HANDLE hMutex = OpenMutexW(SYNCHRONIZE, FALSE, L"Local\\LocalTelemetry_SystemLog_Mutex");
            bool hasMutex = false;
            if (hMutex != nullptr)
            {
                DWORD waitRes = WaitForSingleObject(hMutex, 500);
                hasMutex = (waitRes == WAIT_OBJECT_0 || waitRes == WAIT_ABANDONED);
            }

            DWORD written = 0;
            WriteFile(h, line, static_cast<DWORD>(len), &written, nullptr);

            if (hasMutex)
            {
                ReleaseMutex(hMutex);
            }
            if (hMutex != nullptr)
            {
                CloseHandle(hMutex);
            }
        }
        CloseHandle(h);
    }
}
