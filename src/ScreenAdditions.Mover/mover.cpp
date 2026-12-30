// Yönetici yetkisiyle çalışan pencereleri taşıyan yardımcı. Yetkili çalıştığı için bilerek küçüktür: dosya okumaz,
// kanal açmaz, yalnızca pencere taşır. Program Files altından, zamanlanmış görev aracılığıyla ve işi bitince kapanarak çalışır.
//
//   move <x> <y> <pencere>[,<pencere>...]   pencereleri (x,y) noktasının bulunduğu ekrana taşır
//   install <kullanıcı SID>                 yardımcıyı kurar (UAC onayı ister)
//   uninstall <kullanıcı SID>               kurulumu kaldırır
#define NOMINMAX
#include <windows.h>
#include <comdef.h>
#include <dwmapi.h>
#include <sddl.h>
#include <shellscalingapi.h>
#include <shlobj.h>
#include <taskschd.h>

#include <algorithm>
#include <cmath>
#include <string>
#include <vector>

namespace {

constexpr wchar_t FolderName[] = L"WindowsScreenAdditions";
constexpr wchar_t ExeName[] = L"ScreenAdditions.Mover.exe";

// ---- Taşıma. PlacementCalculator.cs ve WindowMover.cs ile aynı davranmalı; ortak testler ikisini de sınar. ----

int Width(RECT const& r) { return r.right - r.left; }
int Height(RECT const& r) { return r.bottom - r.top; }
int Round(double value) { return static_cast<int>(std::lround(value)); }
int Fit(int start, int length, int min, int max) { return std::max(min, std::min(start, max - length)); }

struct Screen { RECT bounds, work; double scale; };

bool ReadScreen(HMONITOR monitor, Screen& screen) {
    MONITORINFO info{sizeof info};
    if (!GetMonitorInfoW(monitor, &info)) return false;
    UINT x = 96, y = 96;
    GetDpiForMonitor(monitor, MDT_EFFECTIVE_DPI, &x, &y);
    screen = {info.rcMonitor, info.rcWork, x / 96.0};
    return true;
}

RECT Outer(HWND window) { RECT r{}; GetWindowRect(window, &r); return r; }
RECT Visible(HWND window) {
    RECT r{};
    return SUCCEEDED(DwmGetWindowAttribute(window, DWMWA_EXTENDED_FRAME_BOUNDS, &r, sizeof r)) ? r : Outer(window);
}

RECT Map(RECT const& window, Screen const& from, Screen const& to, bool resizable) {
    if (EqualRect(&window, &from.bounds)) return to.bounds;
    double scaleX = static_cast<double>(Width(to.work)) / Width(from.work);
    double scaleY = static_cast<double>(Height(to.work)) / Height(from.work);
    int width = resizable ? std::min(Round(Width(window) * scaleX), Width(to.work)) : Round(Width(window) * to.scale / from.scale);
    int height = resizable ? std::min(Round(Height(window) * scaleY), Height(to.work)) : Round(Height(window) * to.scale / from.scale);
    int left = Fit(to.work.left + Round((window.left - from.work.left) * scaleX), width, to.work.left, to.work.right);
    int top = Fit(to.work.top + Round((window.top - from.work.top) * scaleY), height, to.work.top, to.work.bottom);
    return {left, top, left + width, top + height};
}

void Place(HWND window, RECT const& visible, bool resizable) {
    RECT outer = Outer(window), inner = Visible(window);
    SetWindowPos(window, nullptr, visible.left - (inner.left - outer.left), visible.top - (inner.top - outer.top),
                 Width(visible) + Width(outer) - Width(inner), Height(visible) + Height(outer) - Height(inner),
                 SWP_NOZORDER | SWP_NOACTIVATE | (resizable ? 0 : SWP_NOSIZE));
}

void KeepInside(HWND window, RECT const& area) {
    RECT visible = Visible(window), outer = Outer(window);
    int dx = Fit(visible.left, Width(visible), area.left, area.right) - visible.left;
    int dy = Fit(visible.top, Height(visible), area.top, area.bottom) - visible.top;
    if (dx || dy) SetWindowPos(window, nullptr, outer.left + dx, outer.top + dy, 0, 0, SWP_NOSIZE | SWP_NOZORDER | SWP_NOACTIVATE);
}

bool Move(HWND window, HMONITOR target) {
    DWORD_PTR ignored;
    Screen from, to;
    if (!IsWindow(window) || !SendMessageTimeoutW(window, WM_NULL, 0, 0, SMTO_ABORTIFHUNG, 1000, &ignored)) return false;
    if (!ReadScreen(MonitorFromWindow(window, MONITOR_DEFAULTTONEAREST), from) || !ReadScreen(target, to)) return false;

    if (IsIconic(window)) ShowWindow(window, SW_RESTORE);
    bool maximized = IsZoomed(window);
    if (maximized) ShowWindow(window, SW_SHOWNOACTIVATE);
    bool resizable = (GetWindowLongPtrW(window, GWL_STYLE) & WS_THICKFRAME) != 0;
    RECT desired = Map(Visible(window), from, to, resizable);
    Place(window, desired, resizable);
    Place(window, desired, resizable);
    if (!EqualRect(&desired, &to.bounds)) KeepInside(window, to.work);
    if (maximized) ShowWindow(window, SW_MAXIMIZE);
    return MonitorFromWindow(window, MONITOR_DEFAULTTONEAREST) == target;
}

int MoveAll(wchar_t const* x, wchar_t const* y, wchar_t const* windows) {
    HMONITOR target = MonitorFromPoint({_wtoi(x), _wtoi(y)}, MONITOR_DEFAULTTONEAREST);
    bool all = true;
    for (wchar_t const* next = windows; *next;) {
        wchar_t* end = nullptr;
        auto handle = wcstoull(next, &end, 10);
        if (end == next) return ERROR_INVALID_PARAMETER;
        all &= Move(reinterpret_cast<HWND>(handle), target);
        next = *end == L',' ? end + 1 : end;
        if (*end && *end != L',') return ERROR_INVALID_PARAMETER;
    }
    return all ? 0 : ERROR_GEN_FAILURE;
}

// ---- Kurulum ----

_COM_SMARTPTR_TYPEDEF(ITaskService, __uuidof(ITaskService));
_COM_SMARTPTR_TYPEDEF(ITaskFolder, __uuidof(ITaskFolder));
_COM_SMARTPTR_TYPEDEF(IRegisteredTask, __uuidof(IRegisteredTask));

std::wstring InstallFolder() {
    PWSTR path = nullptr;
    _com_util::CheckError(SHGetKnownFolderPath(FOLDERID_ProgramFiles, 0, nullptr, &path));
    std::wstring folder = std::wstring(path) + L"\\" + FolderName;
    CoTaskMemFree(path);
    return folder;
}

ITaskFolderPtr TaskRoot() {
    ITaskServicePtr service;
    _com_util::CheckError(service.CreateInstance(CLSID_TaskScheduler));
    _com_util::CheckError(service->Connect(_variant_t(), _variant_t(), _variant_t(), _variant_t()));
    ITaskFolderPtr root;
    _com_util::CheckError(service->GetFolder(_bstr_t(L"\\"), &root));
    return root;
}

// ElevatedMover.cs içindeki TaskName ile aynı olmalı.
std::wstring TaskName(std::wstring const& sid) { return std::wstring(FolderName) + L"-" + sid; }

int Install(std::wstring const& sid) {
    wchar_t self[MAX_PATH];
    if (!GetModuleFileNameW(nullptr, self, MAX_PATH)) return GetLastError();
    std::wstring folder = InstallFolder(), exe = folder + L"\\" + ExeName;
    if (!CreateDirectoryW(folder.c_str(), nullptr) && GetLastError() != ERROR_ALREADY_EXISTS) return GetLastError();
    if (!CopyFileW(self, exe.c_str(), FALSE)) return GetLastError();

    std::wstring xml = LR"(<?xml version="1.0" encoding="UTF-16"?>
<Task version="1.2" xmlns="http://schemas.microsoft.com/windows/2004/02/mit/task">
<RegistrationInfo><Description>Windows Screen Additions: yönetici yetkisiyle çalışan pencereleri ekranlar arasında taşır.</Description></RegistrationInfo>
<Principals><Principal id="Author"><UserId>)" + sid + LR"(</UserId><LogonType>InteractiveToken</LogonType><RunLevel>HighestAvailable</RunLevel></Principal></Principals>
<Settings><MultipleInstancesPolicy>Parallel</MultipleInstancesPolicy><DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>
<StopIfGoingOnBatteries>false</StopIfGoingOnBatteries><ExecutionTimeLimit>PT1M</ExecutionTimeLimit><Priority>4</Priority></Settings>
<Actions Context="Author"><Exec><Command>")" + exe + LR"("</Command><Arguments>move $(Arg0)</Arguments></Exec></Actions></Task>)";
    // Kullanıcı görevi çalıştırabilir ama değiştiremez; yoksa yönetici yetkisiyle başka bir program başlatılabilirdi.
    std::wstring access = L"O:BAG:BAD:P(A;;FA;;;BA)(A;;FA;;;SY)(A;;GRGX;;;" + sid + L")";
    IRegisteredTaskPtr task;
    return TaskRoot()->RegisterTask(_bstr_t(TaskName(sid).c_str()), _bstr_t(xml.c_str()), TASK_CREATE_OR_UPDATE, _variant_t(), _variant_t(),
                                    TASK_LOGON_INTERACTIVE_TOKEN, _variant_t(access.c_str()), &task);
}

