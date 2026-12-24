// Item do Iris Rename no menu novo do Windows 11. O Explorer carrega esta DLL num processo a parte (dllhost);
// ela so mostra o item e repassa a selecao ao Iris Toys, que ja atende por COM (Rename/ExplorerMenu.cs).
// Compilar: scripts/build-menu.ps1

#include <windows.h>
#include <shobjidl.h>
#include <shlwapi.h>
#include <new>

// Classe desta DLL, citada no AppxManifest.xml
static const GUID CLSID_IrisMenu = {0xb7e6a1d4, 0x3f52, 0x4c8e, {0x9a, 0x17, 0x6d, 0x20, 0xc5, 0x8b, 0x41, 0xfe}};
// Classe do Iris Toys (ClassId em ExplorerMenu.cs)
static const GUID CLSID_IrisRename = {0x5c0f3b52, 0x8e0b, 0x4c2b, {0x9d, 0x53, 0x1b, 0x7a, 0x6e, 0x2f, 0x4a, 0x90}};
static const wchar_t ServerKey[] = L"Software\\Classes\\CLSID\\{5C0F3B52-8E0B-4C2B-9D53-1B7A6E2F4A90}\\LocalServer32";

static const GUID IID_Command = {0xa08ce4d0, 0xfa25, 0x44ab, {0xb5, 0x7c, 0xc7, 0xb1, 0xc3, 0x23, 0xe0, 0xb9}};
static const GUID IID_Selection = {0x1c9cd5bb, 0x98e9, 0x4491, {0xa6, 0x0f, 0x31, 0xaa, 0xcc, 0x72, 0xb8, 0x3c}};
static const GUID IID_Execute = {0x7f9185b0, 0xcb92, 0x43c5, {0x80, 0xa9, 0x92, 0x27, 0x7a, 0x4f, 0x7b, 0x54}};

static LONG g_objects = 0;

class Command final : public IExplorerCommand
{
public:
    Command() { InterlockedIncrement(&g_objects); }

    STDMETHODIMP QueryInterface(REFIID id, void **result) override
    {
        if (!result) return E_POINTER;
        *result = nullptr;
        if (!IsEqualGUID(id, IID_IUnknown) && !IsEqualGUID(id, IID_Command)) return E_NOINTERFACE;
        *result = static_cast<IExplorerCommand *>(this);
        AddRef();
        return S_OK;
    }
    STDMETHODIMP_(ULONG) AddRef() override { return InterlockedIncrement(&_refs); }
    STDMETHODIMP_(ULONG) Release() override
    {
        const ULONG refs = InterlockedDecrement(&_refs);
        if (refs == 0) delete this;
        return refs;
    }

    STDMETHODIMP GetTitle(IShellItemArray *, LPWSTR *title) override
    {
        return SHStrDupW(L"Renomear com Iris Rename", title);
    }

    // O icone vem do proprio IrisToys.exe.
    STDMETHODIMP GetIcon(IShellItemArray *, LPWSTR *icon) override
    {
        *icon = nullptr;
        wchar_t path[1024];
        DWORD size = sizeof(path);
        if (RegGetValueW(HKEY_CURRENT_USER, ServerKey, nullptr, RRF_RT_REG_SZ, nullptr, path, &size) != ERROR_SUCCESS)
            return E_FAIL;
        PathUnquoteSpacesW(path);
        if (lstrlenW(path) > 1000) return E_FAIL;
        lstrcatW(path, L",0");
        return SHStrDupW(path, icon);
    }

    STDMETHODIMP GetToolTip(IShellItemArray *, LPWSTR *tip) override
    {
        *tip = nullptr;
        return E_NOTIMPL;
    }
    STDMETHODIMP GetCanonicalName(GUID *name) override
    {
        *name = CLSID_IrisMenu;
        return S_OK;
    }
    STDMETHODIMP GetState(IShellItemArray *, BOOL, EXPCMDSTATE *state) override
    {
        *state = ECS_ENABLED;
        return S_OK;
    }
    STDMETHODIMP GetFlags(EXPCMDFLAGS *flags) override
    {
        *flags = ECF_DEFAULT;
        return S_OK;
    }
    STDMETHODIMP EnumSubCommands(IEnumExplorerCommand **commands) override
    {
        *commands = nullptr;
        return E_NOTIMPL;
    }

    // Se o Iris Toys estiver fechado, o proprio COM o abre.
    STDMETHODIMP Invoke(IShellItemArray *items, IBindCtx *) override
    {
        if (!items) return S_OK;
        IObjectWithSelection *selection = nullptr;
        HRESULT hr = CoCreateInstance(CLSID_IrisRename, nullptr, CLSCTX_LOCAL_SERVER, IID_Selection,
                                      reinterpret_cast<void **>(&selection));
        if (FAILED(hr)) return hr;
        CoAllowSetForegroundWindow(selection, nullptr);
        hr = selection->SetSelection(items);
        if (SUCCEEDED(hr))
        {
            IExecuteCommand *execute = nullptr;
            hr = selection->QueryInterface(IID_Execute, reinterpret_cast<void **>(&execute));
            if (SUCCEEDED(hr))
            {
                hr = execute->Execute();
                execute->Release();
            }
        }
        selection->Release();
        return hr;
    }

private:
    ~Command() { InterlockedDecrement(&g_objects); }
    LONG _refs = 1;
};

class Factory final : public IClassFactory
{
public:
    STDMETHODIMP QueryInterface(REFIID id, void **result) override
    {
        if (!result) return E_POINTER;
        *result = nullptr;
        if (!IsEqualGUID(id, IID_IUnknown) && !IsEqualGUID(id, IID_IClassFactory)) return E_NOINTERFACE;
        *result = static_cast<IClassFactory *>(this);
        return S_OK;
    }
    // Objeto estatico: vive enquanto a DLL estiver carregada.
    STDMETHODIMP_(ULONG) AddRef() override { return 2; }
    STDMETHODIMP_(ULONG) Release() override { return 1; }

    STDMETHODIMP CreateInstance(IUnknown *outer, REFIID id, void **result) override
    {
        *result = nullptr;
        if (outer) return CLASS_E_NOAGGREGATION;
        auto *command = new (std::nothrow) Command();
        if (!command) return E_OUTOFMEMORY;
        const HRESULT hr = command->QueryInterface(id, result);
        command->Release();
        return hr;
    }
    STDMETHODIMP LockServer(BOOL lock) override
    {
        if (lock) InterlockedIncrement(&g_objects);
        else InterlockedDecrement(&g_objects);
        return S_OK;
    }
};

static Factory g_factory;

STDAPI DllGetClassObject(REFCLSID id, REFIID iid, void **result)
{
    if (!result) return E_POINTER;
    *result = nullptr;
    return IsEqualGUID(id, CLSID_IrisMenu) ? g_factory.QueryInterface(iid, result) : CLASS_E_CLASSNOTAVAILABLE;
}

STDAPI DllCanUnloadNow() { return g_objects == 0 ? S_OK : S_FALSE; }
