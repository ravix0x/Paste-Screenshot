// PasteScreenshot - "Paste screenshot here" in the Windows 11 File Explorer right-click menu.
//
//   PasteScreenshot.exe -Embedding     -> started by Windows (COM) when the right-click menu opens
//   PasteScreenshot.exe --hotkey       -> started at sign-in: makes Ctrl+V in File Explorer save the clipboard image
//   PasteScreenshot.exe "<folder>"     -> saves the clipboard image into <folder> as a PNG
//
// The menu entry itself is registered by install.ps1 (a small app package that points at this exe).

using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

static class Program
{
    public const string AppName = "Paste Screenshot";
    public const string Clsid = "6F1C2E9A-4B7D-4E21-9A3C-5D8B1F2E7C40";

    static Control ui;               // used to run work on the UI thread after a COM call returns
    static System.Windows.Forms.Timer idleTimer;
    static uint cookie;

    [STAThread]
    static int Main(string[] args)
    {
        try
        {
            if (args.Length > 0 && (args[0].Equals("-Embedding", StringComparison.OrdinalIgnoreCase) ||
                                    args[0].Equals("/Embedding", StringComparison.OrdinalIgnoreCase)))
                return RunComServer();

            if (args.Length > 0 && args[0].Equals("--hotkey", StringComparison.OrdinalIgnoreCase))
                return Hotkey.Run();

            if (args.Length > 0) return Saver.SaveTo(args[0]) ? 0 : 1;

            MessageBox.Show("Paste Screenshot adds \"Paste screenshot here\" to the File Explorer right-click menu.\n\n" +
                "Take a screenshot (Win+Shift+S), right-click inside a folder and pick \"Paste screenshot here\".",
                AppName, MessageBoxButtons.OK, MessageBoxIcon.Information);
            return 0;
        }
        catch (Exception ex)
        {
            Log.Write("Main: " + ex);
            Saver.ShowMessage(ex.Message, MessageBoxIcon.Error);
            return 1;
        }
    }

    // ---------- COM server ----------

    static int RunComServer()
    {
        Log.Write("COM server starting");
        InitUi();

        Guid clsid = new Guid(Clsid);
        int hr = Native.CoRegisterClassObject(ref clsid, new CommandFactory(),
            Native.CLSCTX_LOCAL_SERVER, Native.REGCLS_MULTIPLEUSE, out cookie);
        if (hr != 0) { Log.Write("CoRegisterClassObject failed 0x" + hr.ToString("X8")); return hr; }

        // Stay alive a little while so repeated right-clicks are instant, then exit.
        idleTimer = new System.Windows.Forms.Timer { Interval = 5 * 60 * 1000 };
        idleTimer.Tick += delegate { Log.Write("Idle - exiting"); Native.CoRevokeClassObject(cookie); Application.ExitThread(); };
        idleTimer.Start();

        Application.Run();
        return 0;
    }

    public static void InitUi()
    {
        ui = new Control();
        IntPtr unused = ui.Handle; // force handle creation so BeginInvoke works
    }

    public static void KeepAlive()
    {
        if (idleTimer != null) { idleTimer.Stop(); idleTimer.Start(); }
    }

    // Runs after the COM call has returned, so File Explorer is never left waiting on us.
    public static void Later(Action a)
    {
        ui.BeginInvoke((MethodInvoker)delegate
        {
            try { a(); }
            catch (Exception ex) { Log.Write("Later: " + ex); Saver.ShowMessage(ex.Message, MessageBoxIcon.Error); }
        });
    }
}

// ---------- The menu command ----------

[ComVisible(true), Guid(Program.Clsid), ClassInterface(ClassInterfaceType.None)]
public class PasteCommand : IExplorerCommand
{
    const int S_OK = 0, E_NOTIMPL = unchecked((int)0x80004001);

    public int GetTitle(IntPtr items, out IntPtr name)
    {
        Program.KeepAlive();
        name = Marshal.StringToCoTaskMemUni("Paste screenshot here");
        return S_OK;
    }

    public int GetIcon(IntPtr items, out IntPtr icon)
    {
        icon = Marshal.StringToCoTaskMemUni(Application.ExecutablePath + ",0");
        return S_OK;
    }

