// ShellExperienceHost içinde çalışır: görev çubuğu sağ tık menüsüne uygulamanın hazırladığı satırları ekler ve
// hangi satırın tıklandığını bildirir. Karar vermez, pencere taşımaz. Kanal kopunca eklediklerini kaldırır.
#define NOMINMAX
#include <windows.h>
#include <ocidl.h>
#include <xamlom.h>
#undef GetCurrentTime

#include <algorithm>
#include <chrono>
#include <condition_variable>
#include <memory>
#include <mutex>
#include <string>
#include <string_view>
#include <vector>

#include <winrt/Windows.Foundation.h>
#include <winrt/Windows.Foundation.Collections.h>
#include <winrt/Windows.UI.Core.h>
#include <winrt/Windows.UI.Xaml.h>
#include <winrt/Windows.UI.Xaml.Automation.h>
#include <winrt/Windows.UI.Xaml.Controls.h>
#include <winrt/Windows.UI.Xaml.Controls.Primitives.h>
#include <winrt/Windows.UI.Xaml.Automation.Peers.h>
#include <winrt/Windows.UI.Xaml.Markup.h>
#include <winrt/Windows.UI.Xaml.Media.h>

namespace xaml = winrt::Windows::UI::Xaml;
namespace controls = winrt::Windows::UI::Xaml::Controls;
namespace core = winrt::Windows::UI::Core;

namespace {

// HookHost.cs içindeki HookClsid ile aynı olmalı.
constexpr CLSID ClsidHook{0x5d0f7c1a, 0x3b52, 0x4e0e, {0x9a, 0x7e, 0x61, 0x0c, 0x2f, 0x4b, 0x8d, 0x13}};
constexpr wchar_t MenuListType[] = L"JumpViewUI.SystemItemListView";
constexpr wchar_t RowsName[] = L"WindowsScreenAdditionsRows";
constexpr ULONGLONG MenuLifetimeMs = 3000;
constexpr ULONGLONG MaxWaitForRowsMs = 300;
constexpr float MenuShadow = 12;  // Menü penceresinin çevresindeki gölge payı.

// MenuProtocol.cs içindeki harflerle aynı olmalı.
enum class RowKind : wchar_t { Action = L'b', Header = L'h', Window = L'w', More = L'm', All = L'a' };
struct Row { RowKind kind; std::wstring text; };

struct Menu {
    int sequence = 0;
    std::vector<Row> rows;
    ULONGLONG received = 0;
    bool consumed = true;
    bool Usable() const { return !rows.empty() && !consumed && GetTickCount64() - received <= MenuLifetimeMs; }
};

constexpr wchar_t ButtonXaml[] = LR"(
<Button xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
        Height="32" HorizontalAlignment="Stretch" UseSystemFocusVisuals="True">
  <Button.Template><ControlTemplate TargetType="Button">
    <Grid Background="Transparent">
      <VisualStateManager.VisualStateGroups><VisualStateGroup x:Name="CommonStates">
        <VisualState x:Name="Normal"/>
        <VisualState x:Name="PointerOver"><VisualState.Setters><Setter Target="Highlight.Opacity" Value="0.06"/></VisualState.Setters></VisualState>
        <VisualState x:Name="Pressed"><VisualState.Setters><Setter Target="Highlight.Opacity" Value="0.04"/></VisualState.Setters></VisualState>
        <VisualState x:Name="Disabled"/>
      </VisualStateGroup></VisualStateManager.VisualStateGroups>
      <Border x:Name="Highlight" Margin="4,2" CornerRadius="4" Opacity="0" Background="{ThemeResource SystemControlForegroundBaseHighBrush}"/>
      <ContentPresenter Content="{TemplateBinding Content}" VerticalAlignment="Center"/>
    </Grid>
  </ControlTemplate></Button.Template>
</Button>)";

