#undef LOG_DOMAIN
#undef LOG_TAG
#define LOG_DOMAIN 0x0002
#define LOG_TAG MXUI_LOG_TAG
#include <hilog/log.h>

#include <arkui/native_node_napi.h>
#include <dlfcn.h>
#include <napi/native_api.h>
#include <pthread.h>
#include <stdlib.h>
#include <string.h>
#include <uv.h>

#include <mutex>
#include <queue>
#include <string>

#define MXUI_OHOS_ABI_VERSION 1

namespace {

struct MxuiOhosHostApiV1 {
    uint32_t abi_version;
    uint32_t struct_size;
    void (*post_to_ui_thread)(void (*callback)(void*), void* user_data);
    int32_t (*is_ui_thread)(void);
    int32_t (*set_window_system_bars)(int64_t, int32_t, int32_t, uint32_t, int32_t);
    int32_t (*get_window_avoid_area)(int64_t, int32_t*, int32_t*, int32_t*, int32_t*, int32_t*);
    int32_t (*get_window_metrics)(int64_t, int32_t*, int32_t*, float*);
    int32_t (*open_file_dialog_async)(int64_t, int32_t, const char*);
    int32_t (*show_message_box_async)(int64_t, const char*);
    int32_t (*external_open_uri)(const char*);
    int32_t (*get_system_config)(int32_t*, float*, char*, int32_t);
    void (*log_message)(int32_t level, const char* tag, const char* message);
};

struct MxuiOhosManagedCallbacksV1 {
    uint32_t abi_version;
    uint32_t struct_size;
    void (*on_window_stage_created)(int64_t, void*, int32_t, int32_t, float);
    void (*on_window_size_changed)(int64_t, int32_t, int32_t, float);
    void (*on_avoid_area_changed)(int64_t, int32_t, int32_t, int32_t, int32_t, int32_t);
    void (*on_window_focus_changed)(int64_t, int32_t);
    void (*on_window_stage_destroyed)(int64_t);
    void (*on_foreground)(void);
    void (*on_background)(void);
    void (*on_ability_destroyed)(void);
    void (*on_back_pressed)(int64_t, int32_t*);
    void (*on_config_changed)(int32_t, float, const char*);
    void (*on_async_result)(int64_t, int32_t, const char*);
};

using BootstrapFn = int32_t (*)(
    const MxuiOhosHostApiV1*,
    const char*,
    const char*,
    MxuiOhosManagedCallbacksV1*);

using ResourcesFn = void (*)(napi_env, napi_value);

struct UiWorkItem {
    void (*callback)(void*);
    void* user_data;
};

pthread_t g_ui_thread{};
bool g_ui_thread_set = false;
uv_async_t g_ui_async{};
bool g_ui_async_ready = false;
std::mutex g_ui_queue_mutex;
std::queue<UiWorkItem> g_ui_queue;
void* g_managed_lib = nullptr;
MxuiOhosManagedCallbacksV1 g_callbacks{};
// Logical single-window identity survives a recreated WindowStage.
int64_t MainWindow = 1;
bool g_attached = false;
int32_t g_width_px = 1280;
int32_t g_height_px = 2598;
float g_density = 3.0f;
int32_t g_color_mode = 1; // COLOR_MODE_LIGHT (0 = dark, 1 = light).
float g_font_scale = 1.0f;
std::string g_language;

void DrainUiQueue(uv_async_t*) {
    std::queue<UiWorkItem> batch;
    {
        std::lock_guard<std::mutex> lock(g_ui_queue_mutex);
        std::swap(batch, g_ui_queue);
    }
    while (!batch.empty()) {
        UiWorkItem item = batch.front();
        batch.pop();
        if (item.callback) item.callback(item.user_data);
    }
}

void PostToUiThread(void (*callback)(void*), void* user_data) {
    if (!callback) return;
    // Always queued, also on the UI thread: managed code splits long work into one slice per loop turn.
    {
        std::lock_guard<std::mutex> lock(g_ui_queue_mutex);
        g_ui_queue.push({callback, user_data});
    }
    if (g_ui_async_ready) uv_async_send(&g_ui_async);
}

int32_t IsUiThread() {
    return (g_ui_thread_set && pthread_equal(pthread_self(), g_ui_thread)) ? 1 : 0;
}

struct MxuiOhosExtApiV1 {
    uint32_t abi_version;
    uint32_t struct_size;
    int32_t (*clipboard_set_text)(const char* text_utf8);
    int32_t (*clipboard_get_text)(char* out_buf, int32_t capacity);
    int32_t (*web_command)(const char* kind, int64_t request_id, const char* payload_utf8);
};

using SetExtApiFn = void (*)(const MxuiOhosExtApiV1*);
using AccessibilityStateFn = void (*)(int32_t);
using WebEventFn = void (*)(const char* web_tag, const char* event_kind, const char* url);

napi_env g_host_env = nullptr;
napi_ref g_host_handler_ref = nullptr;
napi_ref g_host_string_handler_ref = nullptr;
AccessibilityStateFn g_accessibility_state = nullptr;
using DeviceFn = void (*)(int32_t, double, int32_t, int32_t, int32_t, int32_t);
// Files are URIs separated by line feeds, which a URI cannot contain.
using DropFn = int32_t (*)(int64_t, int32_t, double, double, const char*, const char*, const char*, int32_t);
DeviceFn g_device = nullptr;
DropFn g_drop = nullptr;
using WindowOpenedFn = int32_t (*)(int64_t, int64_t);
using WindowCloseFn = int32_t (*)(int64_t);
WindowOpenedFn g_window_opened = nullptr;
WindowCloseFn g_window_close = nullptr;
void (*g_window_blocked)(int64_t) = nullptr;
WebEventFn g_web_event_fn = nullptr;

// Calls from the event loop run outside any ArkTS callback, so nothing else releases their handles.
class HandleScope {
public:
    explicit HandleScope(napi_env env) : env_(env) {
        if (napi_open_handle_scope(env_, &scope_) != napi_ok) scope_ = nullptr;
    }
    ~HandleScope() {
        if (scope_) napi_close_handle_scope(env_, scope_);
    }
    HandleScope(const HandleScope&) = delete;
    HandleScope& operator=(const HandleScope&) = delete;

private:
    napi_env env_;
    napi_handle_scope scope_ = nullptr;
};

// An exception left pending makes every later call fail.
void ClearPendingException(napi_env env, const char* kind) {
    bool pending = false;
    napi_value error = nullptr;
    if (napi_is_exception_pending(env, &pending) != napi_ok || !pending) return;
    napi_get_and_clear_last_exception(env, &error);
    OH_LOG_Print(LOG_APP, LOG_ERROR, LOG_DOMAIN, LOG_TAG, "ArkTS host handler threw in %{public}s", kind ? kind : "");
}

int32_t InvokeArkTsHostBridge(const char* kind, int64_t request_id, int32_t mode, const char* payload) {
    if (!g_host_env || !g_host_handler_ref) return -1;
    if (!g_ui_thread_set || !pthread_equal(pthread_self(), g_ui_thread)) return -1;

    HandleScope scope(g_host_env);
    napi_value handler = nullptr;
    if (napi_get_reference_value(g_host_env, g_host_handler_ref, &handler) != napi_ok || !handler) return -1;

    napi_value argv[4]{};
    napi_create_string_utf8(g_host_env, kind ? kind : "", NAPI_AUTO_LENGTH, &argv[0]);
    napi_create_double(g_host_env, static_cast<double>(request_id), &argv[1]);
    napi_create_int32(g_host_env, mode, &argv[2]);
    napi_create_string_utf8(g_host_env, payload ? payload : "", NAPI_AUTO_LENGTH, &argv[3]);

    napi_value result = nullptr;
    if (napi_call_function(g_host_env, nullptr, handler, 4, argv, &result) != napi_ok) {
        ClearPendingException(g_host_env, kind);
        return -1;
    }
    int32_t rc = 0;
    if (result) napi_get_value_int32(g_host_env, result, &rc);
    return rc;
}

std::string ReadStringArg(napi_env env, napi_value value);

std::string InvokeArkTsStringBridge(const char* kind, const char* payload) {
    if (!g_host_env || !g_host_string_handler_ref) return {};
    if (!g_ui_thread_set || !pthread_equal(pthread_self(), g_ui_thread)) return {};

    HandleScope scope(g_host_env);
    napi_value handler = nullptr;
    if (napi_get_reference_value(g_host_env, g_host_string_handler_ref, &handler) != napi_ok || !handler) return {};

    napi_value argv[2]{};
    napi_create_string_utf8(g_host_env, kind ? kind : "", NAPI_AUTO_LENGTH, &argv[0]);
    napi_create_string_utf8(g_host_env, payload ? payload : "", NAPI_AUTO_LENGTH, &argv[1]);

    napi_value result = nullptr;
    if (napi_call_function(g_host_env, nullptr, handler, 2, argv, &result) != napi_ok || !result) {
        ClearPendingException(g_host_env, kind);
        return {};
    }
    return ReadStringArg(g_host_env, result);
}

int32_t ExtClipboardSet(const char* text_utf8) {
    return InvokeArkTsHostBridge("clipboardSet", 0, 0, text_utf8 ? text_utf8 : "");
}

int32_t ExtClipboardGet(char* out_buf, int32_t capacity) {
    if (!out_buf || capacity <= 0) return -1;
    std::string text = InvokeArkTsStringBridge("clipboardGet", "");
    int32_t copy_len = static_cast<int32_t>(text.size() < static_cast<size_t>(capacity - 1) ? text.size() : static_cast<size_t>(capacity - 1));
    memcpy(out_buf, text.data(), copy_len);
    out_buf[copy_len] = '\0';
    return copy_len;
}

int32_t ExtWebCommand(const char* kind, int64_t request_id, const char* payload_utf8) {
    return InvokeArkTsHostBridge(kind ? kind : "", request_id, 0, payload_utf8 ? payload_utf8 : "");
}

MxuiOhosExtApiV1 g_ext_api{
    MXUI_OHOS_ABI_VERSION,
    sizeof(MxuiOhosExtApiV1),
    ExtClipboardSet,
    ExtClipboardGet,
    ExtWebCommand,
};

int32_t StubIntZero() { return 0; }
int32_t HostSetSystemBars(int64_t window_id, int32_t auto_safe, int32_t has_color, uint32_t argb, int32_t light_icons) {
    std::string payload = std::to_string(auto_safe) + "," + std::to_string(has_color) + "," +
        std::to_string(argb) + "," + std::to_string(light_icons);
    return InvokeArkTsHostBridge("systemBars", window_id, has_color, payload.c_str());
}
int32_t StubGetAvoidArea(int64_t, int32_t* l, int32_t* t, int32_t* r, int32_t* b, int32_t* k) {
    if (l) *l = 0;
    if (t) *t = 0;
    if (r) *r = 0;
    if (b) *b = 0;
    if (k) *k = 0;
    return 0;
}
int32_t StubGetMetrics(int64_t, int32_t* w, int32_t* h, float* d) {
    if (w) *w = g_width_px;
    if (h) *h = g_height_px;
    if (d) *d = g_density;
    return 0;
}
int32_t HostOpenFileDialog(int64_t request_id, int32_t mode, const char* payload_json) {
    return InvokeArkTsHostBridge("fileDialog", request_id, mode, payload_json);
}
int32_t HostShowMessageBox(int64_t request_id, const char* payload_json) {
    return InvokeArkTsHostBridge("messageBox", request_id, 0, payload_json);
}
int32_t HostExternalOpenUri(const char* uri) {
    return InvokeArkTsHostBridge("openUri", 0, 0, uri);
}
int32_t HostGetConfig(int32_t* cm, float* fs, char* buf, int32_t len) {
    if (cm) *cm = g_color_mode;
    if (fs) *fs = g_font_scale;
    if (buf && len > 0) {
        size_t copy_len = g_language.size() < static_cast<size_t>(len - 1) ? g_language.size() : static_cast<size_t>(len - 1);
        if (copy_len > 0) memcpy(buf, g_language.data(), copy_len);
        buf[copy_len] = '\0';
    }
    return 0;
}

void LogMessage(int32_t level, const char* tag, const char* message) {
    const char* safe_tag = tag ? tag : LOG_TAG;
    const char* safe_msg = message ? message : "";
    if (level >= 3) {
        OH_LOG_Print(LOG_APP, LOG_ERROR, LOG_DOMAIN, safe_tag, "%{public}s", safe_msg);
    } else if (level == 2) {
        OH_LOG_Print(LOG_APP, LOG_WARN, LOG_DOMAIN, safe_tag, "%{public}s", safe_msg);
    } else {
        OH_LOG_Print(LOG_APP, LOG_INFO, LOG_DOMAIN, safe_tag, "%{public}s", safe_msg);
    }
}

MxuiOhosHostApiV1 g_host_api{
    MXUI_OHOS_ABI_VERSION,
    sizeof(MxuiOhosHostApiV1),
    PostToUiThread,
    IsUiThread,
    HostSetSystemBars,
    StubGetAvoidArea,
    StubGetMetrics,
    HostOpenFileDialog,
    HostShowMessageBox,
    HostExternalOpenUri,
    HostGetConfig,
    LogMessage,
};

std::string ReadStringArg(napi_env env, napi_value value) {
    size_t len = 0;
    if (napi_get_value_string_utf8(env, value, nullptr, 0, &len) != napi_ok) return {};
    std::string out(len, '\0');
    napi_get_value_string_utf8(env, value, out.data(), len + 1, &len);
    return out;
}

napi_value NapiBootstrap(napi_env env, napi_callback_info info) {
    size_t argc = 3;
    napi_value args[3]{};
    napi_get_cb_info(env, info, &argc, args, nullptr, nullptr);
    std::string temp_dir = argc >= 1 ? ReadStringArg(env, args[0]) : "";
    std::string files_dir = argc >= 2 ? ReadStringArg(env, args[1]) : "";

    if (!temp_dir.empty()) setenv("TMPDIR", temp_dir.c_str(), 1);
    if (!files_dir.empty()) setenv("HOME", files_dir.c_str(), 1);
    // The system root certificates, for HTTPS requests of .NET. An application may have set its own.
    setenv("SSL_CERT_DIR", "/etc/security/certificates:/etc/ssl/certs", 0);

    g_ui_thread = pthread_self();
    g_ui_thread_set = true;

    uv_loop_t* loop = nullptr;
    if (napi_get_uv_event_loop(env, &loop) == napi_ok && loop && !g_ui_async_ready) {
        if (uv_async_init(loop, &g_ui_async, DrainUiQueue) == 0) {
            g_ui_async_ready = true;
        } else {
            OH_LOG_Print(LOG_APP, LOG_ERROR, LOG_DOMAIN, LOG_TAG, "The UI queue could not join the event loop");
        }
    }

    int32_t rc = -100;
    if (!g_managed_lib) {
        g_managed_lib = dlopen(MXUI_APP_LIBRARY, RTLD_NOW | RTLD_LOCAL);
    }
    if (!g_managed_lib) {
        OH_LOG_Print(LOG_APP, LOG_ERROR, LOG_DOMAIN, LOG_TAG,
            "dlopen " MXUI_APP_LIBRARY " failed: %{public}s", dlerror());
        rc = -101;
    } else {
        auto fn = reinterpret_cast<BootstrapFn>(dlsym(g_managed_lib, "mxui_ohos_bootstrap"));
        if (!fn) {
            OH_LOG_Print(LOG_APP, LOG_ERROR, LOG_DOMAIN, LOG_TAG, "dlsym mxui_ohos_bootstrap failed");
            rc = -102;
        } else {
            // Managed code opens the files of the rawfile folder itself.
            auto resources = reinterpret_cast<ResourcesFn>(dlsym(g_managed_lib, "mxui_ohos_resources"));
            if (resources && argc >= 3) resources(env, args[2]);
            g_callbacks = {};
            g_callbacks.abi_version = MXUI_OHOS_ABI_VERSION;
            g_callbacks.struct_size = sizeof(MxuiOhosManagedCallbacksV1);
            rc = fn(&g_host_api, temp_dir.c_str(), files_dir.c_str(), &g_callbacks);
            auto setExtFn = reinterpret_cast<SetExtApiFn>(dlsym(g_managed_lib, "mxui_ohos_set_ext_api"));
            if (setExtFn) setExtFn(&g_ext_api);
            g_device = reinterpret_cast<DeviceFn>(dlsym(g_managed_lib, "mxui_ohos_device"));
            g_drop = reinterpret_cast<DropFn>(dlsym(g_managed_lib, "mxui_ohos_drop"));
            g_window_opened = reinterpret_cast<WindowOpenedFn>(dlsym(g_managed_lib, "mxui_ohos_window_opened"));
            g_window_close = reinterpret_cast<WindowCloseFn>(dlsym(g_managed_lib, "mxui_ohos_window_close_requested"));
            g_window_blocked = reinterpret_cast<void (*)(int64_t)>(dlsym(g_managed_lib, "mxui_ohos_window_blocked_input"));
            g_accessibility_state = reinterpret_cast<AccessibilityStateFn>(dlsym(g_managed_lib, "mxui_ohos_accessibility_state"));
            g_web_event_fn = reinterpret_cast<WebEventFn>(dlsym(g_managed_lib, "mxui_ohos_web_event"));
        }
    }

    napi_value result = nullptr;
    napi_create_int32(env, rc, &result);
    return result;
}

napi_value NapiAttachNodeContent(napi_env env, napi_callback_info info) {
    size_t argc = 5;
    napi_value args[5]{};
    napi_get_cb_info(env, info, &argc, args, nullptr, nullptr);
    int32_t rc = -1;
    if (argc >= 1 && g_callbacks.on_window_stage_created) {
        ArkUI_NodeContentHandle content = nullptr;
        rc = OH_ArkUI_GetNodeContentFromNapiValue(env, args[0], &content);
        if (rc == 0 && content) {
            if (argc >= 2) napi_get_value_int32(env, args[1], &g_width_px);
            if (argc >= 3) napi_get_value_int32(env, args[2], &g_height_px);
            double d = g_density;
            if (argc >= 4) {
                napi_get_value_double(env, args[3], &d);
                if (d > 0) g_density = static_cast<float>(d);
            }
            if (argc >= 5) napi_get_value_int64(env, args[4], &MainWindow);
            g_attached = true;
            g_callbacks.on_window_stage_created(MainWindow, content, g_width_px, g_height_px, g_density);
        }
    }
    napi_value result = nullptr;
    napi_create_int32(env, rc, &result);
    return result;
}

// Optional trailing argument of the window notifications; the main window omits it.
int64_t WindowArg(napi_env env, size_t argc, const napi_value* args, size_t index) {
    int64_t id = 0;
    return argc > index && napi_get_value_int64(env, args[index], &id) == napi_ok && id > 0 ? id : MainWindow;
}

// Page of a sub-window: (content, width, height, density, id, token). An id of zero reports a failed creation.
napi_value NapiAttachWindow(napi_env env, napi_callback_info info) {
    size_t argc = 6;
    napi_value args[6]{};
    napi_get_cb_info(env, info, &argc, args, nullptr, nullptr);
    int32_t width = 0, height = 0;
    double density = 0;
    int64_t id = 0, token = 0;
    bool accepted = false;
    if (argc == 6 && g_window_opened && g_callbacks.on_window_stage_created &&
        napi_get_value_int32(env, args[1], &width) == napi_ok && napi_get_value_int32(env, args[2], &height) == napi_ok &&
        napi_get_value_double(env, args[3], &density) == napi_ok && napi_get_value_int64(env, args[4], &id) == napi_ok &&
        napi_get_value_int64(env, args[5], &token) == napi_ok) {
        ArkUI_NodeContentHandle content = nullptr;
        if (id <= 0 || OH_ArkUI_GetNodeContentFromNapiValue(env, args[0], &content) != 0) content = nullptr;
        accepted = g_window_opened(token, content ? id : 0) != 0;
        if (accepted) g_callbacks.on_window_stage_created(id, content, width, height, static_cast<float>(density));
    }
    napi_value result{};
    napi_get_boolean(env, accepted, &result);
    return result;
}

napi_value NapiDestroyWindow(napi_env env, napi_callback_info info) {
    size_t argc = 1;
    napi_value value{};
    int64_t id = 0;
    napi_get_cb_info(env, info, &argc, &value, nullptr, nullptr);
    if (argc && napi_get_value_int64(env, value, &id) == napi_ok && id != MainWindow && g_callbacks.on_window_stage_destroyed)
        g_callbacks.on_window_stage_destroyed(id);
    return nullptr;
}

napi_value NapiCloseRequested(napi_env env, napi_callback_info info) {
    size_t argc = 1;
    napi_value value{};
    int64_t id = 0;
    napi_get_cb_info(env, info, &argc, &value, nullptr, nullptr);
    bool allowed = !argc || napi_get_value_int64(env, value, &id) != napi_ok || !g_window_close || g_window_close(id) != 0;
    napi_value result{};
    napi_get_boolean(env, allowed, &result);
    return result;
}

napi_value NapiBlockedInput(napi_env env, napi_callback_info info) {
    size_t argc = 1;
    napi_value value{};
    int64_t id = 0;
    napi_get_cb_info(env, info, &argc, &value, nullptr, nullptr);
    if (argc && napi_get_value_int64(env, value, &id) == napi_ok && g_window_blocked) g_window_blocked(id);
    return nullptr;
}

napi_value NapiForeground(napi_env, napi_callback_info) {
    if (g_callbacks.on_foreground) g_callbacks.on_foreground();
    return nullptr;
}

napi_value NapiBackground(napi_env, napi_callback_info) {
    if (g_callbacks.on_background) g_callbacks.on_background();
    return nullptr;
}

napi_value NapiUpdateAccessibility(napi_env env, napi_callback_info info) {
    size_t count = 1;
    napi_value value{};
    bool enabled = false;
    napi_get_cb_info(env, info, &count, &value, nullptr, nullptr);
    if (g_attached && g_accessibility_state && count && napi_get_value_bool(env, value, &enabled) == napi_ok)
        g_accessibility_state(enabled);
    return nullptr;
}

napi_value NapiUpdateFocus(napi_env env, napi_callback_info info) {
    size_t count = 2;
    napi_value args[2]{};
    bool focused = false;
    napi_get_cb_info(env, info, &count, args, nullptr, nullptr);
    if (g_attached && count && napi_get_value_bool(env, args[0], &focused) == napi_ok &&
        g_callbacks.on_window_focus_changed)
        g_callbacks.on_window_focus_changed(WindowArg(env, count, args, 1), focused);
    return nullptr;
}

napi_value NapiUpdateWindowSize(napi_env env, napi_callback_info info) {
    size_t count = 4;
    napi_value args[4]{};
    napi_get_cb_info(env, info, &count, args, nullptr, nullptr);
    int32_t width, height;
    double density;
    if (!g_attached || count < 3 || napi_get_value_int32(env, args[0], &width) != napi_ok ||
        napi_get_value_int32(env, args[1], &height) != napi_ok ||
        napi_get_value_double(env, args[2], &density) != napi_ok || density <= 0) return nullptr;
    int64_t id = WindowArg(env, count, args, 3);
    if (id == MainWindow) {
        g_width_px = width;
        g_height_px = height;
        g_density = static_cast<float>(density);
    }
    if (g_callbacks.on_window_size_changed)
        g_callbacks.on_window_size_changed(id, width, height, static_cast<float>(density));
    return nullptr;
}

napi_value NapiBackPressed(napi_env env, napi_callback_info info) {
    size_t argc = 1;
    napi_value args[1]{};
    napi_get_cb_info(env, info, &argc, args, nullptr, nullptr);
    int32_t handled = 0;
    if (g_attached && g_callbacks.on_back_pressed)
        g_callbacks.on_back_pressed(WindowArg(env, argc, args, 0), &handled);
    napi_value result{};
    napi_get_boolean(env, handled != 0, &result);
    return result;
}

napi_value NapiDestroyStage(napi_env, napi_callback_info) {
    if (g_host_handler_ref) napi_delete_reference(g_host_env, g_host_handler_ref);
    if (g_host_string_handler_ref) napi_delete_reference(g_host_env, g_host_string_handler_ref);
    g_host_handler_ref = g_host_string_handler_ref = nullptr;
    g_host_env = nullptr;
    bool attached = g_attached;
    g_attached = false;
    if (attached && g_callbacks.on_window_stage_destroyed)
        g_callbacks.on_window_stage_destroyed(MainWindow);
    return nullptr;
}

napi_value NapiDestroyAbility(napi_env env, napi_callback_info info) {
    NapiDestroyStage(env, info);
    auto destroy = g_callbacks.on_ability_destroyed;
    g_callbacks = {};
    g_accessibility_state = nullptr;
    g_web_event_fn = nullptr;
    if (destroy) destroy();
    return nullptr;
}

napi_value NapiDevice(napi_env env, napi_callback_info info) {
    size_t argc = 6;
    napi_value args[6]{};
    napi_get_cb_info(env, info, &argc, args, nullptr, nullptr);
    int32_t form = 0, fold = 0, motion = -1, keyboard = -1;
    double width = 0;
    bool pointer = false;
    if (g_device && argc == 6 && napi_get_value_int32(env, args[0], &form) == napi_ok &&
        napi_get_value_double(env, args[1], &width) == napi_ok &&
        napi_get_value_int32(env, args[2], &fold) == napi_ok &&
        napi_get_value_bool(env, args[3], &pointer) == napi_ok &&
        napi_get_value_int32(env, args[4], &motion) == napi_ok &&
        napi_get_value_int32(env, args[5], &keyboard) == napi_ok)
        g_device(form, width, fold, pointer, motion, keyboard);
    return nullptr;
}

napi_value NapiDrop(napi_env env, napi_callback_info info) {
    size_t argc = 8;
    napi_value args[8]{};
    napi_get_cb_info(env, info, &argc, args, nullptr, nullptr);
    int32_t phase = 0, modifiers = 0;
    double x = 0, y = 0;
    bool accepted = false;
    if (g_drop && argc >= 7 && napi_get_value_int32(env, args[0], &phase) == napi_ok &&
        napi_get_value_int32(env, args[6], &modifiers) == napi_ok &&
        napi_get_value_double(env, args[1], &x) == napi_ok && napi_get_value_double(env, args[2], &y) == napi_ok) {
        auto text = ReadStringArg(env, args[3]);
        auto html = ReadStringArg(env, args[4]);
        auto files = ReadStringArg(env, args[5]);
        accepted = g_drop(WindowArg(env, argc, args, 7), phase, x, y, text.c_str(), html.c_str(), files.c_str(), modifiers) != 0;
    }
    napi_value result = nullptr;
    napi_get_boolean(env, accepted, &result);
    return result;
}

napi_value NapiUpdateConfig(napi_env env, napi_callback_info info) {
    size_t argc = 3;
    napi_value args[3]{};
    napi_get_cb_info(env, info, &argc, args, nullptr, nullptr);
    int32_t color_mode = 1;
    double font_scale = 1.0;
    if (argc >= 1) napi_get_value_int32(env, args[0], &color_mode);
    if (argc >= 2) napi_get_value_double(env, args[1], &font_scale);
    std::string lang = argc >= 3 ? ReadStringArg(env, args[2]) : "";

    if (color_mode == 0 || color_mode == 1) {
        g_color_mode = color_mode;
    }
    if (font_scale > 0.0) {
        g_font_scale = static_cast<float>(font_scale);
    }
    g_language = lang;

    if (g_callbacks.on_config_changed) {
        // 2 and 3 are the modes of the system itself; managed code tells them from the ones of the application.
        const bool of_system = color_mode == 2 || color_mode == 3;
        g_callbacks.on_config_changed(of_system ? color_mode : g_color_mode, g_font_scale, g_language.c_str());
    }
    return nullptr;
}

napi_value NapiUpdateAvoidArea(napi_env env, napi_callback_info info) {
    size_t argc = 6;
    napi_value args[6]{};
    napi_get_cb_info(env, info, &argc, args, nullptr, nullptr);
    int32_t l = 0, t = 0, r = 0, b = 0, ime = 0;
    if (argc >= 1) napi_get_value_int32(env, args[0], &l);
    if (argc >= 2) napi_get_value_int32(env, args[1], &t);
    if (argc >= 3) napi_get_value_int32(env, args[2], &r);
    if (argc >= 4) napi_get_value_int32(env, args[3], &b);
    if (argc >= 5) napi_get_value_int32(env, args[4], &ime);
    if (g_attached && g_callbacks.on_avoid_area_changed) {
        g_callbacks.on_avoid_area_changed(WindowArg(env, argc, args, 5), l, t, r, b, ime);
    }
    return nullptr;
}

napi_value NapiSetHostBridgeHandler(napi_env env, napi_callback_info info) {
    size_t argc = 1;
    napi_value args[1]{};
    napi_get_cb_info(env, info, &argc, args, nullptr, nullptr);
    if (g_host_handler_ref && g_host_env) {
        napi_delete_reference(g_host_env, g_host_handler_ref);
        g_host_handler_ref = nullptr;
    }
    if (argc >= 1) {
        g_host_env = env;
        napi_create_reference(env, args[0], 1, &g_host_handler_ref);
    }
    return nullptr;
}

napi_value NapiResolveAsyncResult(napi_env env, napi_callback_info info) {
    size_t argc = 3;
    napi_value args[3]{};
    napi_get_cb_info(env, info, &argc, args, nullptr, nullptr);
    double req_id = 0;
    int32_t status = -1;
    if (argc >= 1) napi_get_value_double(env, args[0], &req_id);
    if (argc >= 2) napi_get_value_int32(env, args[1], &status);
    std::string payload = argc >= 3 ? ReadStringArg(env, args[2]) : "";
    if (g_callbacks.on_async_result) {
        g_callbacks.on_async_result(static_cast<int64_t>(req_id), status, payload.c_str());
    }
    return nullptr;
}

napi_value NapiSetHostStringHandler(napi_env env, napi_callback_info info) {
    size_t argc = 1;
    napi_value args[1]{};
    napi_get_cb_info(env, info, &argc, args, nullptr, nullptr);
    if (g_host_string_handler_ref && g_host_env) {
        napi_delete_reference(g_host_env, g_host_string_handler_ref);
        g_host_string_handler_ref = nullptr;
    }
    if (argc >= 1) {
        g_host_env = env;
        napi_create_reference(env, args[0], 1, &g_host_string_handler_ref);
    }
    return nullptr;
}

napi_value NapiNotifyWebEvent(napi_env env, napi_callback_info info) {
    size_t argc = 3;
    napi_value args[3]{};
    napi_get_cb_info(env, info, &argc, args, nullptr, nullptr);
    std::string tag = argc >= 1 ? ReadStringArg(env, args[0]) : "";
    std::string kind = argc >= 2 ? ReadStringArg(env, args[1]) : "";
    std::string url = argc >= 3 ? ReadStringArg(env, args[2]) : "";
    if (g_web_event_fn) {
        g_web_event_fn(tag.c_str(), kind.c_str(), url.c_str());
    }
    return nullptr;
}

napi_value Init(napi_env env, napi_value exports) {
    napi_property_descriptor desc[] = {
        {"bootstrap", nullptr, NapiBootstrap, nullptr, nullptr, nullptr, napi_default, nullptr},
        {"attachNodeContent", nullptr, NapiAttachNodeContent, nullptr, nullptr, nullptr, napi_default, nullptr},
        {"foreground", nullptr, NapiForeground, nullptr, nullptr, nullptr, napi_default, nullptr},
        {"background", nullptr, NapiBackground, nullptr, nullptr, nullptr, napi_default, nullptr},
        {"updateWindowSize", nullptr, NapiUpdateWindowSize, nullptr, nullptr, nullptr, napi_default, nullptr},
        {"updateAccessibility", nullptr, NapiUpdateAccessibility, nullptr, nullptr, nullptr, napi_default, nullptr},
        {"updateFocus", nullptr, NapiUpdateFocus, nullptr, nullptr, nullptr, napi_default, nullptr},
        {"backPressed", nullptr, NapiBackPressed, nullptr, nullptr, nullptr, napi_default, nullptr},
        {"destroyStage", nullptr, NapiDestroyStage, nullptr, nullptr, nullptr, napi_default, nullptr},
        {"destroyAbility", nullptr, NapiDestroyAbility, nullptr, nullptr, nullptr, napi_default, nullptr},
        {"updateDevice", nullptr, NapiDevice, nullptr, nullptr, nullptr, napi_default, nullptr},
        {"attachWindow", nullptr, NapiAttachWindow, nullptr, nullptr, nullptr, napi_default, nullptr},
        {"destroyWindow", nullptr, NapiDestroyWindow, nullptr, nullptr, nullptr, napi_default, nullptr},
        {"closeRequested", nullptr, NapiCloseRequested, nullptr, nullptr, nullptr, napi_default, nullptr},
        {"blockedInput", nullptr, NapiBlockedInput, nullptr, nullptr, nullptr, napi_default, nullptr},
        {"routeDrop", nullptr, NapiDrop, nullptr, nullptr, nullptr, napi_default, nullptr},
        {"updateConfig", nullptr, NapiUpdateConfig, nullptr, nullptr, nullptr, napi_default, nullptr},
        {"updateAvoidArea", nullptr, NapiUpdateAvoidArea, nullptr, nullptr, nullptr, napi_default, nullptr},
        {"setHostBridgeHandler", nullptr, NapiSetHostBridgeHandler, nullptr, nullptr, nullptr, napi_default, nullptr},
        {"setHostStringHandler", nullptr, NapiSetHostStringHandler, nullptr, nullptr, nullptr, napi_default, nullptr},
        {"resolveAsyncResult", nullptr, NapiResolveAsyncResult, nullptr, nullptr, nullptr, napi_default, nullptr},
        {"notifyWebEvent", nullptr, NapiNotifyWebEvent, nullptr, nullptr, nullptr, napi_default, nullptr},
    };
    napi_define_properties(env, exports, sizeof(desc) / sizeof(desc[0]), desc);

    return exports;
}

napi_module g_module = {
    1,
    0,
    nullptr,
    Init,
    "mxui_sample_host",
    nullptr,
    {0},
};

} // namespace

extern "C" __attribute__((constructor)) void RegisterMxuiSampleHost() {
    napi_module_register(&g_module);
}
