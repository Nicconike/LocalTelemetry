cmake_minimum_required(VERSION 3.20)
project(LocalTelemetry.OsdHook LANGUAGES C CXX)

set(CMAKE_CXX_STANDARD 17)
set(CMAKE_CXX_STANDARD_REQUIRED ON)

include(FetchContent)
FetchContent_Declare(
    minhook
    GIT_REPOSITORY https://github.com/TsudaKageyu/minhook.git
    GIT_TAG        v1.3.3
)
FetchContent_MakeAvailable(minhook)

add_library(LocalTelemetry.OsdHook SHARED
    dllmain.cpp
    SharedMemReader.cpp
    Dx9OverlayRenderer.cpp
    Dx11OverlayRenderer.cpp
    Dx12OverlayRenderer.cpp
    OpenGlOverlayRenderer.cpp
    VulkanOverlayRenderer.cpp
    LocalTelemetry.OsdHook.def
    "${minhook_SOURCE_DIR}/src/buffer.c"
    "${minhook_SOURCE_DIR}/src/hook.c"
    "${minhook_SOURCE_DIR}/src/trampoline.c"
    "${minhook_SOURCE_DIR}/src/hde/hde64.c"
)

target_include_directories(LocalTelemetry.OsdHook PRIVATE
    "${minhook_SOURCE_DIR}/include"
)

target_link_libraries(LocalTelemetry.OsdHook PRIVATE
    d3d9
    d3d11
    d3d12
    dxgi
    d3dcompiler
    opengl32
)

set_target_properties(LocalTelemetry.OsdHook PROPERTIES
    OUTPUT_NAME "LocalTelemetry.OsdHook"
    PREFIX ""
)
