#include "OpenGlOverlayRenderer.h"
#include "HookLog.h"
#include <gl/GL.h>
#include <MinHook.h>
#include <mutex>
#include <cstring>

namespace LocalTelemetry::OsdHook
{
    using WglSwapBuffersFn = BOOL(WINAPI*)(HDC);
    static WglSwapBuffersFn g_origSwapBuffers = nullptr;
    static SharedMemReader* g_reader = nullptr;
    static std::recursive_mutex g_mutex;
    static thread_local bool g_inSwap = false;

    static constexpr GLenum GL_BGRA_EXT_VAL = 0x80E1;
    static constexpr GLenum GL_CLAMP_TO_EDGE_VAL = 0x812F;
    static constexpr GLenum GL_TEXTURE0_VAL = 0x84C0;
    static constexpr GLenum GL_ARRAY_BUFFER_VAL = 0x8892;
    static constexpr GLenum GL_STATIC_DRAW_VAL = 0x88E4;
    static constexpr GLenum GL_FRAGMENT_SHADER_VAL = 0x8B30;
    static constexpr GLenum GL_VERTEX_SHADER_VAL = 0x8B31;
    static constexpr GLenum GL_CURRENT_PROGRAM_VAL = 0x8B8D;
    static constexpr GLenum GL_ARRAY_BUFFER_BINDING_VAL = 0x8894;
    static constexpr GLenum GL_VERTEX_ARRAY_BINDING_VAL = 0x85B5;
    static constexpr GLenum GL_ACTIVE_TEXTURE_VAL = 0x84E0;

    using PfnGlCreateShader = GLuint(APIENTRY*)(GLenum);
    using PfnGlShaderSource = void(APIENTRY*)(GLuint, GLsizei, const char* const*, const GLint*);
    using PfnGlCompileShader = void(APIENTRY*)(GLuint);
    using PfnGlCreateProgram = GLuint(APIENTRY*)();
    using PfnGlAttachShader = void(APIENTRY*)(GLuint, GLuint);
    using PfnGlLinkProgram = void(APIENTRY*)(GLuint);
    using PfnGlDeleteShader = void(APIENTRY*)(GLuint);
    using PfnGlDeleteProgram = void(APIENTRY*)(GLuint);
    using PfnGlUseProgram = void(APIENTRY*)(GLuint);
    using PfnGlGenVertexArrays = void(APIENTRY*)(GLsizei, GLuint*);
    using PfnGlDeleteVertexArrays = void(APIENTRY*)(GLsizei, const GLuint*);
    using PfnGlBindVertexArray = void(APIENTRY*)(GLuint);
    using PfnGlGenBuffers = void(APIENTRY*)(GLsizei, GLuint*);
    using PfnGlDeleteBuffers = void(APIENTRY*)(GLsizei, const GLuint*);
    using PfnGlBindBuffer = void(APIENTRY*)(GLenum, GLuint);
    using PfnGlBufferData = void(APIENTRY*)(GLenum, ptrdiff_t, const void*, GLenum);
    using PfnGlEnableVertexAttribArray = void(APIENTRY*)(GLuint);
    using PfnGlVertexAttribPointer = void(APIENTRY*)(GLuint, GLint, GLenum, GLboolean, GLsizei, const void*);
    using PfnGlGetUniformLocation = GLint(APIENTRY*)(GLuint, const char*);
    using PfnGlUniform1i = void(APIENTRY*)(GLint, GLint);
    using PfnGlActiveTexture = void(APIENTRY*)(GLenum);

    static PfnGlCreateShader pGlCreateShader = nullptr;
    static PfnGlShaderSource pGlShaderSource = nullptr;
    static PfnGlCompileShader pGlCompileShader = nullptr;
    static PfnGlCreateProgram pGlCreateProgram = nullptr;
    static PfnGlAttachShader pGlAttachShader = nullptr;
    static PfnGlLinkProgram pGlLinkProgram = nullptr;
    static PfnGlDeleteShader pGlDeleteShader = nullptr;
    static PfnGlDeleteProgram pGlDeleteProgram = nullptr;
    static PfnGlUseProgram pGlUseProgram = nullptr;
    static PfnGlGenVertexArrays pGlGenVertexArrays = nullptr;
    static PfnGlDeleteVertexArrays pGlDeleteVertexArrays = nullptr;
    static PfnGlBindVertexArray pGlBindVertexArray = nullptr;
    static PfnGlGenBuffers pGlGenBuffers = nullptr;
    static PfnGlDeleteBuffers pGlDeleteBuffers = nullptr;
    static PfnGlBindBuffer pGlBindBuffer = nullptr;
    static PfnGlBufferData pGlBufferData = nullptr;
    static PfnGlEnableVertexAttribArray pGlEnableVertexAttribArray = nullptr;
    static PfnGlVertexAttribPointer pGlVertexAttribPointer = nullptr;
    static PfnGlGetUniformLocation pGlGetUniformLocation = nullptr;
    static PfnGlUniform1i pGlUniform1i = nullptr;
    static PfnGlActiveTexture pGlActiveTexture = nullptr;

