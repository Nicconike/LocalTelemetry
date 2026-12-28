#include "Dx11OverlayRenderer.h"
#include "HookLog.h"
#include <d3d11.h>
#include <d3dcompiler.h>
#include <dxgi1_2.h>
#include <MinHook.h>
#include <mutex>
#include <cstdio>

namespace LocalTelemetry::OsdHook
{
    using PresentFn = HRESULT(STDMETHODCALLTYPE*)(IDXGISwapChain*, UINT, UINT);
    using Present1Fn = HRESULT(STDMETHODCALLTYPE*)(IDXGISwapChain1*, UINT, UINT, const DXGI_PRESENT_PARAMETERS*);
    using ResizeBuffersFn = HRESULT(STDMETHODCALLTYPE*)(IDXGISwapChain*, UINT, UINT, UINT, DXGI_FORMAT, UINT);

    static PresentFn g_origPresent = nullptr;
    static Present1Fn g_origPresent1 = nullptr;
    static ResizeBuffersFn g_origResizeBuffers = nullptr;
    static SharedMemReader* g_reader = nullptr;
    static std::recursive_mutex g_mutex;
    static thread_local bool g_inPresent = false;

    static ID3D11Device* g_device = nullptr;
    static ID3D11DeviceContext* g_context = nullptr;
    static IDXGISwapChain* g_lastSwapChain = nullptr;
    static ID3D11RenderTargetView* g_rtv = nullptr;
    static ID3D11Texture2D* g_osdTexture = nullptr;
    static ID3D11ShaderResourceView* g_osdSrv = nullptr;
    static ID3D11VertexShader* g_vs = nullptr;
    static ID3D11PixelShader* g_ps = nullptr;
    static ID3D11SamplerState* g_sampler = nullptr;
    static ID3D11BlendState* g_blend = nullptr;
    static ID3D11RasterizerState* g_rasterizer = nullptr;
    static ID3D11DepthStencilState* g_depthStencil = nullptr;
    static int32_t g_texW = 0;
    static int32_t g_texH = 0;
    static std::vector<uint8_t> g_pixels;