int Uninstall(std::wstring const& sid) {
    HRESULT hr = TaskRoot()->DeleteTask(_bstr_t(TaskName(sid).c_str()), 0);
    std::wstring folder = InstallFolder();
    DeleteFileW((folder + L"\\" + ExeName).c_str());
    RemoveDirectoryW(folder.c_str());
    return hr == HRESULT_FROM_WIN32(ERROR_FILE_NOT_FOUND) ? 0 : hr;
}

bool ValidSid(wchar_t const* text) {
    PSID sid = nullptr;
    bool valid = wcsncmp(text, L"S-1-", 4) == 0 && ConvertStringSidToSidW(text, &sid);
    if (sid) LocalFree(sid);
    return valid;
}

}  // namespace

int WINAPI wWinMain(HINSTANCE, HINSTANCE, PWSTR, int) {
    SetProcessDpiAwarenessContext(DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2);
    std::wstring mode = __argc > 1 ? __wargv[1] : L"";
    if (mode == L"move" && __argc == 5) return MoveAll(__wargv[2], __wargv[3], __wargv[4]);
    if ((mode != L"install" && mode != L"uninstall") || __argc != 3 || !ValidSid(__wargv[2])) return ERROR_INVALID_PARAMETER;
    try {
        _com_util::CheckError(CoInitializeEx(nullptr, COINIT_MULTITHREADED));
        return mode == L"install" ? Install(__wargv[2]) : Uninstall(__wargv[2]);
    } catch (_com_error const& e) { return e.Error(); }
}
