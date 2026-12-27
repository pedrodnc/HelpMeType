using System.Runtime.InteropServices;
using System.Text;

namespace Corrector.App;

static unsafe partial class Nativo
{
    public const int WH_KEYBOARD_LL = 13, WH_MOUSE_LL = 14, WM_KEYDOWN = 0x100, WM_SYSKEYDOWN = 0x104, WM_TIMER = 0x113, WM_APP = 0x8000, WM_QUIT = 0x12;
    public const uint LLKHF_INJECTED = 0x10, KEYEVENTF_KEYUP = 2, KEYEVENTF_UNICODE = 4, KEYEVENTF_EXTENDEDKEY = 1;
    public const int VK_BACK = 8, VK_TAB = 9, VK_RETURN = 13, VK_SHIFT = 16, VK_CONTROL = 17, VK_MENU = 18, VK_CAPITAL = 20, VK_ESCAPE = 27, VK_SPACE = 32,
        VK_LWIN = 0x5B, VK_RWIN = 0x5C, VK_APPS = 0x5D, VK_LSHIFT = 0xA0, VK_RSHIFT = 0xA1, VK_LCONTROL = 0xA2, VK_RCONTROL = 0xA3, VK_LMENU = 0xA4, VK_RMENU = 0xA5, VK_PACKET = 0xE7;

    [StructLayout(LayoutKind.Sequential)] public struct KBDLLHOOKSTRUCT { public uint vkCode, scanCode, flags, time; public nuint dwExtraInfo; }
    [StructLayout(LayoutKind.Sequential)] public struct KEYBDINPUT { public ushort wVk, wScan; public uint dwFlags, time; public nuint dwExtraInfo; }
    [StructLayout(LayoutKind.Explicit, Size = 40)] public struct INPUT { [FieldOffset(0)] public uint type; [FieldOffset(8)] public KEYBDINPUT ki; }
    [StructLayout(LayoutKind.Sequential)] public struct MSG { public nint hwnd; public uint message; public nint wParam, lParam; public uint time; public int x, y; }
    [StructLayout(LayoutKind.Sequential)] public struct GUITHREADINFO { public int cbSize, flags; public nint hwndActive, hwndFocus, hwndCapture, hwndMenuOwner, hwndMoveSize, hwndCaret; public int l, t, r, b; }
    [StructLayout(LayoutKind.Sequential)] public struct LASTINPUTINFO { public uint cbSize, dwTime; }

    public delegate nint HookProc(int code, nint w, nint l);
    public delegate void WinEventProc(nint h, uint ev, nint hwnd, int obj, int child, uint thread, uint time);
    public delegate bool EnumProc(nint hwnd, nint l);

    [DllImport("user32.dll", SetLastError = true, EntryPoint = "SetWindowsHookExW")] public static extern nint SetWindowsHookEx(int id, HookProc p, nint mod, uint thread);
    [DllImport("user32.dll")] public static extern bool UnhookWindowsHookEx(nint h);
    [DllImport("user32.dll")] public static extern nint CallNextHookEx(nint h, int code, nint w, nint l);
    [DllImport("user32.dll")] public static extern nint SetWinEventHook(uint min, uint max, nint mod, WinEventProc p, uint pid, uint thread, uint flags);
    [DllImport("user32.dll", SetLastError = true)] public static extern uint SendInput(uint n, INPUT* p, int size);
    [DllImport("user32.dll", EntryPoint = "GetMessageW")] public static extern int GetMessage(out MSG m, nint h, uint a, uint b);
    [DllImport("user32.dll", EntryPoint = "DispatchMessageW")] public static extern nint DispatchMessage(in MSG m);
    [DllImport("user32.dll", EntryPoint = "PostThreadMessageW")] public static extern bool PostThreadMessage(uint t, uint m, nint w, nint l);
    [DllImport("user32.dll")] public static extern nuint SetTimer(nint h, nuint id, uint ms, nint p);
    [DllImport("user32.dll")] public static extern nint GetForegroundWindow();
    [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(nint h, out uint pid);
    [DllImport("user32.dll")] public static extern nint GetKeyboardLayout(uint thread);
    [DllImport("user32.dll")] public static extern short GetAsyncKeyState(int vk);
    [DllImport("user32.dll")] public static extern short GetKeyState(int vk);
    [DllImport("user32.dll")] public static extern int ToUnicodeEx(uint vk, uint sc, byte* estado, char* buf, int n, uint flags, nint hkl);
    [DllImport("user32.dll")] public static extern bool GetGUIThreadInfo(uint t, ref GUITHREADINFO i);
    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] public static extern nint GetWindowLongPtr(nint h, int i);
    [DllImport("user32.dll", EntryPoint = "GetClassNameW", CharSet = CharSet.Unicode)] public static extern int GetClassName(nint h, StringBuilder s, int n);
    [DllImport("user32.dll")] public static extern bool GetLastInputInfo(ref LASTINPUTINFO i);
    [DllImport("user32.dll")] public static extern bool EnumChildWindows(nint h, EnumProc p, nint l);
    [DllImport("kernel32.dll")] public static extern uint GetCurrentThreadId();
    [DllImport("kernel32.dll", EntryPoint = "GetModuleHandleW", CharSet = CharSet.Unicode)] public static extern nint GetModuleHandle(string? n);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern bool QueryFullProcessImageName(nint h, uint f, StringBuilder s, ref int n);
    [DllImport("kernel32.dll")] static extern nint OpenProcess(uint a, bool b, uint pid);
    [DllImport("kernel32.dll")] static extern bool CloseHandle(nint h);

    public static bool Pulsada(int vk) => (GetAsyncKeyState(vk) & 0x8000) != 0;

    static string NombreProceso(uint pid)
    {
        nint h = OpenProcess(0x1000, false, pid); if (h == 0) return "";
        try { var s = new StringBuilder(1024); int n = s.Capacity; return QueryFullProcessImageName(h, 0, s, ref n) ? Path.GetFileName(s.ToString()) : ""; }
        finally { CloseHandle(h); }
    }

    /// <summary>Ejecutable real de una ventana; en apps UWP mira dentro de ApplicationFrameHost.</summary>
    public static string ProcesoDe(nint hwnd)
    {
        if (hwnd == 0) return ""; GetWindowThreadProcessId(hwnd, out uint pid); string n = NombreProceso(pid);
        if (!n.Equals("ApplicationFrameHost.exe", StringComparison.OrdinalIgnoreCase)) return n;
        EnumProc p = (h, _) => { GetWindowThreadProcessId(h, out uint q); if (q == pid) return true; n = NombreProceso(q); return false; };
        EnumChildWindows(hwnd, p, 0); GC.KeepAlive(p); return n;
    }
}
