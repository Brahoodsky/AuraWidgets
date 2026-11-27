using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Interop;
using Microsoft.Win32;

namespace AuraWidgets
{
    public static class NativeDesktop
    {
        private const int GWL_EXSTYLE = -20;
        private const int WS_EX_TOOLWINDOW = 0x00000080;
        private const int WS_EX_APPWINDOW = 0x00040000;
        private const long WS_EX_TOPMOST = 0x00000008;
        private const uint GW_HWNDNEXT = 2;
        private const uint GW_HWNDPREV = 3;
        private const uint SWP_NOSIZE = 0x0001;
        private const uint SWP_NOMOVE = 0x0002;
        private const uint SWP_NOACTIVATE = 0x0010;
        private const uint EVENT_SYSTEM_FOREGROUND = 0x0003;
        private const uint WINEVENT_OUTOFCONTEXT = 0x0000;
        private static readonly IntPtr HWND_TOPMOST = new IntPtr(-1);
        private static readonly IntPtr HWND_NOTOPMOST = new IntPtr(-2);

        public const byte VK_MEDIA_NEXT_TRACK = 0xB0;
        public const byte VK_MEDIA_PREV_TRACK = 0xB1;
        public const byte VK_MEDIA_PLAY_PAUSE = 0xB3;
        private const uint KEYEVENTF_EXTENDEDKEY = 0x0001;
        private const uint KEYEVENTF_KEYUP = 0x0002;
        private const int SPI_SETDESKWALLPAPER = 0x0014;
        private const int SPI_GETDESKWALLPAPER = 0x0073;
        private const int SPIF_UPDATEINIFILE = 0x01;
        private const int SPIF_SENDCHANGE = 0x02;
        public const uint MOD_ALT = 0x0001;
        public const uint MOD_SHIFT = 0x0004;
        public const int WM_HOTKEY = 0x0312;
        public const uint VK_S = 0x53;
        public const uint VK_A = 0x41;

        public delegate void WinEventDelegate(IntPtr hWinEventHook, uint eventType, IntPtr hwnd, int idObject, int idChild, uint dwEventThread, uint dwmsEventTime);

        [StructLayout(LayoutKind.Sequential)]
        private struct RECT
        {
            public int Left;
            public int Top;
            public int Right;
            public int Bottom;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct FILETIME
        {
            public uint dwLowDateTime;
            public uint dwHighDateTime;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
        private class MEMORYSTATUSEX
        {
            public uint dwLength;
            public uint dwMemoryLoad;
            public ulong ullTotalPhys;
            public ulong ullAvailPhys;
            public ulong ullTotalPageFile;
            public ulong ullAvailPageFile;
            public ulong ullTotalVirtual;
            public ulong ullAvailVirtual;
            public ulong ullAvailExtendedVirtual;

            public MEMORYSTATUSEX()
            {
                dwLength = (uint)Marshal.SizeOf(typeof(MEMORYSTATUSEX));
            }
        }

        private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern IntPtr FindWindow(string lpClassName, string lpWindowName);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern IntPtr FindWindowEx(IntPtr hwndParent, IntPtr hwndChildAfter, string lpszClass, string lpszWindow);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool IsWindowVisible(IntPtr hWnd);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetWindowText(IntPtr hWnd, StringBuilder lpString, int nMaxCount);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetWindowTextLength(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

        [DllImport("user32.dll", EntryPoint = "GetWindowLongPtr")]
        private static extern IntPtr GetWindowLongPtr64(IntPtr hWnd, int nIndex);

        [DllImport("user32.dll", EntryPoint = "GetWindowLong")]
        private static extern int GetWindowLong32(IntPtr hWnd, int nIndex);

        [DllImport("user32.dll", EntryPoint = "SetWindowLongPtr")]
        private static extern IntPtr SetWindowLongPtr64(IntPtr hWnd, int nIndex, IntPtr dwNewLong);

        [DllImport("user32.dll", EntryPoint = "SetWindowLong")]
        private static extern int SetWindowLong32(IntPtr hWnd, int nIndex, int dwNewLong);

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);

        [DllImport("user32.dll")]
        private static extern IntPtr GetWindow(IntPtr hWnd, uint uCmd);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetClassName(IntPtr hWnd, StringBuilder lpClassName, int nMaxCount);

        [DllImport("user32.dll")]
        private static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);