controls::TextBlock Text(std::wstring_view text, double size, xaml::Thickness margin, double opacity = 1) {
    controls::TextBlock block;
    block.Text(text);
    block.FontSize(size);
    block.Margin(margin);
    block.Opacity(opacity);
    block.MaxWidth(230);
    block.HorizontalAlignment(xaml::HorizontalAlignment::Left);
    block.VerticalAlignment(xaml::VerticalAlignment::Center);
    block.TextTrimming(xaml::TextTrimming::CharacterEllipsis);
    return block;
}

class Pipe {
public:
    bool Open(std::wstring const& name) {
        handle_.attach(CreateFileW((L"\\\\.\\pipe\\" + name).c_str(), GENERIC_READ | GENERIC_WRITE, 0, nullptr,
                                   OPEN_EXISTING, FILE_FLAG_OVERLAPPED, nullptr));
        return static_cast<bool>(handle_);
    }

    // Arayüz iş parçacığından da çağrılır; karşı taraf okumuyorsa menüyü kilitlemeden vazgeçer.
    void Send(std::string line) {
        line += '\n';
        std::lock_guard lock(write_);
        Run(200, [&](OVERLAPPED* o) { return WriteFile(handle_.get(), line.data(), static_cast<DWORD>(line.size()), nullptr, o); });
    }

    // Kanal kopunca false döner.
    bool ReadLine(std::string& line) {
        for (;;) {
            if (auto end = buffer_.find('\n'); end != std::string::npos) {
                line = buffer_.substr(0, end);
                buffer_.erase(0, end + 1);
                return true;
            }
            char chunk[1024];
            DWORD read = Run(INFINITE, [&](OVERLAPPED* o) { return ReadFile(handle_.get(), chunk, sizeof chunk, nullptr, o); });
            if (read == 0 || buffer_.size() > 64 * 1024) return false;
            buffer_.append(chunk, read);
        }
    }

private:
    template <typename F> DWORD Run(DWORD timeout, F&& start) {
        winrt::handle done{CreateEventW(nullptr, TRUE, FALSE, nullptr)};
        OVERLAPPED overlapped{};
        overlapped.hEvent = done.get();
        DWORD count = 0;
        if (!start(&overlapped) && GetLastError() != ERROR_IO_PENDING) return 0;
        if (WaitForSingleObject(done.get(), timeout) != WAIT_OBJECT_0) CancelIoEx(handle_.get(), &overlapped);
        return GetOverlappedResult(handle_.get(), &overlapped, &count, TRUE) ? count : 0;
    }

    winrt::file_handle handle_;
    std::mutex write_;
    std::string buffer_;
};

// Bir uygulama bağlantısının ömrü. Uygulama yeniden bağlanınca yeni bir Session oluşur.
struct Session : winrt::implements<Session, IObjectWithSite, IVisualTreeServiceCallback2, winrt::non_agile> {
    HRESULT STDMETHODCALLTYPE SetSite(IUnknown* site) noexcept override {
        site_.copy_from(site);
        if (!site) return S_OK;
        diagnostics_ = site_.try_as<IXamlDiagnostics>();
        if (!diagnostics_) return E_NOINTERFACE;
        BSTR data = nullptr;
        if (FAILED(diagnostics_->GetInitializationData(&data)) || !data) return E_INVALIDARG;
        pipeName_ = data;
        SysFreeString(data);

        // Ağaç dinleme çağrısı arayüz iş parçacığını beklediği için ayrı iş parçacığında yapılmalı.
        AddRef();
        winrt::handle thread{CreateThread(nullptr, 0, [](void* self) -> DWORD {
            winrt::com_ptr<Session> session;
            session.attach(static_cast<Session*>(self));
            session->Run();
            return 0;
        }, this, 0, nullptr)};
        if (!thread) Release();
        return S_OK;
    }

    HRESULT STDMETHODCALLTYPE GetSite(REFIID iid, void** result) noexcept override {
        return site_ ? site_->QueryInterface(iid, result) : E_FAIL;
    }

