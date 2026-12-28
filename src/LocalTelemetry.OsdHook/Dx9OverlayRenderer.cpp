#include "Dx9OverlayRenderer.h"
#include "HookLog.h"
#include <d3d9.h>
#include <MinHook.h>
#include <mutex>
#include <cstring>

namespace LocalTelemetry::OsdHook
{
    using Present9Fn = HRESULT(STDMETHODCALLTYPE*)(IDirect3DDevice9*, const RECT*, const RECT*, HWND, const RGNDATA*);
    using Reset9Fn = HRESULT(STDMETHODCALLTYPE*)(IDirect3DDevice9*, D3DPRESENT_PARAMETERS*);

    static Present9Fn g_origPresent9 = nullptr;
    static Reset9Fn g_origReset9 = nullptr;
    static SharedMemReader* g_reader = nullptr;
    static std::recursive_mutex g_mutex;
    static thread_local bool g_inPresent = false;

    static IDirect3DDevice9* g_device = nullptr;
    static IDirect3DTexture9* g_osdTexture = nullptr;
    static int32_t g_texW = 0;
    static int32_t g_texH = 0;
    static std::vector<uint8_t> g_pixels;

    struct OsdVertex9
    {
        float x, y, z, rhw;
        float u, v;
    };

    static void ReleaseDx9Resources()
    {
        if (g_osdTexture != nullptr)
        {
            g_osdTexture->Release();
            g_osdTexture = nullptr;
        }
        g_texW = 0;
        g_texH = 0;
    }

    static void RenderOsd9(IDirect3DDevice9* device)
    {
        if (g_inPresent || g_reader == nullptr || device == nullptr)
        {
            return;
        }
        g_inPresent = true;
        g_reader->RecordPresentedFrame("DX9");

        {
            std::lock_guard<std::recursive_mutex> lock(g_mutex);
            OsdFrameHeader hdr{};
            bool updated = false;
            if (!g_reader->ReadLatestFrame(hdr, g_pixels, updated))
            {
                g_inPresent = false;
                return;
            }

            if (g_device != device)
            {
                ReleaseDx9Resources();
                g_device = device;
            }

            if (g_osdTexture == nullptr || g_texW != hdr.Width || g_texH != hdr.Height)
            {
                ReleaseDx9Resources();
                if (SUCCEEDED(device->CreateTexture(
                    static_cast<UINT>(hdr.Width),
                    static_cast<UINT>(hdr.Height),
                    1,
                    D3DUSAGE_DYNAMIC,
                    D3DFMT_A8R8G8B8,
                    D3DPOOL_DEFAULT,
                    &g_osdTexture,
                    nullptr)))
                {
                    g_texW = hdr.Width;
                    g_texH = hdr.Height;
                    updated = true;
                }
            }

            if (updated && g_osdTexture != nullptr && !g_pixels.empty())
            {
                D3DLOCKED_RECT locked{};
                if (SUCCEEDED(g_osdTexture->LockRect(0, &locked, nullptr, D3DLOCK_DISCARD)))
                {
                    const size_t rowBytes = static_cast<size_t>(hdr.Width) * 4;
                    auto* dst = static_cast<uint8_t*>(locked.pBits);
                    for (int32_t y = 0; y < hdr.Height; ++y)
                    {
                        std::memcpy(dst + static_cast<size_t>(y) * locked.Pitch, g_pixels.data() + static_cast<size_t>(y) * rowBytes, rowBytes);
                    }
                    g_osdTexture->UnlockRect(0);
                }
            }

            if (g_osdTexture != nullptr)
            {
                IDirect3DStateBlock9* prevState = nullptr;
                if (SUCCEEDED(device->CreateStateBlock(D3DSBT_ALL, &prevState)))
                {
                    prevState->Capture();
                }

                if (SUCCEEDED(device->BeginScene()))
                {
                    device->SetPixelShader(nullptr);
                    device->SetVertexShader(nullptr);
                    device->SetRenderState(D3DRS_ZENABLE, FALSE);
                    device->SetRenderState(D3DRS_ALPHABLENDENABLE, TRUE);
                    device->SetRenderState(D3DRS_SRCBLEND, D3DBLEND_ONE);
                    device->SetRenderState(D3DRS_DESTBLEND, D3DBLEND_INVSRCALPHA);
                    device->SetRenderState(D3DRS_SCISSORTESTENABLE, FALSE);
                    device->SetRenderState(D3DRS_CULLMODE, D3DCULL_NONE);
                    device->SetTextureStageState(0, D3DTSS_COLOROP, D3DTOP_SELECTARG1);
                    device->SetTextureStageState(0, D3DTSS_COLORARG1, D3DTA_TEXTURE);
                    device->SetTextureStageState(0, D3DTSS_ALPHAOP, D3DTOP_SELECTARG1);
                    device->SetTextureStageState(0, D3DTSS_ALPHAARG1, D3DTA_TEXTURE);
                    device->SetSamplerState(0, D3DSAMP_MINFILTER, D3DTEXF_LINEAR);
                    device->SetSamplerState(0, D3DSAMP_MAGFILTER, D3DTEXF_LINEAR);
                    device->SetTexture(0, g_osdTexture);
                    device->SetFVF(D3DFVF_XYZRHW | D3DFVF_TEX1);

                    const float x0 = static_cast<float>(hdr.PosX) - 0.5f;
                    const float y0 = static_cast<float>(hdr.PosY) - 0.5f;
                    const float x1 = x0 + static_cast<float>(hdr.Width);
                    const float y1 = y0 + static_cast<float>(hdr.Height);

                    const OsdVertex9 verts[4] = {
                        { x0, y0, 0.0f, 1.0f, 0.0f, 0.0f },
                        { x1, y0, 0.0f, 1.0f, 1.0f, 0.0f },
                        { x0, y1, 0.0f, 1.0f, 0.0f, 1.0f },
                        { x1, y1, 0.0f, 1.0f, 1.0f, 1.0f },
                    };

                    device->DrawPrimitiveUP(D3DPT_TRIANGLESTRIP, 2, verts, sizeof(OsdVertex9));
                    device->EndScene();
                }

                if (prevState != nullptr)
                {
                    prevState->Apply();
                    prevState->Release();
                }
            }
        }
        g_inPresent = false;
    }

