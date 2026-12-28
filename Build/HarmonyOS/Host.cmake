add_library(mxui_sample_host SHARED "${CMAKE_CURRENT_LIST_DIR}/../../Source/Shared/ProjectHarmonyOSHostShared/Native/mxui_host.cpp")
target_compile_definitions(mxui_sample_host PRIVATE
    MXUI_APP_LIBRARY="lib${MXUI_APP}.so"
    MXUI_LOG_TAG="${MXUI_TAG}")
target_link_libraries(mxui_sample_host PUBLIC
    libace_napi.z.so libace_ndk.z.so libhilog_ndk.z.so libuv.so dl)