    static HGLRC g_lastCtx = nullptr;
    static GLuint g_osdTex = 0;
    static GLuint g_program = 0;
    static GLuint g_vao = 0;
    static GLuint g_vbo = 0;
    static int32_t g_texW = 0;
    static int32_t g_texH = 0;
    static bool g_procsLoaded = false;
    static std::vector<uint8_t> g_pixels;

    static void LoadGlProcs()
    {
        if (g_procsLoaded)
        {
            return;
        }
        g_procsLoaded = true;
        pGlCreateShader = reinterpret_cast<PfnGlCreateShader>(wglGetProcAddress("glCreateShader"));
        pGlShaderSource = reinterpret_cast<PfnGlShaderSource>(wglGetProcAddress("glShaderSource"));
        pGlCompileShader = reinterpret_cast<PfnGlCompileShader>(wglGetProcAddress("glCompileShader"));
        pGlCreateProgram = reinterpret_cast<PfnGlCreateProgram>(wglGetProcAddress("glCreateProgram"));
        pGlAttachShader = reinterpret_cast<PfnGlAttachShader>(wglGetProcAddress("glAttachShader"));
        pGlLinkProgram = reinterpret_cast<PfnGlLinkProgram>(wglGetProcAddress("glLinkProgram"));
        pGlDeleteShader = reinterpret_cast<PfnGlDeleteShader>(wglGetProcAddress("glDeleteShader"));
        pGlDeleteProgram = reinterpret_cast<PfnGlDeleteProgram>(wglGetProcAddress("glDeleteProgram"));
        pGlUseProgram = reinterpret_cast<PfnGlUseProgram>(wglGetProcAddress("glUseProgram"));
        pGlGenVertexArrays = reinterpret_cast<PfnGlGenVertexArrays>(wglGetProcAddress("glGenVertexArrays"));
        pGlDeleteVertexArrays = reinterpret_cast<PfnGlDeleteVertexArrays>(wglGetProcAddress("glDeleteVertexArrays"));
        pGlBindVertexArray = reinterpret_cast<PfnGlBindVertexArray>(wglGetProcAddress("glBindVertexArray"));
        pGlGenBuffers = reinterpret_cast<PfnGlGenBuffers>(wglGetProcAddress("glGenBuffers"));
        pGlDeleteBuffers = reinterpret_cast<PfnGlDeleteBuffers>(wglGetProcAddress("glDeleteBuffers"));
        pGlBindBuffer = reinterpret_cast<PfnGlBindBuffer>(wglGetProcAddress("glBindBuffer"));
        pGlBufferData = reinterpret_cast<PfnGlBufferData>(wglGetProcAddress("glBufferData"));
        pGlEnableVertexAttribArray = reinterpret_cast<PfnGlEnableVertexAttribArray>(wglGetProcAddress("glEnableVertexAttribArray"));
        pGlVertexAttribPointer = reinterpret_cast<PfnGlVertexAttribPointer>(wglGetProcAddress("glVertexAttribPointer"));
        pGlGetUniformLocation = reinterpret_cast<PfnGlGetUniformLocation>(wglGetProcAddress("glGetUniformLocation"));
        pGlUniform1i = reinterpret_cast<PfnGlUniform1i>(wglGetProcAddress("glUniform1i"));
        pGlActiveTexture = reinterpret_cast<PfnGlActiveTexture>(wglGetProcAddress("glActiveTexture"));
    }

    static void ReleaseGlResources()
    {
        if (g_osdTex != 0)
        {
            glDeleteTextures(1, &g_osdTex);
            g_osdTex = 0;
        }
        if (g_vbo != 0 && pGlDeleteBuffers != nullptr)
        {
            pGlDeleteBuffers(1, &g_vbo);
            g_vbo = 0;
        }
        if (g_vao != 0 && pGlDeleteVertexArrays != nullptr)
        {
            pGlDeleteVertexArrays(1, &g_vao);
            g_vao = 0;
        }
        if (g_program != 0 && pGlDeleteProgram != nullptr)
        {
            pGlDeleteProgram(g_program);
            g_program = 0;
        }
        g_texW = 0;
        g_texH = 0;
    }

