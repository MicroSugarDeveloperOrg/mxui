cmake_minimum_required(VERSION 3.5.0)
project(mxui_sample_host)
# The SDK build writes hap/mxui: App.cmake names the application library to load.
set(MXUI_HOST "${CMAKE_CURRENT_LIST_DIR}/../../../../mxui")
set(MXUI_TAG MxuiSingleProject)
include("${MXUI_HOST}/App.cmake")
include("${MXUI_HOST}/Build/HarmonyOS/Host.cmake")
