using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace IrisToys;

/// <summary>
/// Item "Renomear com Iris Rename" no menu do Explorer. O Explorer entrega a seleção inteira de uma vez,
/// por COM, ao Iris Toys que já está aberto (ou abre um).
/// </summary>
internal sealed class ExplorerMenu : IDisposable
{
    private const string ClassId = "{5C0F3B52-8E0B-4C2B-9D53-1B7A6E2F4A90}";
    private const string VerbKey = @"Software\Classes\AllFilesystemObjects\shell\IrisRename";
    private const string ServerKey = $@"Software\Classes\CLSID\{ClassId}";
    private const uint CLSCTX_LOCAL_SERVER = 4;
    private const uint REGCLS_MULTIPLEUSE = 1;
    private const int SHCNE_ASSOCCHANGED = 0x08000000;

    private readonly Factory _factory; // o COM só guarda o ponteiro
    private readonly uint _cookie;
    private readonly bool _registered;

    /// <param name="open">Chamado na thread da interface com os caminhos selecionados.</param>
    public ExplorerMenu(Action<IReadOnlyList<string>> open)
    {
        _factory = new Factory(open);
        var id = new Guid(ClassId);
        _registered = CoRegisterClassObject(ref id, _factory, CLSCTX_LOCAL_SERVER, REGCLS_MULTIPLEUSE, out _cookie) >= 0;
    }

    public void Dispose()
    {
        if (_registered) CoRevokeClassObject(_cookie);
    }

    public static bool Enabled
    {
        get
        {
            using var key = Registry.CurrentUser.OpenSubKey(VerbKey);
            return key is not null;
        }
        set
        {
            if (value)
            {
                using (var server = Registry.CurrentUser.CreateSubKey($@"{ServerKey}\LocalServer32"))
                    server.SetValue(null, $"\"{Environment.ProcessPath}\"");
                using var verb = Registry.CurrentUser.CreateSubKey(VerbKey);
                verb.SetValue("MUIVerb", "Renomear com Iris Rename");
                verb.SetValue("Icon", $"\"{Environment.ProcessPath}\"");
                verb.SetValue("MultiSelectModel", "Player"); // sem isto some com mais de 15 itens
                using var command = verb.CreateSubKey("command");
                command.SetValue("DelegateExecute", ClassId);
            }
            else
            {
                Registry.CurrentUser.DeleteSubKeyTree(VerbKey, false);
                Registry.CurrentUser.DeleteSubKeyTree(ServerKey, false);
            }
            SHChangeNotify(SHCNE_ASSOCCHANGED, 0, IntPtr.Zero, IntPtr.Zero);
        }
    }

    [DllImport("ole32.dll")]
    private static extern int CoRegisterClassObject(ref Guid id, [MarshalAs(UnmanagedType.Interface)] IClassFactory factory,
        uint context, uint flags, out uint cookie);

    [DllImport("ole32.dll")] private static extern int CoRevokeClassObject(uint cookie);
    [DllImport("shell32.dll")] private static extern void SHChangeNotify(int evt, uint flags, IntPtr item1, IntPtr item2);

    private sealed class Factory(Action<IReadOnlyList<string>> open) : IClassFactory
    {
        private const int CLASS_E_NOAGGREGATION = unchecked((int)0x80040110);

        public int CreateInstance(IntPtr outer, ref Guid id, out IntPtr result)
        {
            result = IntPtr.Zero;
            if (outer != IntPtr.Zero) return CLASS_E_NOAGGREGATION;
            var unknown = Marshal.GetIUnknownForObject(new Command(open));
            try { return Marshal.QueryInterface(unknown, in id, out result); }
            finally { Marshal.Release(unknown); }
        }

        public int LockServer(bool locked) => 0; // o app vive na bandeja, não depende do COM
    }

    /// <summary>Uma execução do item de menu: recebe a seleção e depois o Execute.</summary>
    private sealed class Command(Action<IReadOnlyList<string>> open) : IExecuteCommand, IObjectWithSelection
    {
        private const uint SIGDN_FILESYSPATH = 0x80058000;
        private const int E_NOTIMPL = unchecked((int)0x80004001);

        private readonly List<string> _paths = [];

        public int SetSelection(IShellItemArray? items)
        {
            _paths.Clear();
            if (items is null || items.GetCount(out var count) < 0) return 0;
            for (uint i = 0; i < count; i++)
            {
                // Itens sem caminho em disco (Lixeira, Este Computador) ficam de fora.
                if (items.GetItemAt(i, out var item) >= 0 && item.GetDisplayName(SIGDN_FILESYSPATH, out var path) >= 0)
                    _paths.Add(path);
            }
            return 0;
        }

        public int GetSelection(ref Guid id, out IntPtr result)
        {
            result = IntPtr.Zero;
            return E_NOTIMPL;
        }

        public int Execute()
        {
            // Devolve o controle ao Explorer antes de abrir a janela.
            var paths = _paths.ToArray();
            System.Windows.Application.Current.Dispatcher.BeginInvoke(() => open(paths));
            return 0;
        }

        public int SetKeyState(uint state) => 0;
        public int SetParameters(string? parameters) => 0;
        public int SetPosition(Native.POINT point) => 0;
        public int SetShowWindow(int show) => 0;
        public int SetNoShowUI(bool noUi) => 0;
        public int SetDirectory(string? directory) => 0;
    }

    [ComImport, Guid("00000001-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IClassFactory
    {
        [PreserveSig] int CreateInstance(IntPtr outer, ref Guid id, out IntPtr result);
        [PreserveSig] int LockServer([MarshalAs(UnmanagedType.Bool)] bool locked);
    }

    [ComImport, Guid("7F9185B0-CB92-43C5-80A9-92277A4F7B54"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IExecuteCommand
    {
        [PreserveSig] int SetKeyState(uint state);
        [PreserveSig] int SetParameters([MarshalAs(UnmanagedType.LPWStr)] string? parameters);
        [PreserveSig] int SetPosition(Native.POINT point);
        [PreserveSig] int SetShowWindow(int show);
        [PreserveSig] int SetNoShowUI([MarshalAs(UnmanagedType.Bool)] bool noUi);
        [PreserveSig] int SetDirectory([MarshalAs(UnmanagedType.LPWStr)] string? directory);
        [PreserveSig] int Execute();
    }

    [ComImport, Guid("1C9CD5BB-98E9-4491-A60F-31AACC72B83C"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IObjectWithSelection
    {
        [PreserveSig] int SetSelection([MarshalAs(UnmanagedType.Interface)] IShellItemArray? items);
        [PreserveSig] int GetSelection(ref Guid id, out IntPtr result);
    }

    // Os métodos sem uso só guardam o lugar na tabela.
    [ComImport, Guid("B63EA76D-1F85-456F-A19C-48159EFA858B"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellItemArray
    {
        void BindToHandler();
        void GetPropertyStore();
        void GetPropertyDescriptionList();
        void GetAttributes();
        [PreserveSig] int GetCount(out uint count);
        [PreserveSig] int GetItemAt(uint index, [MarshalAs(UnmanagedType.Interface)] out IShellItem item);
    }

    [ComImport, Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellItem
    {
        void BindToHandler();
        void GetParent();
        [PreserveSig] int GetDisplayName(uint kind, [MarshalAs(UnmanagedType.LPWStr)] out string name);
    }
}