    public int GetToolTip(IntPtr items, out IntPtr tip) { tip = IntPtr.Zero; return E_NOTIMPL; }
    public int GetCanonicalName(out Guid guid) { guid = new Guid(Program.Clsid); return S_OK; }
    public int GetState(IntPtr items, int okToBeSlow, out int state) { Program.KeepAlive(); state = 0; /* ECS_ENABLED */ return S_OK; }
    public int GetFlags(out int flags) { flags = 0; return S_OK; }
    public int EnumSubCommands(out IntPtr e) { e = IntPtr.Zero; return E_NOTIMPL; }

    public int Invoke(IntPtr items, IntPtr bindCtx)
    {
        Program.KeepAlive();
        string folder = null;
        try { folder = Shell.FirstPath(items); } catch (Exception ex) { Log.Write("FirstPath: " + ex.Message); }
        Log.Write("Invoke: item path = " + (folder ?? "(none)"));

        // Right-clicking the empty background may pass no item: then ask Explorer which folder is in front.
        IntPtr fg = Native.GetForegroundWindow();
        string captured = folder;
        Program.Later(delegate
        {
            string target = captured ?? Shell.FolderOfExplorerWindow(fg);
            Log.Write("Saving into " + (target ?? "(unknown)"));
            if (target == null) { Saver.ShowMessage("Couldn't tell which folder you right-clicked in.", MessageBoxIcon.Warning); return; }
            Saver.SaveTo(target);
        });
        return S_OK;
    }
}

[ComVisible(true)]
public class CommandFactory : IClassFactory
{
    public int CreateInstance(IntPtr outer, ref Guid riid, out IntPtr obj)
    {
        obj = IntPtr.Zero;
        if (outer != IntPtr.Zero) return unchecked((int)0x80040110); // CLASS_E_NOAGGREGATION
        IntPtr unk = Marshal.GetIUnknownForObject(new PasteCommand());
        try { return Marshal.QueryInterface(unk, ref riid, out obj); }
        finally { Marshal.Release(unk); }
    }
    public int LockServer(bool fLock) { return 0; }
}

// ---------- Ctrl+V in File Explorer ----------
//
// A low-level keyboard hook that steps in only when ALL of these are true:
//   * Ctrl+V is pressed with no other modifier,
//   * a File Explorer window (or the desktop) is in front and its file list has focus
//     (not the address bar, search box, or a file name being renamed),
//   * the clipboard holds an image and no files.
// In every other case the key press passes through untouched, so normal copy/paste is unaffected.

static class Hotkey
{
    const int WH_KEYBOARD_LL = 13, WM_KEYDOWN = 0x0100;
    const int VK_V = 0x56, VK_SHIFT = 0x10, VK_CONTROL = 0x11, VK_MENU = 0x12, VK_LWIN = 0x5B, VK_RWIN = 0x5C;
    const uint CF_BITMAP = 2, CF_DIB = 8, CF_HDROP = 15, CF_DIBV5 = 17;

    delegate IntPtr LowLevelKeyboardProc(int nCode, IntPtr wParam, IntPtr lParam);
    static readonly LowLevelKeyboardProc proc = HookCallback; // kept in a field so it is never garbage-collected
    static IntPtr hook;
    static uint cfPng, cfFileGroup, cfFileGroupW, cfShellIdList;

    public static int Run()
    {
        bool first;
        using (var mutex = new Mutex(true, @"Local\PasteScreenshot.Hotkey", out first))
        {
            if (!first) return 0; // already running

            Program.InitUi();
            cfPng = RegisterClipboardFormat("PNG");
            cfFileGroup = RegisterClipboardFormat("FileGroupDescriptor");
            cfFileGroupW = RegisterClipboardFormat("FileGroupDescriptorW");
            cfShellIdList = RegisterClipboardFormat("Shell IDList Array");

            hook = SetWindowsHookEx(WH_KEYBOARD_LL, proc, GetModuleHandle(null), 0);
            if (hook == IntPtr.Zero) { Log.Write("Keyboard hook failed: " + Marshal.GetLastWin32Error()); return 1; }
            Log.Write("Ctrl+V shortcut active");

            Application.Run();
            UnhookWindowsHookEx(hook);
        }
        return 0;
    }