    HRESULT STDMETHODCALLTYPE OnVisualTreeChange(ParentChildRelation, VisualElement element, VisualMutationType mutation) noexcept override try {
        if (mutation != Add || !element.Type || wcscmp(element.Type, MenuListType) != 0) return S_OK;
        winrt::com_ptr<::IInspectable> object;
        winrt::check_hresult(diagnostics_->GetIInspectableFromHandle(element.Handle, object.put()));
        auto list = object.as<controls::ListViewBase>();

        auto view = std::make_shared<View>();
        view->list = list;
        view->dispatcher = list.Dispatcher();
        view->window = xaml::Window::Current();
        {
            std::lock_guard lock(state_);
            if (closed_) return S_OK;
            // Aynı liste hem ilk taramada hem olay olarak gelebilir.
            for (auto const& known : views_) if (known->list.get() == list) return S_OK;
            std::erase_if(views_, [](auto const& known) { return !known->list.get(); });
            views_.push_back(view);
        }
        if (view->window) {
            view->visible = view->window.Visible();
            if (view->visible) view->becameVisible = GetTickCount64();
            view->visibility = view->window.VisibilityChanged(
                [self = get_strong(), weak = std::weak_ptr(view)](auto&&, core::VisibilityChangedEventArgs const& args) {
                    if (auto target = weak.lock()) self->OnVisibility(target, args.Visible());
                });
        }
        RenderLater(view);
        return S_OK;
    } catch (...) { Report(); return S_OK; }

    HRESULT STDMETHODCALLTYPE OnElementStateChanged(InstanceHandle, VisualElementState, LPCWSTR) noexcept override { return S_OK; }

private:
    struct View {
        winrt::weak_ref<controls::ListViewBase> list;
        core::CoreDispatcher dispatcher{nullptr};
        xaml::Window window{nullptr};
        winrt::event_token visibility{};
        ULONGLONG becameVisible = 0;
        bool visible = false;
    };

    void Run() noexcept {
        winrt::init_apartment();
        if (!pipe_.Open(pipeName_)) return;
        pipe_.Send("ready");
        auto tree = site_.try_as<IVisualTreeService3>();
        HRESULT advised = tree ? tree->AdviseVisualTreeChange(this) : E_NOINTERFACE;
        if (FAILED(advised)) pipe_.Send("error\tadvise " + Hex(advised));

        std::string line;
        while (SUCCEEDED(advised) && pipe_.ReadLine(line)) OnLine(line);

        std::vector<std::shared_ptr<View>> views;
        {
            std::lock_guard lock(state_);
            closed_ = true;
            menu_ = {};
            views.swap(views_);
        }
        arrived_.notify_all();
        if (tree) tree->UnadviseVisualTreeChange(this);
        for (auto const& view : views) {
            try {
                view->dispatcher.RunAsync(core::CoreDispatcherPriority::High, [view] {
                    if (view->window) view->window.VisibilityChanged(view->visibility);
                    if (auto list = view->list.get()) RemoveRows(list);
                }).get();
            } catch (...) {}
        }
    }

    void OnLine(std::string const& utf8) {
        std::wstring line{winrt::to_hstring(utf8)};
        std::vector<std::wstring> parts;
        for (size_t start = 0; start <= line.size();) {
            auto end = std::min(line.find(L'\t', start), line.size());
            parts.push_back(line.substr(start, end - start));
            start = end + 1;
        }
        if (parts.size() < 2) return;
        if (parts[0] == L"expect") { Expect(_wtoi(parts[1].c_str())); return; }
        if (parts[0] != L"menu") return;

        Menu menu;
        menu.sequence = _wtoi(parts[1].c_str());
        menu.received = GetTickCount64();
        menu.consumed = false;
        for (size_t i = 2; i < parts.size(); ++i)
            if (!parts[i].empty()) menu.rows.push_back({static_cast<RowKind>(parts[i][0]), parts[i].substr(1)});

        std::vector<std::shared_ptr<View>> views;
        {
            std::lock_guard lock(state_);
            if (menu.sequence < expected_) return;  // Yerine yenisi gelmiş bir tıklamanın geç kalan yanıtı.
            menu_ = std::move(menu);
            views = views_;
        }
        arrived_.notify_all();
        for (auto const& view : views) RenderLater(view);
    }