    static bool EnsureCorePipeline()
    {
        if (pGlCreateShader == nullptr || pGlUseProgram == nullptr || pGlGenVertexArrays == nullptr)
        {
            return false;
        }

        if (g_program == 0)
        {
            static constexpr const char* VsSrc = R"(
                #version 150
                in vec2 aPos;
                in vec2 aUv;
                out vec2 vUv;
                void main() {
                    vUv = aUv;
                    gl_Position = vec4(aPos, 0.0, 1.0);
                }
            )";
            static constexpr const char* FsSrc = R"(
                #version 150
                in vec2 vUv;
                uniform sampler2D uTex;
                out vec4 fragColor;
                void main() {
                    fragColor = texture(uTex, vUv);
                }
            )";

            GLuint vs = pGlCreateShader(GL_VERTEX_SHADER_VAL);
            pGlShaderSource(vs, 1, &VsSrc, nullptr);
            pGlCompileShader(vs);

            GLuint fs = pGlCreateShader(GL_FRAGMENT_SHADER_VAL);
            pGlShaderSource(fs, 1, &FsSrc, nullptr);
            pGlCompileShader(fs);

            g_program = pGlCreateProgram();
            pGlAttachShader(g_program, vs);
            pGlAttachShader(g_program, fs);
            pGlLinkProgram(g_program);
            pGlDeleteShader(vs);
            pGlDeleteShader(fs);

            static constexpr float QuadVerts[] = {
                -1.0f,  1.0f, 0.0f, 0.0f,
                 1.0f,  1.0f, 1.0f, 0.0f,
                -1.0f, -1.0f, 0.0f, 1.0f,
                 1.0f, -1.0f, 1.0f, 1.0f,
            };