    static constexpr const char* ShaderSource = R"(
        struct VSOut { float4 pos : SV_Position; float2 uv : TEXCOORD0; };
        VSOut VSMain(uint id : SV_VertexID) {
            VSOut o;
            float2 p = float2((id << 1) & 2, id & 2);
            o.uv = p;
            o.pos = float4(p.x * 2.0 - 1.0, 1.0 - p.y * 2.0, 0.0, 1.0);
            return o;
        }
        Texture2D tex0 : register(t0);
        SamplerState samp0 : register(s0);
        float4 PSMain(VSOut i) : SV_Target {
            return tex0.Sample(samp0, i.uv);
        }
    )";

    static void ReleaseTargetResources()
    {
        if (g_rtv) { g_rtv->Release(); g_rtv = nullptr; }
    }

    static void ReleaseAllResources()
    {
        ReleaseTargetResources();
        g_lastSwapChain = nullptr;
        if (g_osdSrv) { g_osdSrv->Release(); g_osdSrv = nullptr; }
        if (g_osdTexture) { g_osdTexture->Release(); g_osdTexture = nullptr; }
        if (g_vs) { g_vs->Release(); g_vs = nullptr; }
        if (g_ps) { g_ps->Release(); g_ps = nullptr; }
        if (g_sampler) { g_sampler->Release(); g_sampler = nullptr; }
        if (g_blend) { g_blend->Release(); g_blend = nullptr; }
        if (g_rasterizer) { g_rasterizer->Release(); g_rasterizer = nullptr; }
        if (g_depthStencil) { g_depthStencil->Release(); g_depthStencil = nullptr; }
        if (g_context) { g_context->Release(); g_context = nullptr; }
        if (g_device) { g_device->Release(); g_device = nullptr; }
        g_texW = 0;
        g_texH = 0;
    }

    static bool EnsurePipeline(IDXGISwapChain* swapChain)
    {
        ID3D11Device* curDevice = nullptr;
        if (FAILED(swapChain->GetDevice(__uuidof(ID3D11Device), reinterpret_cast<void**>(&curDevice))) || curDevice == nullptr)
        {
            return false;
        }

        if (g_device != curDevice)
        {
            ReleaseAllResources();
            g_device = curDevice;
            g_device->GetImmediateContext(&g_context);
            g_lastSwapChain = swapChain;
        }
        else
        {
            curDevice->Release();
            if (g_lastSwapChain != swapChain)
            {
                ReleaseTargetResources();
                g_lastSwapChain = swapChain;
            }
        }

        if (g_rtv == nullptr)
        {
            ID3D11Texture2D* backBuffer = nullptr;
            if (SUCCEEDED(swapChain->GetBuffer(0, __uuidof(ID3D11Texture2D), reinterpret_cast<void**>(&backBuffer))))
            {
                g_device->CreateRenderTargetView(backBuffer, nullptr, &g_rtv);
                backBuffer->Release();
            }
        }

        if (g_vs == nullptr)
        {
            ID3DBlob* vsBlob = nullptr;
            ID3DBlob* psBlob = nullptr;
            if (SUCCEEDED(D3DCompile(ShaderSource, strlen(ShaderSource), nullptr, nullptr, nullptr, "VSMain", "vs_4_0", 0, 0, &vsBlob, nullptr)))
            {
                g_device->CreateVertexShader(vsBlob->GetBufferPointer(), vsBlob->GetBufferSize(), nullptr, &g_vs);
                vsBlob->Release();
            }
            if (SUCCEEDED(D3DCompile(ShaderSource, strlen(ShaderSource), nullptr, nullptr, nullptr, "PSMain", "ps_4_0", 0, 0, &psBlob, nullptr)))
            {
                g_device->CreatePixelShader(psBlob->GetBufferPointer(), psBlob->GetBufferSize(), nullptr, &g_ps);
                psBlob->Release();
            }

            D3D11_SAMPLER_DESC sd{};
            sd.Filter = D3D11_FILTER_MIN_MAG_MIP_POINT;
            sd.AddressU = sd.AddressV = sd.AddressW = D3D11_TEXTURE_ADDRESS_CLAMP;
            g_device->CreateSamplerState(&sd, &g_sampler);

            D3D11_BLEND_DESC bd{};
            bd.RenderTarget[0].BlendEnable = TRUE;
            bd.RenderTarget[0].SrcBlend = D3D11_BLEND_ONE;
            bd.RenderTarget[0].DestBlend = D3D11_BLEND_INV_SRC_ALPHA;
            bd.RenderTarget[0].BlendOp = D3D11_BLEND_OP_ADD;
            bd.RenderTarget[0].SrcBlendAlpha = D3D11_BLEND_ONE;
            bd.RenderTarget[0].DestBlendAlpha = D3D11_BLEND_INV_SRC_ALPHA;
            bd.RenderTarget[0].BlendOpAlpha = D3D11_BLEND_OP_ADD;
            bd.RenderTarget[0].RenderTargetWriteMask = D3D11_COLOR_WRITE_ENABLE_ALL;
            g_device->CreateBlendState(&bd, &g_blend);

            D3D11_RASTERIZER_DESC rd{};
            rd.FillMode = D3D11_FILL_SOLID;
            rd.CullMode = D3D11_CULL_NONE;
            rd.ScissorEnable = FALSE;
            rd.DepthClipEnable = FALSE;
            g_device->CreateRasterizerState(&rd, &g_rasterizer);

            D3D11_DEPTH_STENCIL_DESC dsd{};
            dsd.DepthEnable = FALSE;
            dsd.StencilEnable = FALSE;
            g_device->CreateDepthStencilState(&dsd, &g_depthStencil);
        }

        return g_context != nullptr && g_rtv != nullptr && g_vs != nullptr && g_ps != nullptr &&
               g_sampler != nullptr && g_blend != nullptr && g_rasterizer != nullptr && g_depthStencil != nullptr;
    }

    static void RenderOsd(IDXGISwapChain* swapChain)
    {
        if (g_reader == nullptr || g_inPresent)
        {
            return;
        }

        g_inPresent = true;
        std::lock_guard<std::recursive_mutex> lock(g_mutex);
        OsdFrameHeader hdr{};
        bool updated = false;
        if (g_reader->ReadLatestFrame(hdr, g_pixels, updated) && EnsurePipeline(swapChain))
        {
            if (updated || g_osdTexture == nullptr || g_texW != hdr.Width || g_texH != hdr.Height)
            {
                if (g_texW != hdr.Width || g_texH != hdr.Height)
                {
                    if (g_osdSrv) { g_osdSrv->Release(); g_osdSrv = nullptr; }
                    if (g_osdTexture) { g_osdTexture->Release(); g_osdTexture = nullptr; }
                    g_texW = hdr.Width;
                    g_texH = hdr.Height;

                    D3D11_TEXTURE2D_DESC td{};
                    td.Width = static_cast<UINT>(hdr.Width);
                    td.Height = static_cast<UINT>(hdr.Height);
                    td.MipLevels = 1;
                    td.ArraySize = 1;
                    td.Format = DXGI_FORMAT_B8G8R8A8_UNORM;
                    td.SampleDesc.Count = 1;
                    td.Usage = D3D11_USAGE_DEFAULT;
                    td.BindFlags = D3D11_BIND_SHADER_RESOURCE;
                    if (SUCCEEDED(g_device->CreateTexture2D(&td, nullptr, &g_osdTexture)))
                    {
                        g_device->CreateShaderResourceView(g_osdTexture, nullptr, &g_osdSrv);
                    }
                }

                if (g_osdTexture != nullptr && !g_pixels.empty())
                {
                    g_context->UpdateSubresource(g_osdTexture, 0, nullptr, g_pixels.data(), static_cast<UINT>(hdr.Width * 4), 0);
                }
            }

            if (g_osdSrv != nullptr)
            {
                ID3D11RenderTargetView* prevRtv = nullptr;
                ID3D11DepthStencilView* prevDsv = nullptr;
                ID3D11BlendState* prevBlend = nullptr;
                FLOAT prevBlendFactor[4]{};
                UINT prevSampleMask = 0;
                ID3D11DepthStencilState* prevDsState = nullptr;
                UINT prevStencilRef = 0;
                ID3D11RasterizerState* prevRsState = nullptr;

                g_context->OMGetRenderTargets(1, &prevRtv, &prevDsv);
                g_context->OMGetBlendState(&prevBlend, prevBlendFactor, &prevSampleMask);
                g_context->OMGetDepthStencilState(&prevDsState, &prevStencilRef);
                g_context->RSGetState(&prevRsState);

                D3D11_VIEWPORT vp{};
                vp.TopLeftX = static_cast<FLOAT>(hdr.PosX);
                vp.TopLeftY = static_cast<FLOAT>(hdr.PosY);
                vp.Width = static_cast<FLOAT>(hdr.Width);
                vp.Height = static_cast<FLOAT>(hdr.Height);
                vp.MaxDepth = 1.0f;

                g_context->OMSetRenderTargets(1, &g_rtv, nullptr);
                g_context->RSSetState(g_rasterizer);
                g_context->RSSetViewports(1, &vp);
                g_context->OMSetBlendState(g_blend, nullptr, 0xFFFFFFFF);
                g_context->OMSetDepthStencilState(g_depthStencil, 0);
                g_context->IASetInputLayout(nullptr);
                g_context->IASetPrimitiveTopology(D3D11_PRIMITIVE_TOPOLOGY_TRIANGLELIST);
                g_context->VSSetShader(g_vs, nullptr, 0);
                g_context->HSSetShader(nullptr, nullptr, 0);
                g_context->DSSetShader(nullptr, nullptr, 0);
                g_context->GSSetShader(nullptr, nullptr, 0);
                g_context->PSSetShader(g_ps, nullptr, 0);
                g_context->PSSetShaderResources(0, 1, &g_osdSrv);
                g_context->PSSetSamplers(0, 1, &g_sampler);
                g_context->Draw(3, 0);

                g_context->OMSetRenderTargets(1, &prevRtv, prevDsv);
                g_context->OMSetBlendState(prevBlend, prevBlendFactor, prevSampleMask);
                g_context->OMSetDepthStencilState(prevDsState, prevStencilRef);
                g_context->RSSetState(prevRsState);
                if (prevRtv) prevRtv->Release();
                if (prevDsv) prevDsv->Release();
                if (prevBlend) prevBlend->Release();
                if (prevDsState) prevDsState->Release();
                if (prevRsState) prevRsState->Release();
            }
        }
        g_inPresent = false;
    }

    static HRESULT STDMETHODCALLTYPE HookedPresent(IDXGISwapChain* swapChain, UINT syncInterval, UINT flags)
    {
        if (g_reader != nullptr)
        {
            g_reader->RecordPresentedFrame("DX11");
        }
        RenderOsd(swapChain);
        return g_origPresent != nullptr ? g_origPresent(swapChain, syncInterval, flags) : S_OK;
    }

    static HRESULT STDMETHODCALLTYPE HookedPresent1(IDXGISwapChain1* swapChain, UINT syncInterval, UINT flags, const DXGI_PRESENT_PARAMETERS* params)
    {
        if (g_reader != nullptr)
        {
            g_reader->RecordPresentedFrame("DX11");
        }
        RenderOsd(swapChain);
        return g_origPresent1 != nullptr ? g_origPresent1(swapChain, syncInterval, flags, params) : S_OK;
    }

    static HRESULT STDMETHODCALLTYPE HookedResizeBuffers(
        IDXGISwapChain* swapChain, UINT count, UINT w, UINT h, DXGI_FORMAT fmt, UINT flags)
    {
        {
            std::lock_guard<std::recursive_mutex> lock(g_mutex);
            ReleaseTargetResources();
        }
        return g_origResizeBuffers != nullptr ? g_origResizeBuffers(swapChain, count, w, h, fmt, flags) : S_OK;
    }

    void InitDx11Hooks(SharedMemReader* reader)
    {
        if (GetModuleHandleW(L"d3d11.dll") == nullptr || GetModuleHandleW(L"dxgi.dll") == nullptr)
        {
            return;
        }

        g_reader = reader;

        WNDCLASSEXW wc{ sizeof(WNDCLASSEXW), CS_CLASSDC, DefWindowProcW, 0, 0, GetModuleHandleW(nullptr), nullptr, nullptr, nullptr, nullptr, L"LT_DummyDX11", nullptr };
        RegisterClassExW(&wc);
        HWND hwnd = CreateWindowW(wc.lpszClassName, L"", WS_OVERLAPPEDWINDOW, 0, 0, 100, 100, nullptr, nullptr, wc.hInstance, nullptr);

        DXGI_SWAP_CHAIN_DESC sd{};
        sd.BufferCount = 1;
        sd.BufferDesc.Format = DXGI_FORMAT_R8G8B8A8_UNORM;
        sd.BufferUsage = DXGI_USAGE_RENDER_TARGET_OUTPUT;
        sd.OutputWindow = hwnd;
        sd.SampleDesc.Count = 1;
        sd.Windowed = TRUE;

        IDXGISwapChain* sc = nullptr;
        ID3D11Device* dev = nullptr;
        if (SUCCEEDED(D3D11CreateDeviceAndSwapChain(nullptr, D3D_DRIVER_TYPE_HARDWARE, nullptr, 0, nullptr, 0, D3D11_SDK_VERSION, &sd, &sc, &dev, nullptr, nullptr)))
        {
            void** vtable = *reinterpret_cast<void***>(sc);
            MH_CreateHook(vtable[8], &HookedPresent, reinterpret_cast<void**>(&g_origPresent));
            MH_CreateHook(vtable[13], &HookedResizeBuffers, reinterpret_cast<void**>(&g_origResizeBuffers));

            IDXGISwapChain1* sc1 = nullptr;
            if (SUCCEEDED(sc->QueryInterface(__uuidof(IDXGISwapChain1), reinterpret_cast<void**>(&sc1))))
            {
                void** vtable1 = *reinterpret_cast<void***>(sc1);
                MH_CreateHook(vtable1[22], &HookedPresent1, reinterpret_cast<void**>(&g_origPresent1));
                sc1->Release();
            }

            MH_EnableHook(MH_ALL_HOOKS);
            sc->Release();
            dev->Release();
        }
        else
        {
            WriteHookLog("ERROR", "Fullscreen OSD DX11 initialization failed");
        }

        DestroyWindow(hwnd);
        UnregisterClassW(wc.lpszClassName, wc.hInstance);
    }

    void ShutdownDx11Hooks()
    {
        std::lock_guard<std::recursive_mutex> lock(g_mutex);
        ReleaseAllResources();
        g_reader = nullptr;
    }
}
