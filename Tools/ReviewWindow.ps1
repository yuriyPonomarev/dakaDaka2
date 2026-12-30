# Windows-only. No desktop switch, input injection, overlay or system volume changes.
# The same isolated desktop must pass a native window probe before launching Unity.
if (-not ('RaidWindow' -as [type])) {
Add-Type -TypeDefinition @'
using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

public static class RaidWindow {
    [StructLayout(LayoutKind.Sequential, CharSet=CharSet.Unicode)]
    struct Startup {
        public int size;
        public string reserved, desktop, title;
        public int x, y, width, height, cols, rows, fill, flags;
        public short show, reservedBytes;
        public IntPtr bytes, input, output, error;
    }
    [StructLayout(LayoutKind.Sequential)]
    struct Info { public IntPtr process, thread; public int pid, tid; }

    [DllImport("user32.dll", CharSet=CharSet.Unicode, SetLastError=true)]
    static extern IntPtr CreateDesktop(string name, IntPtr device, IntPtr mode, int flags, int access, IntPtr security);
    [DllImport("user32.dll")] static extern bool CloseDesktop(IntPtr desktop);
    [DllImport("user32.dll", SetLastError=true)] static extern bool SetThreadDesktop(IntPtr desktop);
    [DllImport("user32.dll", SetLastError=true)] static extern IntPtr GetThreadDesktop(int tid);
    [DllImport("kernel32.dll")] static extern int GetCurrentThreadId();
    [DllImport("user32.dll", CharSet=CharSet.Unicode, SetLastError=true)]
    static extern bool GetUserObjectInformation(IntPtr handle, int index, IntPtr data, int length, out int used);
    [DllImport("user32.dll", CharSet=CharSet.Unicode, SetLastError=true)]
    static extern IntPtr CreateWindowEx(int ex, string cls, string name, uint style, int x, int y, int width, int height,
        IntPtr parent, IntPtr menu, IntPtr module, IntPtr data);
    [DllImport("user32.dll")] static extern bool DestroyWindow(IntPtr window);
    [DllImport("kernel32.dll", CharSet=CharSet.Unicode, SetLastError=true)]
    static extern bool CreateProcess(string path, StringBuilder line, IntPtr thread, IntPtr process, bool inherit,
        int flags, IntPtr env, string dir, ref Startup startup, out Info info);
    [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr handle);

    delegate bool Visit(IntPtr window, IntPtr data);
    [DllImport("user32.dll")] static extern bool EnumDesktopWindows(IntPtr desk, Visit visit, IntPtr data);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr window, out int pid);
    [DllImport("user32.dll", CharSet=CharSet.Unicode)] static extern int GetClassName(IntPtr window, StringBuilder cls, int size);

    static void Check(bool success) { if (!success) throw new Win32Exception(Marshal.GetLastWin32Error()); }

    static void CheckDesktop(IntPtr handle, string expected) {
        Check(handle != IntPtr.Zero);
        IntPtr data = Marshal.AllocHGlobal(512);
        try {
            int length;
            Check(GetUserObjectInformation(handle, 2, data, 512, out length)); // UOI_NAME
            if (Marshal.PtrToStringUni(data) != expected) throw new InvalidOperationException("Unexpected review desktop");
            Check(GetUserObjectInformation(handle, 6, data, 512, out length)); // UOI_IO
            if (Marshal.ReadInt32(data) != 0) throw new InvalidOperationException("Refusing active input desktop");
        } finally { Marshal.FreeHGlobal(data); }
    }

    public static Process Start(string path, string arguments) {
        Process child = null;
        Exception error = null;
        var thread = new Thread(delegate() {
            string name = "DakaRaid" + Guid.NewGuid().ToString("N");
            IntPtr initial = GetThreadDesktop(GetCurrentThreadId());
            IntPtr desk = CreateDesktop(name, IntPtr.Zero, IntPtr.Zero, 0, 0xc7, IntPtr.Zero);
            try {
                Check(desk != IntPtr.Zero);
                Check(SetThreadDesktop(desk));
                CheckDesktop(GetThreadDesktop(GetCurrentThreadId()), name);
                // STATIC, WS_EX_NOACTIVATE, no WS_VISIBLE. Test the actual desktop before starting a player.
                IntPtr window = CreateWindowEx(0x08000000, "STATIC", "Raid check", 0x80000000,
                    0, 0, 1, 1, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
                Check(window != IntPtr.Zero);
                Check(DestroyWindow(window));
                CheckDesktop(desk, name);
                if (path == null) return;
                // The non-input desktop is invisible to the user. Unity still needs a drawable
                // surface there. SW_SHOWNOACTIVATE never requests foreground activation.
                var si = new Startup { size = Marshal.SizeOf(typeof(Startup)), desktop = name, flags = 1, show = 4 };
                var line = new StringBuilder("\"" + path + "\" " + arguments);
                Info info;
                Check(CreateProcess(path, line, IntPtr.Zero, IntPtr.Zero, false, 0x08000000, IntPtr.Zero,
                    System.IO.Path.GetDirectoryName(path), ref si, out info));
                try {
                    child = Process.GetProcessById(info.pid);
                    // Retain a handle so ExitCode remains available after Unity exits.
                    if (child.Handle == IntPtr.Zero) throw new InvalidOperationException("Missing child process handle");
                    // Unity can create its window on a thread other than the bootstrap thread.
                    bool located = false;
                    var timer = Stopwatch.StartNew();
                    while (!located && timer.ElapsedMilliseconds < 60000 && !child.HasExited) {
                        CheckDesktop(desk, name);
                        EnumDesktopWindows(desk, delegate(IntPtr w, IntPtr unused) {
                            int pid;
                            GetWindowThreadProcessId(w, out pid);
                            if (pid != info.pid) return true;
                            var cls = new StringBuilder(128);
                            GetClassName(w, cls, cls.Capacity);
                            located = cls.ToString() == "UnityWndClass";
                            return !located;
                        }, IntPtr.Zero);
                        if (!located) Thread.Sleep(100);
                    }
                    if (!located) throw new InvalidOperationException("No Unity window on inactive desktop");
                } finally {
                    CloseHandle(info.process);
                    CloseHandle(info.thread);
                }
            } catch (Exception ex) { error = ex; }
            finally {
                SetThreadDesktop(initial);
                if (desk != IntPtr.Zero) CloseDesktop(desk);
            }
        });
        thread.Start();
        thread.Join();
        if (error != null) {
            if (child != null) {
                if (!child.HasExited) { child.Kill(); child.WaitForExit(); }
                child.Dispose();
            }
            throw new InvalidOperationException("Isolated window verification failed: " + error.Message, error);
        }
        return child;
    }

    public static void CheckWindow() { Start(null, null); }
}
'@
}

function Start-RaidWindow([string]$Path, [string[]]$Options) {
    if (!$Path.EndsWith('\EmberdelveNet.exe', [StringComparison]::OrdinalIgnoreCase) -or
        $Options -notcontains '-ember-window-audio' -or $Options -notcontains '--ember-profile-dir' -or
        $Options -notcontains '-ember-proof-enable-audio') { throw 'Expected an isolated instrumented raid' }
    $prior = $env:DAKADAKA_REVIEW_DESKTOP
    try {
        $env:DAKADAKA_REVIEW_DESKTOP = 'isolated'
        $child = [RaidWindow]::Start($Path,($Options -join ' '))
        Write-Host "Verified inactive review desktop for PID $($child.Id)"
        return $child
    } finally { $env:DAKADAKA_REVIEW_DESKTOP = $prior }
}