    void Expect(int sequence) {
        std::vector<std::shared_ptr<View>> views;
        {
            std::lock_guard lock(state_);
            expected_ = sequence;
            expectedAt_ = GetTickCount64();
            menu_.consumed = true;  // Önceki tıklamanın satırları bu menüde görünmesin.
            views = views_;
        }
        for (auto const& view : views) RenderLater(view);
    }

    void RenderLater(std::shared_ptr<View> const& view) {
        try {
            view->dispatcher.RunAsync(core::CoreDispatcherPriority::High, [self = get_strong(), view] {
                self->AwaitRows();
                self->Render(view);
            });
        } catch (...) { Report(); }
    }

    // Menü boyunu açılırken belirler ve sonradan büyümez. Tıklama haber verildiyse satırlar o ana yetişsin diye
    // menünün arayüz iş parçacığı kısa süre bekletilir.
    void AwaitRows() {
        std::unique_lock lock(state_);
        auto elapsed = GetTickCount64() - expectedAt_;
        if (elapsed < MaxWaitForRowsMs)
            arrived_.wait_for(lock, std::chrono::milliseconds(MaxWaitForRowsMs - elapsed), [this] { return closed_ || menu_.sequence >= expected_; });
    }

    void OnVisibility(std::shared_ptr<View> const& view, bool visible) {
        if (visible) {
            view->becameVisible = GetTickCount64();
            view->visible = true;
            Render(view);
            return;
        }
        view->visible = false;
        // Satırlar yalnızca bir açılışta gösterilir. Eski menü kapanırken yeni menünün satırları gelmiş olabilir.
        {
            std::lock_guard lock(state_);
            if (view->becameVisible < menu_.received) return;
            menu_.consumed = true;
        }
        if (auto list = view->list.get()) RemoveRows(list);
    }

    void Render(std::shared_ptr<View> const& view) noexcept try {
        auto list = view->list.get();
        if (!list) return;
        Menu menu;
        {
            std::lock_guard lock(state_);
            if (closed_) return;
            menu = menu_;
        }
        if (!menu.Usable()) { RemoveRows(list); return; }
        if (list.Header() && !OurRows(list)) { pipe_.Send("error\theader in use"); return; }

        auto current = OurRows(list);
        if (!current || winrt::unbox_value_or<int>(current.Tag(), 0) != menu.sequence) list.Header(BuildRows(menu));
        if (view->visible) {
            view->dispatcher.RunAsync(core::CoreDispatcherPriority::Low,
                [self = get_strong(), view, sequence = menu.sequence] { self->Verify(*view, sequence); });
        }
    } catch (...) { Report(); }

    // Açık menü sonradan büyümez. Satırlar geç kaldıysa Windows'un satırlarını dışarı itmemeleri için geri alınır.
    void Verify(View& view, int sequence) noexcept try {
        auto list = view.list.get();
        if (!list || !view.visible || !OurRows(list)) return;
        {
            // Tıklamadan önce açılmış menü birazdan kapanacak olandır; yenisi görünür olunca yeniden ölçülür.
            std::lock_guard lock(state_);
            if (view.becameVisible < expectedAt_) return;
        }
        list.UpdateLayout();
        auto bounds = list.TransformToVisual(nullptr).TransformBounds(
            {0, 0, static_cast<float>(list.ActualWidth()), static_cast<float>(list.ActualHeight())});
        bool fits = bounds.Y >= 0 && bounds.Y + bounds.Height <= view.window.Bounds().Height - MenuShadow;
        if (!fits) RemoveRows(list);
        pipe_.Send((fits ? "shown\t" : "late\t") + std::to_string(sequence));
    } catch (...) { Report(); }