        [DllImport("user32.dll")]
        private static extern IntPtr SetWinEventHook(uint eventMin, uint eventMax, IntPtr hmodWinEventProc, WinEventDelegate lpfnWinEventProc, uint idProcess, uint idThread, uint dwFlags);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool UnhookWinEvent(IntPtr hWinEventHook);

        [DllImport("user32.dll")]
        private static extern IntPtr GetThreadDesktop(uint dwThreadId);

        [DllImport("kernel32.dll")]
        private static extern uint GetCurrentThreadId();

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GetUserObjectInformation(IntPtr hObj, int nIndex, byte[] pvInfo, int nLength, out int lpnLengthNeeded);

        [DllImport("user32.dll")]
        private static extern void keybd_event(byte bVk, byte bScan, uint dwFlags, UIntPtr dwExtraInfo);

        [DllImport("kernel32.dll", CharSet = CharSet.Auto, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GlobalMemoryStatusEx([In, Out] MEMORYSTATUSEX lpBuffer);

        [DllImport("kernel32.dll")]
        public static extern ulong GetTickCount64();

        [DllImport("psapi.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool EmptyWorkingSet(IntPtr hProcess);

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GetSystemTimes(out FILETIME lpIdleTime, out FILETIME lpKernelTime, out FILETIME lpUserTime);

        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool SystemParametersInfo(int uAction, int uParam, string lpvParam, int fuWinIni);

        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool SystemParametersInfo(int uAction, int uParam, StringBuilder lpvParam, int fuWinIni);

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool UnregisterHotKey(IntPtr hWnd, int id);

        private static IntPtr GetWindowLongPtrCompat(IntPtr hWnd, int nIndex)
        {
            if (IntPtr.Size == 8) return GetWindowLongPtr64(hWnd, nIndex);
            return new IntPtr(GetWindowLong32(hWnd, nIndex));
        }

        private static IntPtr SetWindowLongPtrCompat(IntPtr hWnd, int nIndex, IntPtr dwNewLong)
        {
            if (IntPtr.Size == 8) return SetWindowLongPtr64(hWnd, nIndex, dwNewLong);
            return new IntPtr(SetWindowLong32(hWnd, nIndex, dwNewLong.ToInt32()));
        }

        public static IntPtr FindDesktopHostHwnd()
        {
            IntPtr found = IntPtr.Zero;
            EnumWindows(delegate(IntPtr topHandle, IntPtr lParam)
            {
                IntPtr shellView = FindWindowEx(topHandle, IntPtr.Zero, "SHELLDLL_DefView", null);
                if (shellView != IntPtr.Zero)
                {
                    found = topHandle;
                    return false;
                }
                return true;
            }, IntPtr.Zero);

            if (found != IntPtr.Zero)
            {
                return found;
            }
            return FindWindow("Progman", null);
        }

        public static string GetWindowClassName(IntPtr hWnd)
        {
            if (hWnd == IntPtr.Zero) return "";
            try
            {
                StringBuilder sb = new StringBuilder(128);
                int len = GetClassName(hWnd, sb, sb.Capacity);
                return len > 0 ? sb.ToString() : "";
            }
            catch
            {
                return "";
            }
        }

        public static bool IsForegroundFullscreen(IntPtr ownHwnd)
        {
            try
            {
                IntPtr fg = GetForegroundWindow();
                if (fg == IntPtr.Zero || fg == ownHwnd) return false;
                if (!IsWindowVisible(fg)) return false;

                string cls = GetWindowClassName(fg);
                if (cls == "Progman" || cls == "WorkerW" || cls == "SHELLDLL_DefView" || cls == "Shell_TrayWnd")
                {
                    return false;
                }

                RECT r;
                if (!GetWindowRect(fg, out r)) return false;
                System.Drawing.Rectangle b = System.Windows.Forms.Screen.PrimaryScreen.Bounds;
                return r.Left <= b.Left + 2 && r.Top <= b.Top + 2 && r.Right >= b.Right - 2 && r.Bottom >= b.Bottom - 2;
            }
            catch
            {
                return false;
            }
        }

        public static bool IsScreenRectCoveredByForeground(IntPtr ownHwnd, int left, int top, int right, int bottom)
        {
            try
            {
                IntPtr fg = GetForegroundWindow();
                if (fg == IntPtr.Zero || fg == ownHwnd || !IsWindowVisible(fg)) return false;

                string cls = GetWindowClassName(fg);
                if (cls == "Progman" || cls == "WorkerW" || cls == "SHELLDLL_DefView" || cls == "Shell_TrayWnd")
                {
                    return false;
                }

                RECT r;
                if (!GetWindowRect(fg, out r)) return false;
                return r.Left <= left && r.Top <= top && r.Right >= right && r.Bottom >= bottom;
            }
            catch
            {
                return false;
            }
        }

        public static string GetCurrentDesktopName()
        {
            try
            {
                IntPtr hDesk = GetThreadDesktop(GetCurrentThreadId());
                if (hDesk == IntPtr.Zero) return "(unknown)";
                int needed = 0;
                GetUserObjectInformation(hDesk, 2, null, 0, out needed);
                if (needed <= 0) return "(unknown)";
                byte[] buf = new byte[needed];
                if (GetUserObjectInformation(hDesk, 2, buf, needed, out needed))
                {
                    return Encoding.Unicode.GetString(buf).TrimEnd('\0');
                }
            }
            catch
            {
            }
            return "(unknown)";
        }

        public static bool TryGetSystemCpuTimes(out ulong idle, out ulong kernel, out ulong user)
        {
            idle = 0;
            kernel = 0;
            user = 0;
            try
            {
                FILETIME ftIdle, ftKernel, ftUser;
                if (GetSystemTimes(out ftIdle, out ftKernel, out ftUser))
                {
                    idle = ((ulong)ftIdle.dwHighDateTime << 32) | ftIdle.dwLowDateTime;
                    kernel = ((ulong)ftKernel.dwHighDateTime << 32) | ftKernel.dwLowDateTime;
                    user = ((ulong)ftUser.dwHighDateTime << 32) | ftUser.dwLowDateTime;
                    return true;
                }
            }
            catch
            {
            }
            return false;
        }

        public static void ApplyToolWindowStyle(Window window)
        {
            if (window == null) return;
            IntPtr hwnd = new WindowInteropHelper(window).Handle;
            if (hwnd == IntPtr.Zero) return;

            long exStyle = GetWindowLongPtrCompat(hwnd, GWL_EXSTYLE).ToInt64();
            exStyle |= WS_EX_TOOLWINDOW;
            exStyle &= ~((long)WS_EX_APPWINDOW);
            SetWindowLongPtrCompat(hwnd, GWL_EXSTYLE, new IntPtr(exStyle));
        }

        public static void PlaceAboveDesktop(Window window, bool alwaysOnTop, IList<IntPtr> ownWidgetHandles)
        {
            if (window == null) return;
            IntPtr hwnd = new WindowInteropHelper(window).Handle;
            if (hwnd == IntPtr.Zero) return;

            if (alwaysOnTop)
            {
                window.Topmost = true;
                SetWindowPos(hwnd, HWND_TOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
                return;
            }

            window.Topmost = false;
            IntPtr desktopHost = FindDesktopHostHwnd();
            if (desktopHost == IntPtr.Zero)
            {
                SetWindowPos(hwnd, HWND_NOTOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
                return;
            }

            IntPtr insertAfter = IntPtr.Zero;
            IntPtr cur = GetWindow(desktopHost, GW_HWNDPREV);
            int guard = 0;
            while (cur != IntPtr.Zero && guard < 1000)
            {
                guard++;
                if (cur != hwnd && !ContainsHandle(ownWidgetHandles, cur) && IsWindowVisible(cur))
                {
                    string cls = GetWindowClassName(cur);
                    if (cls != "WorkerW" && cls != "Progman")
                    {
                        RECT cr;
                        if (!GetWindowRect(cur, out cr) || (cr.Right - cr.Left > 0 && cr.Bottom - cr.Top > 0))
                        {
                            insertAfter = cur;
                            break;
                        }
                    }
                }
                cur = GetWindow(cur, GW_HWNDPREV);
            }

            if (insertAfter == IntPtr.Zero)
            {
                SetWindowPos(hwnd, HWND_NOTOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
                return;
            }

            long targetEx = GetWindowLongPtrCompat(insertAfter, GWL_EXSTYLE).ToInt64();
            if ((targetEx & WS_EX_TOPMOST) != 0)
            {
                SetWindowPos(hwnd, HWND_NOTOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
            }
            else if (GetWindow(hwnd, GW_HWNDPREV) != insertAfter)
            {
                SetWindowPos(hwnd, insertAfter, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
            }
        }

        private static bool ContainsHandle(IList<IntPtr> handles, IntPtr target)
        {
            if (handles == null) return false;
            for (int i = 0; i < handles.Count; i++)
            {
                if (handles[i] == target) return true;
            }
            return false;
        }

        public static void WriteStartupLog(string message)
        {
            try
            {
                string dir = SettingsStore.SettingsDirectory;
                if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
                string logPath = Path.Combine(dir, "startup.log");
                File.WriteAllText(logPath, message ?? "", new UTF8Encoding(false));
            }
            catch
            {
            }
        }

        public static void AppendErrorLog(string context, Exception ex)
        {
            try
            {
                string dir = SettingsStore.SettingsDirectory;
                if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
                string errPath = Path.Combine(dir, "error.log");
                if (File.Exists(errPath) && new FileInfo(errPath).Length > 65536)
                {
                    File.Delete(errPath);
                }
                string entry = string.Format("[{0:yyyy-MM-dd HH:mm:ss}] {1}: {2}\r\n", DateTime.Now, context, ex != null ? ex.ToString() : "null");
                File.AppendAllText(errPath, entry, new UTF8Encoding(false));
            }
            catch
            {
            }
        }

        public class DesktopForegroundWatcher
        {
            private WinEventDelegate _proc;
            private IntPtr _hook;
            private Action _onDesktopActivated;

            public DesktopForegroundWatcher(Action onDesktopActivated)
            {
                _onDesktopActivated = onDesktopActivated;
                _proc = new WinEventDelegate(OnWinEvent);
                _hook = SetWinEventHook(EVENT_SYSTEM_FOREGROUND, EVENT_SYSTEM_FOREGROUND, IntPtr.Zero, _proc, 0, 0, WINEVENT_OUTOFCONTEXT);
            }

            private void OnWinEvent(IntPtr hWinEventHook, uint eventType, IntPtr hwnd, int idObject, int idChild, uint dwEventThread, uint dwmsEventTime)
            {
                if (hwnd == IntPtr.Zero) return;
                string cls = GetWindowClassName(hwnd);
                if (cls == "WorkerW" || cls == "Progman" || cls == "SHELLDLL_DefView")
                {
                    if (_onDesktopActivated != null)
                    {
                        _onDesktopActivated();
                    }
                }
            }

            public void Stop()
            {
                if (_hook != IntPtr.Zero)
                {
                    try { UnhookWinEvent(_hook); } catch { }
                    _hook = IntPtr.Zero;
                }
                _proc = null;
            }
        }

        public static void SendMediaKey(byte vk)
        {
            keybd_event(vk, 0, KEYEVENTF_EXTENDEDKEY, UIntPtr.Zero);
            keybd_event(vk, 0, KEYEVENTF_EXTENDEDKEY | KEYEVENTF_KEYUP, UIntPtr.Zero);
        }

        public static void GetMemoryStatus(out double totalGb, out double usedGb, out double freeGb, out int loadPercent)
        {
            MEMORYSTATUSEX mem = new MEMORYSTATUSEX();
            if (GlobalMemoryStatusEx(mem) && mem.ullTotalPhys > 0)
            {
                totalGb = mem.ullTotalPhys / (1024.0 * 1024.0 * 1024.0);
                freeGb = mem.ullAvailPhys / (1024.0 * 1024.0 * 1024.0);
                usedGb = Math.Max(0.0, totalGb - freeGb);
                loadPercent = (int)mem.dwMemoryLoad;
            }
            else
            {
                totalGb = 0;
                usedGb = 0;
                freeGb = 0;
                loadPercent = 0;
            }
        }

        public static double TrimAccessibleProcessesMemory()
        {
            MEMORYSTATUSEX before = new MEMORYSTATUSEX();
            GlobalMemoryStatusEx(before);

            Process[] procs = Process.GetProcesses();
            for (int i = 0; i < procs.Length; i++)
            {
                Process p = procs[i];
                try
                {
                    EmptyWorkingSet(p.Handle);
                }
                catch
                {
                }
                finally
                {
                    try { p.Dispose(); } catch { }
                }
            }

            try
            {
                GC.Collect();
                GC.WaitForPendingFinalizers();
                GC.Collect();
            }
            catch
            {
            }

            MEMORYSTATUSEX after = new MEMORYSTATUSEX();
            GlobalMemoryStatusEx(after);

            if (after.ullAvailPhys > before.ullAvailPhys)
            {
                return (after.ullAvailPhys - before.ullAvailPhys) / (1024.0 * 1024.0);
            }
            return 0.0;
        }

        public static void CleanUserTempFiles(out int deletedFiles, out double freedMb)
        {
            deletedFiles = 0;
            long freedBytes = 0;
            string tempDir = Path.GetTempPath();

            try
            {
                string[] files = Directory.GetFiles(tempDir, "*", SearchOption.TopDirectoryOnly);
                for (int i = 0; i < files.Length; i++)
                {
                    try
                    {
                        FileInfo fi = new FileInfo(files[i]);
                        if (fi.Exists)
                        {
                            long size = fi.Length;
                            fi.Delete();
                            freedBytes += size;
                            deletedFiles++;
                        }
                    }
                    catch
                    {
                    }
                }

                string[] dirs = Directory.GetDirectories(tempDir);
                for (int i = 0; i < dirs.Length; i++)
                {
                    try
                    {
                        DirectoryInfo di = new DirectoryInfo(dirs[i]);
                        string nameLower = di.Name.ToLowerInvariant();
                        if (nameLower.Contains("aurawidgets")) continue;

                        FileInfo[] subFiles = di.GetFiles("*", SearchOption.AllDirectories);
                        for (int j = 0; j < subFiles.Length; j++)
                        {
                            try
                            {
                                long sz = subFiles[j].Length;
                                subFiles[j].Delete();
                                freedBytes += sz;
                                deletedFiles++;
                            }
                            catch
                            {
                            }
                        }

                        try
                        {
                            if (di.GetFileSystemInfos().Length == 0)
                            {
                                di.Delete(false);
                            }
                        }
                        catch
                        {
                        }
                    }
                    catch
                    {
                    }
                }
            }
            catch
            {
            }

            freedMb = freedBytes / (1024.0 * 1024.0);
        }

        public static MediaTrackInfo DetectMediaFromWindows()
        {
            MediaTrackInfo fallback = null;
            try
            {
                EnumWindows(delegate(IntPtr hWnd, IntPtr lParam)
                {
                    if (!IsWindowVisible(hWnd)) return true;
                    int len = GetWindowTextLength(hWnd);
                    if (len <= 0) return true;

                    StringBuilder sb = new StringBuilder(len + 1);
                    GetWindowText(hWnd, sb, sb.Capacity);
                    string title = sb.ToString().Trim();
                    if (string.IsNullOrEmpty(title)) return true;

                    uint pid = 0;
                    GetWindowThreadProcessId(hWnd, out pid);
                    string procName = "";
                    try
                    {
                        using (Process p = Process.GetProcessById((int)pid))
                        {
                            procName = p.ProcessName.ToLowerInvariant();
                        }
                    }
                    catch
                    {
                        return true;
                    }

                    if (procName == "spotify")
                    {
                        if (!title.Equals("Spotify", StringComparison.OrdinalIgnoreCase) &&
                            !title.Equals("Spotify Free", StringComparison.OrdinalIgnoreCase) &&
                            !title.Equals("Spotify Premium", StringComparison.OrdinalIgnoreCase))
                        {
                            MediaTrackInfo info = new MediaTrackInfo();
                            info.SourceName = "Spotify";
                            info.IsPlaying = true;
                            info.HasMedia = true;
                            int sep = title.IndexOf(" - ", StringComparison.Ordinal);
                            if (sep > 0)
                            {
                                info.Artist = title.Substring(0, sep).Trim();
                                info.Title = title.Substring(sep + 3).Trim();
                            }
                            else
                            {
                                info.Title = title;
                                info.Artist = "Spotify";
                            }
                            fallback = info;
                            return false;
                        }
                    }

                    if (procName == "chrome" || procName == "msedge" || procName == "brave" || procName == "opera" || procName == "firefox")
                    {
                        if (title.IndexOf("YouTube", StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            string clean = StripBrowserAndYouTubeSuffix(title);
                            if (!string.IsNullOrWhiteSpace(clean) && !clean.Equals("YouTube", StringComparison.OrdinalIgnoreCase))
                            {
                                MediaTrackInfo info = new MediaTrackInfo();
                                info.Title = clean;
                                info.Artist = "YouTube";
                                info.SourceName = "YouTube";
                                info.IsPlaying = false;
                                info.HasMedia = true;
                                fallback = info;
                                return false;
                            }
                        }
                        else if (title.IndexOf("Spotify", StringComparison.OrdinalIgnoreCase) >= 0 && title.IndexOf(" - ", StringComparison.Ordinal) >= 0)
                        {
                            string clean = StripBrowserSuffix(title);
                            if (!string.IsNullOrWhiteSpace(clean))
                            {
                                MediaTrackInfo info = new MediaTrackInfo();
                                info.Title = clean;
                                info.Artist = "Spotify Web";
                                info.SourceName = "Spotify";
                                info.IsPlaying = false;
                                info.HasMedia = true;
                                fallback = info;
                                return false;
                            }
                        }
                    }

                    return true;
                }, IntPtr.Zero);
            }
            catch
            {
            }

            return fallback;
        }

        private static string StripBrowserSuffix(string title)
        {
            string[] suffixes = new string[]
            {
                " - Google Chrome",
                " - Microsoft Edge",
                " - Brave",
                " - Opera",
                " — Mozilla Firefox",
                " - Mozilla Firefox"
            };
            for (int i = 0; i < suffixes.Length; i++)
            {
                if (title.EndsWith(suffixes[i], StringComparison.OrdinalIgnoreCase))
                {
                    return title.Substring(0, title.Length - suffixes[i].Length).Trim();
                }
            }
            return title;
        }

        private static string StripBrowserAndYouTubeSuffix(string title)
        {
            string s = StripBrowserSuffix(title);
            string[] ytSuffixes = new string[] { " - YouTube Music", " - YouTube" };
            for (int i = 0; i < ytSuffixes.Length; i++)
            {
                if (s.EndsWith(ytSuffixes[i], StringComparison.OrdinalIgnoreCase))
                {
                    s = s.Substring(0, s.Length - ytSuffixes[i].Length).Trim();
                }
            }
            return s;
        }

        public static string GetCurrentWallpaperPath()
        {
            try
            {
                StringBuilder sb = new StringBuilder(260);
                if (SystemParametersInfo(SPI_GETDESKWALLPAPER, sb.Capacity, sb, 0))
                {
                    string p = sb.ToString().Trim();
                    if (!string.IsNullOrEmpty(p)) return p;
                }
            }
            catch
            {
            }

            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(@"Control Panel\Desktop", false))
                {
                    if (key != null)
                    {
                        object val = key.GetValue("WallPaper");
                        if (val != null) return val.ToString().Trim();
                    }
                }
            }
            catch
            {
            }

            return "";
        }

        public static bool SetDesktopWallpaper(string imagePath)
        {
            if (string.IsNullOrWhiteSpace(imagePath) || !File.Exists(imagePath))
            {
                return false;
            }

            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(@"Control Panel\Desktop", true))
                {
                    if (key != null)
                    {
                        key.SetValue("WallpaperStyle", "10");
                        key.SetValue("TileWallpaper", "0");
                    }
                }
            }
            catch
            {
            }

            try
            {
                return SystemParametersInfo(SPI_SETDESKWALLPAPER, 0, imagePath, SPIF_UPDATEINIFILE | SPIF_SENDCHANGE);
            }
            catch
            {
                return false;
            }
        }
    }

    public static class AudioVolumeController
    {
        [ComImport]
        [Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
        private class MMDeviceEnumeratorComObject
        {
        }

        [ComImport]
        [Guid("A95664D2-9614-4F35-A746-DE8DB63617E6")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IMMDeviceEnumerator
        {
            int EnumAudioEndpoints(int dataFlow, int dwStateMask, out IntPtr ppDevices);
            int GetDefaultAudioEndpoint(int dataFlow, int role, out IMMDevice ppEndpoint);
            int GetDevice([MarshalAs(UnmanagedType.LPWStr)] string pwstrId, out IMMDevice ppDevice);
            int RegisterEndpointNotificationCallback(IntPtr pClient);
            int UnregisterEndpointNotificationCallback(IntPtr pClient);
        }

        [ComImport]
        [Guid("D666063F-1587-4E43-81F1-B948E807363F")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IMMDevice
        {
            int Activate(ref Guid iid, int dwClsCtx, IntPtr pActivationParams, [MarshalAs(UnmanagedType.IUnknown)] out object ppInterface);
            int OpenPropertyStore(int stgmAccess, out IntPtr ppProperties);
            int GetId([MarshalAs(UnmanagedType.LPWStr)] out string ppstrId);
            int GetState(out int pdwState);
        }

        [ComImport]
        [Guid("5CDF2C82-841E-4546-9722-0CF74078229A")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IAudioEndpointVolume
        {
            int RegisterControlChangeNotify(IntPtr pNotify);
            int UnregisterControlChangeNotify(IntPtr pNotify);
            int GetChannelCount(out uint pnChannelCount);
            int SetMasterVolumeLevel(float fLevelDB, IntPtr pguidEventContext);
            int SetMasterVolumeLevelScalar(float fLevel, IntPtr pguidEventContext);
            int GetMasterVolumeLevel(out float pfLevelDB);
            int GetMasterVolumeLevelScalar(out float pfLevel);
            int SetChannelVolumeLevel(uint nChannel, float fLevelDB, IntPtr pguidEventContext);
            int SetChannelVolumeLevelScalar(uint nChannel, float fLevel, IntPtr pguidEventContext);
            int GetChannelVolumeLevel(uint nChannel, out float pfLevelDB);
            int GetChannelVolumeLevelScalar(uint nChannel, out float pfLevel);
            int SetMute([MarshalAs(UnmanagedType.Bool)] bool bMute, IntPtr pguidEventContext);
            int GetMute([MarshalAs(UnmanagedType.Bool)] out bool pbMute);
            int GetVolumeStepInfo(out uint pnStep, out uint pnStepCount);
            int VolumeStepUp(IntPtr pguidEventContext);
            int VolumeStepDown(IntPtr pguidEventContext);
            int QueryHardwareSupport(out uint pdwHardwareSupportMask);
            int GetVolumeRange(out float pflVolumeMindB, out float pflVolumeMaxdB, out float pflVolumeIncrementdB);
        }

        private static IAudioEndpointVolume GetEndpointVolume()
        {
            IMMDeviceEnumerator enumerator = null;
            IMMDevice device = null;
            try
            {
                enumerator = (IMMDeviceEnumerator)new MMDeviceEnumeratorComObject();
                // eRender = 0, eMultimedia = 1
                int hr = enumerator.GetDefaultAudioEndpoint(0, 1, out device);
                if (hr != 0 || device == null) return null;

                Guid iid = new Guid("5CDF2C82-841E-4546-9722-0CF74078229A");
                object endpointObj;
                hr = device.Activate(ref iid, 23, IntPtr.Zero, out endpointObj);
                if (hr != 0) return null;

                return endpointObj as IAudioEndpointVolume;
            }
            catch
            {
                return null;
            }
            finally
            {
                if (device != null) try { Marshal.ReleaseComObject(device); } catch { }
                if (enumerator != null) try { Marshal.ReleaseComObject(enumerator); } catch { }
            }
        }

        public static void GetVolumeState(out int percent, out bool muted)
        {
            percent = 50;
            muted = false;
            IAudioEndpointVolume ep = GetEndpointVolume();
            if (ep == null) return;
            try
            {
                float level;
                ep.GetMasterVolumeLevelScalar(out level);
                percent = (int)Math.Round(Math.Max(0f, Math.Min(1f, level)) * 100f);
                ep.GetMute(out muted);
            }
            catch
            {
            }
            finally
            {
                try { Marshal.ReleaseComObject(ep); } catch { }
            }
        }

        public static int GetVolumePercent()
        {
            IAudioEndpointVolume ep = GetEndpointVolume();
            if (ep == null) return 50;
            try
            {
                float level;
                ep.GetMasterVolumeLevelScalar(out level);
                return (int)Math.Round(Math.Max(0f, Math.Min(1f, level)) * 100f);
            }
            catch
            {
                return 50;
            }
            finally
            {
                try { Marshal.ReleaseComObject(ep); } catch { }
            }
        }

        public static void SetVolumePercent(int percent)
        {
            IAudioEndpointVolume ep = GetEndpointVolume();
            if (ep == null) return;
            try
            {
                float level = Math.Max(0f, Math.Min(100f, percent)) / 100f;
                ep.SetMasterVolumeLevelScalar(level, IntPtr.Zero);
                if (percent > 0)
                {
                    bool muted;
                    ep.GetMute(out muted);
                    if (muted)
                    {
                        ep.SetMute(false, IntPtr.Zero);
                    }
                }
            }
            catch
            {
            }
            finally
            {
                try { Marshal.ReleaseComObject(ep); } catch { }
            }
        }

        public static bool GetMute()
        {
            IAudioEndpointVolume ep = GetEndpointVolume();
            if (ep == null) return false;
            try
            {
                bool muted;
                ep.GetMute(out muted);
                return muted;
            }
            catch
            {
                return false;
            }
            finally
            {
                try { Marshal.ReleaseComObject(ep); } catch { }
            }
        }

        public static bool ToggleMute()
        {
            IAudioEndpointVolume ep = GetEndpointVolume();
            if (ep == null) return false;
            try
            {
                bool muted;
                ep.GetMute(out muted);
                bool next = !muted;
                ep.SetMute(next, IntPtr.Zero);
                return next;
            }
            catch
            {
                return false;
            }
            finally
            {
                try { Marshal.ReleaseComObject(ep); } catch { }
            }
        }
    }

    public static class AutoStartManager
    {
        private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string AppValueName = "AuraWidgets";

        public static bool IsEnabled()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RunKeyPath, false))
                {
                    if (key == null) return false;
                    object val = key.GetValue(AppValueName);
                    return val != null && !string.IsNullOrWhiteSpace(val.ToString());
                }
            }
            catch
            {
                return false;
            }
        }

        public static void SetEnabled(bool enabled, string exePath)
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RunKeyPath, true))
                {
                    if (key == null) return;
                    if (enabled)
                    {
                        key.SetValue(AppValueName, "\"" + exePath + "\"");
                    }
                    else
                    {
                        key.DeleteValue(AppValueName, false);
                    }
                }
            }
            catch
            {
            }
        }
    }

    public static class TrayIconFactory
    {
        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool DestroyIcon(IntPtr hIcon);

        public static Icon CreateIcon()
        {
            using (Bitmap bmp = new Bitmap(32, 32))
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(Color.Transparent);

                using (GraphicsPath bgPath = CreateRoundedRect(new RectangleF(1, 1, 30, 30), 8))
                using (LinearGradientBrush bgBrush = new LinearGradientBrush(
                    new PointF(0, 0),
                    new PointF(32, 32),
                    Color.FromArgb(255, 59, 130, 246),
                    Color.FromArgb(255, 14, 165, 233)))
                {
                    g.FillPath(bgBrush, bgPath);
                    using (Pen rim = new Pen(Color.FromArgb(180, 255, 255, 255), 1.2f))
                    {
                        g.DrawPath(rim, bgPath);
                    }
                }

                using (SolidBrush paneBrush = new SolidBrush(Color.FromArgb(238, 255, 255, 255)))
                {
                    FillRounded(g, paneBrush, new RectangleF(6, 6, 9, 9), 2.5f);
                    FillRounded(g, paneBrush, new RectangleF(17, 6, 9, 9), 2.5f);
                    FillRounded(g, paneBrush, new RectangleF(6, 17, 9, 9), 2.5f);
                    FillRounded(g, paneBrush, new RectangleF(17, 17, 9, 9), 2.5f);
                }

                IntPtr hIcon = bmp.GetHicon();
                try
                {
                    using (Icon tmp = Icon.FromHandle(hIcon))
                    {
                        return (Icon)tmp.Clone();
                    }
                }
                finally
                {
                    DestroyIcon(hIcon);
                }
            }
        }

        private static void FillRounded(Graphics g, Brush brush, RectangleF rect, float radius)
        {
            using (GraphicsPath path = CreateRoundedRect(rect, radius))
            {
                g.FillPath(brush, path);
            }
        }

        private static GraphicsPath CreateRoundedRect(RectangleF rect, float radius)
        {
            GraphicsPath path = new GraphicsPath();
            float d = radius * 2f;
            path.AddArc(rect.X, rect.Y, d, d, 180, 90);
            path.AddArc(rect.Right - d, rect.Y, d, d, 270, 90);
            path.AddArc(rect.Right - d, rect.Bottom - d, d, d, 0, 90);
            path.AddArc(rect.X, rect.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }
    }
}