    static IntPtr HookCallback(int nCode, IntPtr wParam, IntPtr lParam)
    {
        try
        {
            if (nCode >= 0 && wParam == (IntPtr)WM_KEYDOWN && Marshal.ReadInt32(lParam) == VK_V &&
                Down(VK_CONTROL) && !Down(VK_SHIFT) && !Down(VK_MENU) && !Down(VK_LWIN) && !Down(VK_RWIN))
            {
                IntPtr fg = GetForegroundWindow();
                string cls = ClassName(fg);
                bool explorer = cls == "CabinetWClass" || cls == "ExploreWClass";
                bool desktop = cls == "Progman" || cls == "WorkerW";

                if ((explorer || desktop) && FileListHasFocus(fg, desktop) && ClipboardHasImageOnly())
                {
                    Program.Later(delegate { PasteInto(fg, desktop); });
                    return (IntPtr)1; // swallow: Explorer would do nothing with an image anyway
                }
            }
        }
        catch (Exception ex) { Log.Write("Hook: " + ex.Message); }
        return CallNextHookEx(hook, nCode, wParam, lParam);
    }

    static void PasteInto(IntPtr window, bool desktop)
    {
        string folder = desktop
            ? Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory)
            : Shell.FolderOfExplorerWindow(window);
        Log.Write("Ctrl+V into " + (folder ?? "(unknown)"));
        if (folder == null) { Saver.ShowMessage("Couldn't tell which folder is open.", MessageBoxIcon.Warning); return; }
        Saver.SaveTo(folder);
    }

    static bool Down(int vk) { return (GetAsyncKeyState(vk) & 0x8000) != 0; }

    static bool FileListHasFocus(IntPtr fg, bool desktop)
    {
        string focus = FocusClass(fg);
        return desktop ? focus == "SysListView32" : focus == "DirectUIHWND";
    }

    static string FocusClass(IntPtr fg)
    {
        var info = new GUITHREADINFO { cbSize = Marshal.SizeOf(typeof(GUITHREADINFO)) };
        uint pid;
        if (!GetGUIThreadInfo(GetWindowThreadProcessId(fg, out pid), ref info)) return "(GetGUIThreadInfo failed " + Marshal.GetLastWin32Error() + ")";
        return ClassName(info.hwndFocus);
    }

    static bool ClipboardHasImageOnly()
    {
        bool image = IsClipboardFormatAvailable(CF_BITMAP) || IsClipboardFormatAvailable(CF_DIB) ||
                     IsClipboardFormatAvailable(CF_DIBV5) || IsClipboardFormatAvailable(cfPng);
        bool files = IsClipboardFormatAvailable(CF_HDROP) || IsClipboardFormatAvailable(cfFileGroup) ||
                     IsClipboardFormatAvailable(cfFileGroupW) || IsClipboardFormatAvailable(cfShellIdList);
        return image && !files;
    }

    static string ClassName(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero) return "";
        var sb = new System.Text.StringBuilder(256);
        GetClassName(hwnd, sb, sb.Capacity);
        return sb.ToString();
    }

    [StructLayout(LayoutKind.Sequential)]
    struct RECT { public int Left, Top, Right, Bottom; }

    [StructLayout(LayoutKind.Sequential)]
    struct GUITHREADINFO
    {
        public int cbSize, flags;
        public IntPtr hwndActive, hwndFocus, hwndCapture, hwndMenuOwner, hwndMoveSize, hwndCaret;
        public RECT rcCaret;
    }

    [DllImport("user32.dll", SetLastError = true)]
    static extern IntPtr SetWindowsHookEx(int idHook, LowLevelKeyboardProc fn, IntPtr hMod, uint threadId);
    [DllImport("user32.dll")] static extern bool UnhookWindowsHookEx(IntPtr hhk);
    [DllImport("user32.dll")] static extern IntPtr CallNextHookEx(IntPtr hhk, int nCode, IntPtr wParam, IntPtr lParam);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern IntPtr GetModuleHandle(string name);
    [DllImport("user32.dll")] static extern short GetAsyncKeyState(int vKey);
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
    [DllImport("user32.dll", SetLastError = true)] static extern bool GetGUIThreadInfo(uint threadId, ref GUITHREADINFO info);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr hwnd, System.Text.StringBuilder name, int max);
    [DllImport("user32.dll")] static extern bool IsClipboardFormatAvailable(uint format);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern uint RegisterClipboardFormat(string name);
}

// ---------- Saving the clipboard image ----------

