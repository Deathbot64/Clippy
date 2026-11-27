using System;
using Clippy.Services;
using System.IO;
using System.Runtime.InteropServices;
using WinUIEx;
using WinUIEx.Messaging;

namespace Clippy
{
    // Windows calls into these to manage the notification-area ("tray") icon.
    internal static class TrayNative
    {
        public const uint CallbackMessage = 0x8001; // WM_APP + 1: what Windows sends us about the icon
        public const uint NIM_ADD = 0;
        public const uint NIM_DELETE = 2;
        public const uint NIF_MESSAGE = 0x1;
        public const uint NIF_ICON = 0x2;
        public const uint NIF_TIP = 0x4;
        public const uint WM_LBUTTONUP = 0x0202;
        public const uint WM_RBUTTONUP = 0x0205;

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        public struct NotifyIconData
        {
            public int cbSize;
            public IntPtr hWnd;
            public uint uID;
            public uint uFlags;
            public uint uCallbackMessage;
            public IntPtr hIcon;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
            public string szTip;
            public uint dwState;
            public uint dwStateMask;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)]
            public string szInfo;
            public uint uVersion;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)]
            public string szInfoTitle;
            public uint dwInfoFlags;
            public Guid guidItem;
            public IntPtr hBalloonIcon;
        }

        [DllImport("shell32.dll", EntryPoint = "Shell_NotifyIconW", CharSet = CharSet.Unicode)]
        public static extern bool ShellNotifyIcon(uint message, ref NotifyIconData data);

        [DllImport("user32.dll", EntryPoint = "LoadImageW", CharSet = CharSet.Unicode)]
        public static extern IntPtr LoadImage(IntPtr instance, string name, uint type, int width, int height, uint flags);

        [DllImport("user32.dll", EntryPoint = "LoadIconW")]
        public static extern IntPtr LoadIcon(IntPtr instance, IntPtr name);

        [DllImport("user32.dll", EntryPoint = "GetSystemMetrics")]
        public static extern int GetSystemMetrics(int index);

        [DllImport("user32.dll", EntryPoint = "RegisterWindowMessageW", CharSet = CharSet.Unicode)]
        public static extern uint RegisterWindowMessage(string message);

        [DllImport("user32.dll", EntryPoint = "CreatePopupMenu")]
        public static extern IntPtr CreatePopupMenu();

        [DllImport("user32.dll", EntryPoint = "AppendMenuW", CharSet = CharSet.Unicode)]
        public static extern bool AppendMenu(IntPtr menu, uint flags, UIntPtr id, string text);

        [DllImport("user32.dll", EntryPoint = "TrackPopupMenuEx")]
        public static extern uint TrackPopupMenuEx(IntPtr menu, uint flags, int x, int y, IntPtr window, IntPtr parameters);

        [DllImport("user32.dll", EntryPoint = "DestroyMenu")]
        public static extern bool DestroyMenu(IntPtr menu);

        [DllImport("user32.dll", EntryPoint = "SetForegroundWindow")]
        public static extern bool SetForegroundWindow(IntPtr window);

        [DllImport("user32.dll", EntryPoint = "PostMessageW")]
        public static extern bool PostMessage(IntPtr window, uint message, IntPtr wParam, IntPtr lParam);
    }

    public sealed partial class MainWindow
    {
        private bool trayAdded;
        private IntPtr trayIconHandle;
        private uint taskbarCreatedMessage;

        // Puts Clippy's icon in the notification area: click to open/close the chat, right-click for a menu.
        private void SetupTray()
        {
            try
            {
                taskbarCreatedMessage = TrayNative.RegisterWindowMessage("TaskbarCreated");

                Settings.PropertyChanged += (s, e) =>
                {
                    if (e.PropertyName == nameof(SettingsService.TrayClippy))
                    {
                        if (Settings.TrayClippy) AddTrayIcon();
                        else RemoveTrayIcon();
                    }
                };
                AppDomain.CurrentDomain.ProcessExit += (s, e) => RemoveTrayIcon();

                if (Settings.TrayClippy)
                    AddTrayIcon();
            }
            catch (Exception ex)
            {
                App.Log("Tray setup failed", ex);
            }
        }

        private IntPtr LoadTrayIcon()
        {
            int size = TrayNative.GetSystemMetrics(49 /* SM_CXSMICON */);
            if (size <= 0) size = 16;

            var path = Path.Combine(AppContext.BaseDirectory, "Assets", "Clippy", "Clippy.ico");
            if (File.Exists(path))
            {
                // IMAGE_ICON = 1, LR_LOADFROMFILE = 0x10
                var icon = TrayNative.LoadImage(IntPtr.Zero, path, 1, size, size, 0x10);
                if (icon != IntPtr.Zero)
                    return icon;
            }
            App.Log("Tray: Clippy.ico could not be loaded from " + path + ", using the default icon", null);
            return TrayNative.LoadIcon(IntPtr.Zero, (IntPtr)32512 /* IDI_APPLICATION */);
        }

        private void AddTrayIcon()
        {
            try
            {
                if (trayAdded)
                    return;
                if (trayIconHandle == IntPtr.Zero)
                    trayIconHandle = LoadTrayIcon();

                var data = new TrayNative.NotifyIconData
                {
                    hWnd = this.GetWindowHandle(),
                    uID = 1,
                    uFlags = TrayNative.NIF_MESSAGE | TrayNative.NIF_ICON | TrayNative.NIF_TIP,
                    uCallbackMessage = TrayNative.CallbackMessage,
                    hIcon = trayIconHandle,
                    szTip = "Clippy",
                    szInfo = "",
                    szInfoTitle = ""
                };
                data.cbSize = Marshal.SizeOf<TrayNative.NotifyIconData>();

                trayAdded = TrayNative.ShellNotifyIcon(TrayNative.NIM_ADD, ref data);
                App.Log(trayAdded ? "Tray icon added" : "Tray icon could not be added", null);
            }
            catch (Exception ex)
            {
                App.Log("Tray icon failed", ex);
            }
        }

        private void RemoveTrayIcon()
        {
            try
            {
                if (!trayAdded)
                    return;
                var data = new TrayNative.NotifyIconData
                {
                    hWnd = this.GetWindowHandle(),
                    uID = 1,
                    szTip = "",
                    szInfo = "",
                    szInfoTitle = ""
                };
                data.cbSize = Marshal.SizeOf<TrayNative.NotifyIconData>();
                TrayNative.ShellNotifyIcon(TrayNative.NIM_DELETE, ref data);
                trayAdded = false;
            }
            catch (Exception ex)
            {
                App.Log("Removing the tray icon failed", ex);
            }
        }

        // Called for every window message; returns true when it was about the tray icon.
        private bool HandleTrayMessage(WindowMessageEventArgs e)
        {
            uint id = (uint)e.Message.MessageId;

            // Explorer restarted (crashed or was restarted): its icons are gone, so add ours again.
            if (taskbarCreatedMessage != 0 && id == taskbarCreatedMessage)
            {
                trayAdded = false;
                if (Settings.TrayClippy)
                    AddTrayIcon();
                return false;
            }

            if (id != TrayNative.CallbackMessage)
                return false;

            uint mouseMessage = (uint)((long)e.Message.LParam & 0xFFFF);
            try
            {
                if (mouseMessage == TrayNative.WM_LBUTTONUP)
                    ToggleChat();
                else if (mouseMessage == TrayNative.WM_RBUTTONUP)
                    ShowTrayMenu();
            }
            catch (Exception ex)
            {
                App.Log("Tray click failed", ex);
            }

            e.Handled = true;
            e.Result = 0;
            return true;
        }

        private void ShowTrayMenu()
        {
            IntPtr window = this.GetWindowHandle();
            IntPtr menu = TrayNative.CreatePopupMenu();
            try
            {
                TrayNative.AppendMenu(menu, 0, (UIntPtr)1, Clippy.IsClippyEnabled ? "Close chat" : "Open chat");
                TrayNative.AppendMenu(menu, 0, (UIntPtr)2, "Hide Clippy");
                TrayNative.AppendMenu(menu, 0, (UIntPtr)3, "Reset position");
                TrayNative.AppendMenu(menu, 0, (UIntPtr)4, "Settings");
                TrayNative.AppendMenu(menu, 0x800 /* MF_SEPARATOR */, UIntPtr.Zero, null);
                TrayNative.AppendMenu(menu, 0, (UIntPtr)5, "Exit");

                NativeGetCursorPos(out var point);
                TrayNative.SetForegroundWindow(window); // needed or the menu will not close when clicking elsewhere
                // TPM_RETURNCMD | TPM_RIGHTBUTTON | TPM_BOTTOMALIGN
                uint command = TrayNative.TrackPopupMenuEx(menu, 0x100 | 0x2 | 0x20, point.X, point.Y, window, IntPtr.Zero);
                TrayNative.PostMessage(window, 0 /* WM_NULL */, IntPtr.Zero, IntPtr.Zero);

                switch (command)
                {
                    case 1:
                        ToggleChat();
                        break;
                    case 2:
                        this.Hide();
                        break;
                    case 3:
                        Settings.ClearAnchor();
                        Reposition();
                        break;
                    case 4:
                        App.Current.OpenSettings();
                        break;
                    case 5:
                        RemoveTrayIcon();
                        Microsoft.UI.Xaml.Application.Current.Exit();
                        break;
                }
            }
            finally
            {
                TrayNative.DestroyMenu(menu);
            }
        }
    }
}