            pGlGenVertexArrays(1, &g_vao);
            pGlBindVertexArray(g_vao);
            pGlGenBuffers(1, &g_vbo);
            pGlBindBuffer(GL_ARRAY_BUFFER_VAL, g_vbo);
            pGlBufferData(GL_ARRAY_BUFFER_VAL, sizeof(QuadVerts), QuadVerts, GL_STATIC_DRAW_VAL);
            pGlEnableVertexAttribArray(0);
            pGlVertexAttribPointer(0, 2, GL_FLOAT, GL_FALSE, 4 * sizeof(float), nullptr);
            pGlEnableVertexAttribArray(1);
            pGlVertexAttribPointer(1, 2, GL_FLOAT, GL_FALSE, 4 * sizeof(float), reinterpret_cast<void*>(2 * sizeof(float)));
        }

        return g_program != 0;
    }

    static void RenderOsdGl(HDC hdc)
    {
        if (g_inSwap || g_reader == nullptr || hdc == nullptr)
        {
            return;
        }
        HGLRC curCtx = wglGetCurrentContext();
        if (curCtx == nullptr)
        {
            return;
        }

        g_inSwap = true;
        g_reader->RecordPresentedFrame("OpenGL");

        {
            std::lock_guard<std::recursive_mutex> lock(g_mutex);
            OsdFrameHeader hdr{};
            bool updated = false;
            if (!g_reader->ReadLatestFrame(hdr, g_pixels, updated))
            {
                g_inSwap = false;
                return;
            }

            if (g_lastCtx != curCtx)
            {
                g_osdTex = 0;
                g_program = 0;
                g_vao = 0;
                g_vbo = 0;
                g_texW = 0;
                g_texH = 0;
                g_lastCtx = curCtx;
            }

            LoadGlProcs();

            GLint prevViewport[4]{};
            glGetIntegerv(GL_VIEWPORT, prevViewport);
            GLint prevTex = 0;
            glGetIntegerv(GL_TEXTURE_BINDING_2D, &prevTex);
            GLint prevActiveTex = GL_TEXTURE0_VAL;
            glGetIntegerv(GL_ACTIVE_TEXTURE_VAL, &prevActiveTex);
            GLboolean prevBlend = glIsEnabled(GL_BLEND);
            GLboolean prevDepth = glIsEnabled(GL_DEPTH_TEST);
            GLboolean prevCull = glIsEnabled(GL_CULL_FACE);
            GLboolean prevScissor = glIsEnabled(GL_SCISSOR_TEST);

            HWND hwnd = WindowFromDC(hdc);
            RECT rc{};
            int32_t targetH = prevViewport[3];
            if (hwnd != nullptr && GetClientRect(hwnd, &rc))
            {
                targetH = rc.bottom - rc.top;
            }

            if (pGlActiveTexture != nullptr)
            {
                pGlActiveTexture(GL_TEXTURE0_VAL);
            }

            if (g_osdTex == 0)
            {
                glGenTextures(1, &g_osdTex);
            }
            glBindTexture(GL_TEXTURE_2D, g_osdTex);
            if (g_texW != hdr.Width || g_texH != hdr.Height)
            {
                glTexParameteri(GL_TEXTURE_2D, GL_TEXTURE_MIN_FILTER, GL_LINEAR);
                glTexParameteri(GL_TEXTURE_2D, GL_TEXTURE_MAG_FILTER, GL_LINEAR);
                glTexParameteri(GL_TEXTURE_2D, GL_TEXTURE_WRAP_S, GL_CLAMP_TO_EDGE_VAL);
                glTexParameteri(GL_TEXTURE_2D, GL_TEXTURE_WRAP_T, GL_CLAMP_TO_EDGE_VAL);
                glTexImage2D(GL_TEXTURE_2D, 0, GL_RGBA8, hdr.Width, hdr.Height, 0, GL_BGRA_EXT_VAL, GL_UNSIGNED_BYTE, g_pixels.data());
                g_texW = hdr.Width;
                g_texH = hdr.Height;
            }
            else if (updated && !g_pixels.empty())
            {
                glTexSubImage2D(GL_TEXTURE_2D, 0, 0, 0, hdr.Width, hdr.Height, GL_BGRA_EXT_VAL, GL_UNSIGNED_BYTE, g_pixels.data());
            }

            const int32_t glY = targetH - hdr.PosY - hdr.Height;
            glViewport(hdr.PosX, glY, hdr.Width, hdr.Height);
            glEnable(GL_BLEND);
            glBlendFunc(GL_ONE, GL_ONE_MINUS_SRC_ALPHA);
            glDisable(GL_DEPTH_TEST);
            glDisable(GL_CULL_FACE);
            glDisable(GL_SCISSOR_TEST);

            GLint prevProg = 0;
            GLint prevVao = 0;
            GLint prevVbo = 0;
            glGetIntegerv(GL_CURRENT_PROGRAM_VAL, &prevProg);
            glGetIntegerv(GL_VERTEX_ARRAY_BINDING_VAL, &prevVao);
            glGetIntegerv(GL_ARRAY_BUFFER_BINDING_VAL, &prevVbo);

            if (EnsureCorePipeline())
            {
                pGlUseProgram(g_program);
                if (pGlGetUniformLocation != nullptr && pGlUniform1i != nullptr)
                {
                    pGlUniform1i(pGlGetUniformLocation(g_program, "uTex"), 0);
                }
                pGlBindVertexArray(g_vao);
                glDrawArrays(GL_TRIANGLE_STRIP, 0, 4);
            }

            if (pGlBindVertexArray != nullptr) pGlBindVertexArray(static_cast<GLuint>(prevVao));
            if (pGlBindBuffer != nullptr) pGlBindBuffer(GL_ARRAY_BUFFER_VAL, static_cast<GLuint>(prevVbo));
            if (pGlUseProgram != nullptr) pGlUseProgram(static_cast<GLuint>(prevProg));
            if (pGlActiveTexture != nullptr) pGlActiveTexture(static_cast<GLenum>(prevActiveTex));
            glBindTexture(GL_TEXTURE_2D, static_cast<GLuint>(prevTex));
            glViewport(prevViewport[0], prevViewport[1], prevViewport[2], prevViewport[3]);
            if (prevBlend) glEnable(GL_BLEND); else glDisable(GL_BLEND);
            if (prevDepth) glEnable(GL_DEPTH_TEST); else glDisable(GL_DEPTH_TEST);
            if (prevCull) glEnable(GL_CULL_FACE); else glDisable(GL_CULL_FACE);
            if (prevScissor) glEnable(GL_SCISSOR_TEST); else glDisable(GL_SCISSOR_TEST);
        }
        g_inSwap = false;
    }

    static BOOL WINAPI HookedWglSwapBuffers(HDC hdc)
    {
        RenderOsdGl(hdc);
        return g_origSwapBuffers != nullptr ? g_origSwapBuffers(hdc) : TRUE;
    }

    void InitOpenGlHooks(SharedMemReader* reader)
    {
        HMODULE glMod = GetModuleHandleW(L"opengl32.dll");
        if (glMod == nullptr)
        {
            return;
        }

        g_reader = reader;
        void* proc = reinterpret_cast<void*>(GetProcAddress(glMod, "wglSwapBuffers"));
        if (proc != nullptr)
        {
            MH_CreateHook(proc, &HookedWglSwapBuffers, reinterpret_cast<void**>(&g_origSwapBuffers));
            MH_EnableHook(proc);
        }
    }

    void ShutdownOpenGlHooks()
    {
        std::lock_guard<std::recursive_mutex> lock(g_mutex);
        ReleaseGlResources();
        g_lastCtx = nullptr;
        g_reader = nullptr;
    }
}