static class Saver
{
    public static bool SaveTo(string folder)
    {
        folder = folder.Trim().Trim('"');
        if (!Directory.Exists(folder))
        {
            ShowMessage("This location isn't a normal folder, so the screenshot can't be saved here:\n" + folder, MessageBoxIcon.Warning);
            return false;
        }

        using (Image img = GetClipboardImage())
        {
            if (img == null)
            {
                ShowMessage("There is no image on the clipboard.\n\nTake a screenshot with Win+Shift+S first, then try again.", MessageBoxIcon.Information);
                return false;
            }

            string baseName = "Screenshot " + DateTime.Now.ToString("yyyy-MM-dd HHmmss");
            string path = Path.Combine(folder, baseName + ".png");
            for (int i = 2; File.Exists(path); i++)
                path = Path.Combine(folder, baseName + " (" + i + ").png");

            img.Save(path, ImageFormat.Png);
            Log.Write("Saved " + path);
        }
        return true;
    }

    static Image GetClipboardImage()
    {
        // Prefer the PNG copy (lossless, keeps transparency) that Snipping Tool and browsers put on the clipboard.
        IDataObject data = Clipboard.GetDataObject();
        if (data != null && data.GetDataPresent("PNG"))
        {
            var stream = data.GetData("PNG") as Stream;
            if (stream != null)
            {
                using (stream)
                using (var tmp = Image.FromStream(stream))
                    return new Bitmap(tmp);
            }
        }
        if (Clipboard.ContainsImage()) return Clipboard.GetImage();

        // A copied image *file* (Ctrl+C on a .png in Explorer) works too.
        if (Clipboard.ContainsFileDropList())
        {
            foreach (string f in Clipboard.GetFileDropList())
            {
                try { using (var tmp = Image.FromFile(f)) return new Bitmap(tmp); }
                catch { }
            }
        }
        return null;
    }

    public static void ShowMessage(string text, MessageBoxIcon icon)
    {
        using (var owner = new Form { TopMost = true, ShowInTaskbar = false, Opacity = 0, StartPosition = FormStartPosition.CenterScreen })
        {
            owner.Show();
            owner.Activate();
            MessageBox.Show(owner, text, Program.AppName, MessageBoxButtons.OK, icon);
        }
    }
}

// ---------- Shell helpers ----------

static class Shell
{
    const uint SIGDN_FILESYSPATH = 0x80058000;

    public static string FirstPath(IntPtr itemArrayPtr)
    {
        if (itemArrayPtr == IntPtr.Zero) return null;
        var arr = (IShellItemArray)Marshal.GetObjectForIUnknown(itemArrayPtr);
        try
        {
            uint count;
            arr.GetCount(out count);
            if (count == 0) return null;
            IShellItem item;
            arr.GetItemAt(0, out item);
            try
            {
                IntPtr p;
                if (item.GetDisplayName(SIGDN_FILESYSPATH, out p) != 0) return null;
                try { return Marshal.PtrToStringUni(p); }
                finally { Marshal.FreeCoTaskMem(p); }
            }
            finally { Marshal.ReleaseComObject(item); }
        }
        finally { Marshal.ReleaseComObject(arr); }
    }

    // Finds the folder shown in the given Explorer window, picking the active tab when there are several.
    public static string FolderOfExplorerWindow(IntPtr hwnd)
    {
        IntPtr activeTab = Native.FindWindowEx(hwnd, IntPtr.Zero, "ShellTabWindowClass", null);
        Type t = Type.GetTypeFromProgID("Shell.Application");
        dynamic shell = Activator.CreateInstance(t);
        string fallback = null;
        foreach (dynamic w in shell.Windows())
        {
            try
            {
                if (Convert.ToInt64(w.HWND) != hwnd.ToInt64()) continue;
                string path = w.Document.Folder.Self.Path;
                if (activeTab == IntPtr.Zero) return path;

                var sp = (IServiceProvider)(object)w;
                Guid sid = new Guid("4C96BE40-915C-11CF-99D3-00AA004AE837"); // SID_STopLevelBrowser
                Guid iid = new Guid("00000114-0000-0000-C000-000000000046"); // IOleWindow
                IntPtr p;
                if (sp.QueryService(ref sid, ref iid, out p) == 0)
                {
                    var ow = (IOleWindow)Marshal.GetObjectForIUnknown(p);
                    Marshal.Release(p);
                    IntPtr tabHwnd;
                    ow.GetWindow(out tabHwnd);
                    if (tabHwnd == activeTab) return path;
                }
                if (fallback == null) fallback = path;
            }
            catch (Exception ex) { Log.Write("FolderOfExplorerWindow: " + ex.Message); }
        }
        return fallback;
    }
}