    controls::StackPanel BuildRows(Menu const& menu) {
        controls::StackPanel panel;
        panel.Name(RowsName);
        panel.Tag(winrt::box_value(menu.sequence));
        for (size_t i = 0; i < menu.rows.size(); ++i) {
            auto const& row = menu.rows[i];
            if (row.kind == RowKind::Header) { panel.Children().Append(Text(row.text, 12, {16, 8, 12, 4}, 0.8)); continue; }
            if (row.kind == RowKind::More) { panel.Children().Append(Text(row.text, 12, {44, 4, 12, 6}, 0.6)); continue; }

            controls::Grid content;
            auto icon = Text(row.kind == RowKind::Window ? L"\uE737" : L"\uE7F4", 16, {16, 0, 0, 0});
            icon.FontFamily(xaml::Media::FontFamily(L"Segoe Fluent Icons"));
            xaml::Automation::AutomationProperties::SetAccessibilityView(icon, xaml::Automation::Peers::AccessibilityView::Raw);
            content.Children().Append(icon);
            content.Children().Append(Text(row.text, 14, {44, 0, 12, 0}));

            auto button = xaml::Markup::XamlReader::Load(ButtonXaml).as<controls::Button>();
            button.Content(content);
            xaml::Automation::AutomationProperties::SetName(button, row.text);
            button.Click([self = get_strong(), sequence = menu.sequence, i](auto&&, auto&&) {
                self->pipe_.Send("click\t" + std::to_string(sequence) + "\t" + std::to_string(i));
            });
            panel.Children().Append(button);
        }
        return panel;
    }

    static controls::StackPanel OurRows(controls::ListViewBase const& list) {
        auto panel = list.Header().try_as<controls::StackPanel>();
        return panel && panel.Name() == RowsName ? panel : nullptr;
    }

    static void RemoveRows(controls::ListViewBase const& list) { if (OurRows(list)) list.Header(nullptr); }

    static std::string Hex(HRESULT hr) { char text[16]; sprintf_s(text, "%08X", static_cast<unsigned>(hr)); return text; }
    void Report() noexcept { try { pipe_.Send("error\t" + Hex(winrt::to_hresult())); } catch (...) {} }

    winrt::com_ptr<IUnknown> site_;
    winrt::com_ptr<IXamlDiagnostics> diagnostics_;
    std::wstring pipeName_;
    Pipe pipe_;
    std::mutex state_;
    bool closed_ = false;
    Menu menu_;
    int expected_ = 0;
    ULONGLONG expectedAt_ = 0;
    std::condition_variable arrived_;
    std::vector<std::shared_ptr<View>> views_;
};

struct Factory : winrt::implements<Factory, IClassFactory> {
    HRESULT STDMETHODCALLTYPE CreateInstance(IUnknown* outer, REFIID iid, void** result) noexcept override try {
        if (outer) return CLASS_E_NOAGGREGATION;
        return winrt::make_self<Session>()->QueryInterface(iid, result);
    } catch (...) { return winrt::to_hresult(); }
    HRESULT STDMETHODCALLTYPE LockServer(BOOL) noexcept override { return S_OK; }
};

}  // namespace

STDAPI DllGetClassObject(REFCLSID clsid, REFIID iid, void** result) try {
    if (clsid != ClsidHook) return CLASS_E_CLASSNOTAVAILABLE;
    return winrt::make<Factory>()->QueryInterface(iid, result);
} catch (...) { return winrt::to_hresult(); }

// Olay işleyicileri ve iş parçacıkları süreçte kalabileceği için DLL boşaltılmaz; süreç kapanınca gider.
STDAPI DllCanUnloadNow() { return S_FALSE; }