    static HRESULT STDMETHODCALLTYPE HookedPresent9(
        IDirect3DDevice9* device, const RECT* src, const RECT* dst, HWND hWnd, const RGNDATA* dirty)
    {
        RenderOsd9(device);
        return g_origPresent9 != nullptr ? g_origPresent9(device, src, dst, hWnd, dirty) : D3D_OK;
    }

    static HRESULT STDMETHODCALLTYPE HookedReset9(IDirect3DDevice9* device, D3DPRESENT_PARAMETERS* params)
    {
        {
            std::lock_guard<std::recursive_mutex> lock(g_mutex);
            ReleaseDx9Resources();
        }
        return g_origReset9 != nullptr ? g_origReset9(device, params) : D3D_OK;
    }

    void InitDx9Hooks(SharedMemReader* reader)
    {
        if (GetModuleHandleW(L"d3d9.dll") == nullptr)
        {
            return;
        }

        g_reader = reader;

        IDirect3D9* d3d = Direct3DCreate9(D3D_SDK_VERSION);
        if (d3d == nullptr)
        {
            WriteHookLog("ERROR", "Fullscreen OSD DX9 initialization failed");
            return;
        }

        WNDCLASSEXW wc{ sizeof(WNDCLASSEXW), CS_CLASSDC, DefWindowProcW, 0, 0, GetModuleHandleW(nullptr), nullptr, nullptr, nullptr, nullptr, L"LT_DummyDX9", nullptr };
        RegisterClassExW(&wc);
        HWND hwnd = CreateWindowW(wc.lpszClassName, L"", WS_OVERLAPPEDWINDOW, 0, 0, 100, 100, nullptr, nullptr, wc.hInstance, nullptr);

        D3DPRESENT_PARAMETERS pp{};
        pp.Windowed = TRUE;
        pp.SwapEffect = D3DSWAPEFFECT_DISCARD;
        pp.hDeviceWindow = hwnd;
        pp.BackBufferFormat = D3DFMT_UNKNOWN;
        pp.BackBufferWidth = 100;
        pp.BackBufferHeight = 100;

        IDirect3DDevice9* dev = nullptr;
        if (SUCCEEDED(d3d->CreateDevice(D3DADAPTER_DEFAULT, D3DDEVTYPE_HAL, hwnd, D3DCREATE_SOFTWARE_VERTEXPROCESSING, &pp, &dev)))
        {
            void** vtable = *reinterpret_cast<void***>(dev);
            MH_CreateHook(vtable[16], &HookedReset9, reinterpret_cast<void**>(&g_origReset9));
            MH_CreateHook(vtable[17], &HookedPresent9, reinterpret_cast<void**>(&g_origPresent9));
            MH_EnableHook(MH_ALL_HOOKS);
            dev->Release();
        }
        else if (GetModuleHandleW(L"d3d11.dll") == nullptr && GetModuleHandleW(L"d3d12.dll") == nullptr)
        {
            WriteHookLog("WARN", "Fullscreen OSD DX9 device creation skipped");
        }

        d3d->Release();
        DestroyWindow(hwnd);
        UnregisterClassW(wc.lpszClassName, wc.hInstance);
    }

    void ShutdownDx9Hooks()
    {
        std::lock_guard<std::recursive_mutex> lock(g_mutex);
        ReleaseDx9Resources();
        g_device = nullptr;
        g_reader = nullptr;
    }
}