static class Log
{
    public static void Write(string line)
    {
        try
        {
            string path = Path.Combine(Path.GetDirectoryName(Application.ExecutablePath), "log.txt");
            if (File.Exists(path) && new FileInfo(path).Length > 200000) File.Delete(path);
            File.AppendAllText(path, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff") + "  " + line + Environment.NewLine);
        }
        catch { }
    }
}

// ---------- COM interop declarations ----------

[ComImport, Guid("a08ce4d0-fa25-44ab-b57c-c7b1c323e0b9"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
public interface IExplorerCommand
{
    [PreserveSig] int GetTitle(IntPtr psiItemArray, out IntPtr ppszName);
    [PreserveSig] int GetIcon(IntPtr psiItemArray, out IntPtr ppszIcon);
    [PreserveSig] int GetToolTip(IntPtr psiItemArray, out IntPtr ppszInfotip);
    [PreserveSig] int GetCanonicalName(out Guid pguidCommandName);
    [PreserveSig] int GetState(IntPtr psiItemArray, int fOkToBeSlow, out int pCmdState);
    [PreserveSig] int Invoke(IntPtr psiItemArray, IntPtr pbc);
    [PreserveSig] int GetFlags(out int pFlags);
    [PreserveSig] int EnumSubCommands(out IntPtr ppEnum);
}

[ComImport, Guid("00000001-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
public interface IClassFactory
{
    [PreserveSig] int CreateInstance(IntPtr pUnkOuter, ref Guid riid, out IntPtr ppvObject);
    [PreserveSig] int LockServer([MarshalAs(UnmanagedType.Bool)] bool fLock);
}

[ComImport, Guid("b63ea76d-1f85-456f-a19c-48159efa858b"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IShellItemArray
{
    void BindToHandler(IntPtr pbc, ref Guid bhid, ref Guid riid, out IntPtr ppvOut);
    void GetPropertyStore(int flags, ref Guid riid, out IntPtr ppv);
    void GetPropertyDescriptionList(IntPtr keyType, ref Guid riid, out IntPtr ppv);
    void GetAttributes(int attribFlags, uint sfgaoMask, out uint psfgaoAttribs);
    void GetCount(out uint pdwNumItems);
    void GetItemAt(uint dwIndex, out IShellItem ppsi);
    void EnumItems(out IntPtr ppenumShellItems);
}

[ComImport, Guid("43826d1e-e718-42ee-bc55-a1e261c37bfe"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IShellItem
{
    void BindToHandler(IntPtr pbc, ref Guid bhid, ref Guid riid, out IntPtr ppv);
    void GetParent(out IShellItem ppsi);
    [PreserveSig] int GetDisplayName(uint sigdnName, out IntPtr ppszName);
    void GetAttributes(uint sfgaoMask, out uint psfgaoAttribs);
    void Compare(IShellItem psi, uint hint, out int piOrder);
}

[ComImport, Guid("6d5140c1-7436-11ce-8034-00aa006009fa"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IServiceProvider
{
    [PreserveSig] int QueryService(ref Guid guidService, ref Guid riid, out IntPtr ppvObject);
}

[ComImport, Guid("00000114-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IOleWindow
{
    void GetWindow(out IntPtr phwnd);
    void ContextSensitiveHelp([MarshalAs(UnmanagedType.Bool)] bool fEnterMode);
}

static class Native
{
    public const uint CLSCTX_LOCAL_SERVER = 4;
    public const uint REGCLS_MULTIPLEUSE = 1;

    [DllImport("ole32.dll")]
    public static extern int CoRegisterClassObject(ref Guid rclsid, [MarshalAs(UnmanagedType.IUnknown)] object pUnk,
        uint dwClsContext, uint flags, out uint lpdwRegister);
    [DllImport("ole32.dll")] public static extern int CoRevokeClassObject(uint dwRegister);
    [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    public static extern IntPtr FindWindowEx(IntPtr parent, IntPtr childAfter, string className, string windowName);
}
