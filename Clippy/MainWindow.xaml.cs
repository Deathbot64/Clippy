using CubeKit.UI.Helpers;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Data;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Navigation;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices.WindowsRuntime;
using Windows.Foundation;
using Windows.Foundation.Collections;
using WinUIEx;
using Windows.Win32;
using WinRT.Interop;
using Clippy.Windows;
using WinUIEx.Messaging;
using Windows.Win32.UI.WindowsAndMessaging;
using Microsoft.UI;
using Clippy.Core.ViewModels;
using Microsoft.Extensions.DependencyInjection;
using Clippy.Services;
using Clippy.Helpers;
using Clippy.Core.Services;
using Windows.UI.Input.Preview.Injection;
using Windows.UI.Input;
using Windows.Devices.Input;
using Windows.System;
using Windows.UI.Core;
using System.Diagnostics.Eventing.Reader;
using TerraFX.Interop.Windows;
using static TerraFX.Interop.Windows.WS;
using static TerraFX.Interop.Windows.Windows;
using static TerraFX.Interop.Windows.GWL;
using static TerraFX.Interop.Windows.SWP;
using static TerraFX.Interop.Windows.SW;
using System.Reflection.Metadata;
// To learn more about WinUI, the WinUI project structure,
// and more about our project templates, see: http://aka.ms/winui-project-info.

namespace Clippy
{
    /// <summary>
    /// An empty window that can be used on its own or navigated to within a Frame.
    /// </summary>
    public sealed partial class MainWindow : WindowEx
    {
        private SettingsService Settings = (SettingsService)App.Current.Services.GetService<ISettingsService>();
        private ClippyViewModel Clippy = App.Current.Services.GetService<ClippyViewModel>();
        WindowMessageMonitor m;

        public MainWindow()
        {
            this.InitializeComponent();

            // The button handles press/release itself, so these must be hooked with handledEventsToo.
            ClippyButton.AddHandler(UIElement.PointerPressedEvent, new PointerEventHandler(ClippyButton_PointerPressed), true);
            ClippyButton.AddHandler(UIElement.PointerReleasedEvent, new PointerEventHandler(ClippyButton_PointerEnded), true);
            ClippyButton.AddHandler(UIElement.PointerCaptureLostEvent, new PointerEventHandler(ClippyButton_PointerEnded), true);
            ClippyButton.AddHandler(UIElement.PointerCanceledEvent, new PointerEventHandler(ClippyButton_PointerEnded), true);

            m = new(this);
            unsafe
            {

				var hwnd = (HWND)this.GetWindowHandle();
				int lExStyle = GetWindowLong(hwnd, GWL_EXSTYLE);
				SetWindowLong(hwnd, GWL_EXSTYLE, lExStyle | WS_EX_LAYERED);
			}
            m.WindowMessageReceived += WindowMessageReceived;

            SystemBackdrop = new TransparentBackdrop();
            Content.Background = new SolidColorBrush(Colors.Red);
            Content.Background = new SolidColorBrush(Colors.Transparent);

            ClippyKeyboardListener.Setup(this);
            SetupTray();

            // Move Clippy when the chosen monitor changes (Settings window or "Move to next monitor").
            Settings.PropertyChanged += (s, e) =>
            {
                if (e.PropertyName == nameof(SettingsService.MonitorIndex))
                {
                    Settings.ClearAnchor(); // picking a monitor puts Clippy back in its default corner
                    Reposition();
                }
            };

            // Start as just Clippy. The view model starts with "chat open", which contradicted the collapsed
            // window and showed the whole chat in an ordinary window with a title bar at launch.
            Clippy.IsClippyEnabled = false;
            Title = "Clippy";
            try
            {
                // No title bar or border, ever: this is an overlay, not a normal window.
                if (AppWindow.Presenter is OverlappedPresenter frame)
                    frame.SetBorderAndTitleBar(false, false);
            }
            catch (Exception ex)
            {
                App.Log("Hiding the window frame failed", ex);
            }

            Collapse();

            // The first time the window is shown, Windows (and the window helper library) can apply their own
            // default size and position over the one chosen above. Place Clippy again once that has happened.
            bool firstActivation = true;
            this.Activated += (s, e) =>
            {
                if (!firstActivation)
                    return;
                firstActivation = false;

                // Apply the start layout now, and twice more shortly after: the window can still be resized
                // by the system or the window library after it first appears. Skipped if you already used Clippy.
                DispatcherQueue.TryEnqueue(() => ApplyStartupLayout());
                foreach (int delayMs in new[] { 400, 1500 })
                {
                    var timer = DispatcherQueue.CreateTimer();
                    timer.Interval = TimeSpan.FromMilliseconds(delayMs);
                    timer.IsRepeating = false;
                    timer.Tick += (t, _) =>
                    {
                        t.Stop();
                        if (!userInteracted)
                            ApplyStartupLayout();
                    };
                    timer.Start();
                }
            };

            this.BringToFront();
			if (Clippy.IsPinned) Pin();
			else Unpin();
			Clippy.PropertyChanged += (object sender, System.ComponentModel.PropertyChangedEventArgs e) =>
            {
                if(e.PropertyName == "IsPinned")
                {
                    if (Clippy.IsPinned) Pin();
                    else Unpin();
                }
            };
        }

		private unsafe void Pin()
        {
			var presenter = this.AppWindow.Presenter as OverlappedPresenter;
            var hwnd = (HWND)this.GetWindowHandle();
			if (presenter is not null) presenter.IsAlwaysOnTop = true;

			// Add the extended window styles for always on top
			int lExStyle = GetWindowLong(hwnd, GWL_EXSTYLE);
			SetWindowLong(hwnd, GWL_EXSTYLE, lExStyle | WS_EX_TOPMOST);

			// Move window to top
			SetWindowPos(hwnd, HWND.HWND_TOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
		}

        private unsafe void Unpin()
        {
			var presenter = this.AppWindow.Presenter as OverlappedPresenter;
			var hwnd = (HWND)this.GetWindowHandle();
			if (presenter is not null) presenter.IsAlwaysOnTop = false;

			// Add the extended window styles for always on top
			int lExStyle = GetWindowLong(hwnd, GWL_EXSTYLE);
			SetWindowLong(hwnd, GWL_EXSTYLE, lExStyle & ~WS_EX_TOPMOST);

			this.BringToFront();
		}

        private void WindowMessageReceived(object? sender, WindowMessageEventArgs e)
        {
            if (HandleTrayMessage(e))
                return;

            if (e.Message.MessageId == PInvoke.WM_ERASEBKGND)
            {
                e.Handled = true;
                e.Result = 1;
            }
        }

        private void Settings_Click(object sender, RoutedEventArgs e)
        {
            App.Current.OpenSettings();
        }

        private Visibility BtoV(bool b) => b ? Visibility.Visible : Visibility.Collapsed;

        // Win+Shift+C: open or close the chat. Clippy himself always stays on screen.
        // If Clippy was hidden with the "Hide" menu entry, the shortcut brings him back first.
        [System.Runtime.InteropServices.DllImport("user32.dll", EntryPoint = "IsWindowVisible")]
        private static extern bool NativeIsWindowVisible(IntPtr hWnd);

        public void ToggleChat()
        {
            if (dragging)
                return;
            userInteracted = true;

            bool wasHidden = !NativeIsWindowVisible(this.GetWindowHandle());
            if (wasHidden)
                this.Show();

            bool open = !Clippy.IsClippyEnabled;
            revertingToggle = true; // we place the window ourselves below
            try
            {
                Clippy.IsClippyEnabled = open;
                ClippyButton.IsChecked = open;
            }
            finally
            {
                revertingToggle = false;
            }

            if (open) Expand();
            else Collapse();

            if (open || wasHidden)
            {
                this.SetForegroundWindow();
                this.BringToFront();
            }
        }

        private bool userInteracted;

        [System.Runtime.InteropServices.DllImport("user32.dll", EntryPoint = "GetWindowLongW")]
        private static extern int NativeGetWindowLong(IntPtr window, int index);

        [System.Runtime.InteropServices.DllImport("user32.dll", EntryPoint = "SetWindowLongW")]
        private static extern int NativeSetWindowLong(IntPtr window, int index, int value);

        [System.Runtime.InteropServices.DllImport("user32.dll", EntryPoint = "SetWindowPos")]
        private static extern bool NativeSetWindowPos(IntPtr window, IntPtr insertAfter, int x, int y, int width, int height, uint flags);

        // Removes every trace of a window frame: the border and caption styles, the edge styles, and the
        // outline and shadow that Windows draws around a framed window. What is left is just Clippy.
        private void StripWindowFrame()
        {
            IntPtr window = this.GetWindowHandle();

            const int GWL_STYLE = -16;
            const int GWL_EXSTYLE = -20;
            // WS_CAPTION | WS_THICKFRAME | WS_BORDER | WS_DLGFRAME
            int style = NativeGetWindowLong(window, GWL_STYLE);
            NativeSetWindowLong(window, GWL_STYLE, style & ~(0x00C00000 | 0x00040000 | 0x00800000 | 0x00400000));
            // WS_EX_DLGMODALFRAME | WS_EX_WINDOWEDGE | WS_EX_CLIENTEDGE | WS_EX_STATICEDGE
            int exStyle = NativeGetWindowLong(window, GWL_EXSTYLE);
            NativeSetWindowLong(window, GWL_EXSTYLE, (exStyle & ~(0x00000001 | 0x00000100 | 0x00000200 | 0x00020000)) | 0x00080000 /* WS_EX_LAYERED */);

            // NOTE: do not call SetLayeredWindowAttributes here. It switches the window from "transparent where
            // the content is transparent" to a flat opaque surface, which showed up as a white box.

            // No outline colour (Windows 11) and no frame or shadow drawing by the desktop window manager.
            uint none = 0xFFFFFFFE; // DWMWA_COLOR_NONE
            NativeDwmSetWindowAttribute(window, 34 /* DWMWA_BORDER_COLOR */, ref none, sizeof(uint));
            uint disabled = 1; // DWMNCRP_DISABLED
            NativeDwmSetWindowAttribute(window, 2 /* DWMWA_NCRENDERING_POLICY */, ref disabled, sizeof(uint));
            uint square = 1; // DWMWCP_DONOTROUND: square corners
            NativeDwmSetWindowAttribute(window, 33 /* DWMWA_WINDOW_CORNER_PREFERENCE */, ref square, sizeof(uint));
            uint noBackdrop = 1; // DWMSBT_NONE: no system backdrop behind the window
            NativeDwmSetWindowAttribute(window, 38 /* DWMWA_SYSTEMBACKDROP_TYPE */, ref noBackdrop, sizeof(uint));

            // Tell Windows the frame changed. SWP_NOMOVE | SWP_NOSIZE | SWP_NOZORDER | SWP_NOACTIVATE | SWP_FRAMECHANGED
            NativeSetWindowPos(window, IntPtr.Zero, 0, 0, 0, 0, 0x0002 | 0x0001 | 0x0004 | 0x0010 | 0x0020);

            App.Log($"Frame removed: style=0x{(uint)NativeGetWindowLong(window, GWL_STYLE):X8} exStyle=0x{(uint)NativeGetWindowLong(window, GWL_EXSTYLE):X8}", null);
        }

        [System.Runtime.InteropServices.DllImport("dwmapi.dll", EntryPoint = "DwmSetWindowAttribute")]
        private static extern int NativeDwmSetWindowAttribute(IntPtr window, int attribute, ref uint value, int size);

        // The "just Clippy, no frame" starting state: chat closed, no title bar, no border, in the corner.
        public void ApplyStartupLayout()
        {
            try
            {
                revertingToggle = true;
                try
                {
                    Clippy.IsClippyEnabled = false;
                    ClippyButton.IsChecked = false;
                }
                finally
                {
                    revertingToggle = false;
                }

                if (AppWindow.Presenter is OverlappedPresenter frame)
                    frame.SetBorderAndTitleBar(false, false);

                // Windows draws a thin outline and shadow around a framed window: remove the frame completely.
                StripWindowFrame();

                Collapse();

                var pos = AppWindow.Position;
                var size = AppWindow.Size;
                App.Log($"Start layout applied: window is now ({pos.X},{pos.Y} {size.Width}x{size.Height})", null);
            }
            catch (Exception ex)
            {
                App.Log("Start layout failed", ex);
            }
        }

        private void Clippy_Checked(object sender, RoutedEventArgs e)
        {
            if (dragging || revertingToggle) return; // the release of a drag is not a click
            Expand();
        }

        private void Clippy_Unchecked(object sender, RoutedEventArgs e)
        {
            if (dragging || revertingToggle) return;
            Collapse();
        }

        private bool revertingToggle;

        [System.Runtime.InteropServices.DllImport("user32.dll", EntryPoint = "GetDpiForWindow")]
        private static extern uint NativeGetDpiForWindow(IntPtr hwnd);

        // ---- Where Clippy lives ------------------------------------------------------------------
        // Dragging Clippy saves the screen position of the window's bottom-right corner. That corner
        // stays put when the chat opens and closes. With nothing saved - or after "Move to next monitor"
        // or "Reset position" - Clippy sits in the default corner of the chosen monitor.

        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
        private struct NativePoint
        {
            public int X;
            public int Y;
        }

        [System.Runtime.InteropServices.DllImport("user32.dll", EntryPoint = "GetCursorPos")]
        private static extern bool NativeGetCursorPos(out NativePoint point);

        private const double DragThresholdDip = 10;

        private bool dragArmed;      // button pressed, might become a drag
        private bool dragging;       // moved past the threshold: this gesture is a drag, not a click
        private bool dragFinishing;
        private bool enabledAtPress;
        private NativePoint dragStart;
        private global::Windows.Graphics.PointInt32 windowStart;
        private global::Windows.Graphics.SizeInt32 windowStartSize;
        private int dragRight, dragBottom; // bottom-right corner of the last position the drag reached
        private bool dragHasPosition;
        private int lastDx, lastDy;
        private int buttonUpTicks;
        private bool nudgeNextPlace;
        private Microsoft.UI.Dispatching.DispatcherQueueTimer dragTimer;

        // The monitor Clippy should default to: the one chosen in Settings / "Move to next monitor",
        // or the primary monitor if none was chosen or the chosen one is no longer connected.
        private DisplayArea GetTargetDisplay()
        {
            var areas = DisplayArea.FindAll();
            int index = Settings.MonitorIndex;
            return (index >= 0 && index < areas.Count) ? areas[index] : DisplayArea.Primary;
        }

        // The monitor containing this screen point, or null if it is off every monitor
        // (e.g. the monitor Clippy was last dragged to has been unplugged).
        private static DisplayArea FindDisplayContaining(int x, int y)
        {
            // Index loop, not foreach: enumerating the Windows monitor list with foreach throws an
            // InvalidCastException here, which made every placement with a saved position fail.
            var areas = DisplayArea.FindAll();
            for (int i = 0; i < areas.Count; i++)
            {
                var area = areas[i];
                var b = area.OuterBounds;
                if (x >= b.X && x < b.X + b.Width && y >= b.Y && y < b.Y + b.Height)
                    return area;
            }
            return null;
        }

        // Re-place Clippy in whichever state (open/closed) it is currently in.
        private void Reposition()
        {
            if (Clippy.IsClippyEnabled) Expand();
            else Collapse();
        }

        // Which monitor Clippy is actually on right now (it may have been dragged away from the chosen one).
        private int CurrentMonitorIndex(IReadOnlyList<DisplayArea> areas)
        {
            var current = DisplayArea.GetFromWindowId(AppWindow.Id, DisplayAreaFallback.Nearest);
            for (int i = 0; i < areas.Count; i++)
            {
                if (areas[i].DisplayId.Value == current.DisplayId.Value)
                    return i;
            }
            return 0;
        }

        private void NextMonitor_Click(object sender, RoutedEventArgs e)
        {
            var areas = DisplayArea.FindAll();
            if (areas.Count < 2) return;

            int next = (CurrentMonitorIndex(areas) + 1) % areas.Count;
            if (Settings.MonitorIndex == next)
            {
                // The setting won't change (Clippy was dragged here), so there is no change event: move it ourselves.
                Settings.ClearAnchor();
                Reposition();
            }
            else
            {
                Settings.MonitorIndex = next; // the change handler clears the saved spot and repositions
            }
        }

        private void ResetPosition_Click(object sender, RoutedEventArgs e)
        {
            Settings.ClearAnchor();
            Reposition();
        }

        // A press on Clippy starts a possible drag. We remember where the mouse and the window were.
        private void ClippyButton_PointerPressed(object sender, PointerRoutedEventArgs e)
        {
            if (!e.GetCurrentPoint((UIElement)sender).Properties.IsLeftButtonPressed)
                return;
            userInteracted = true;
            NativeGetCursorPos(out dragStart);
            windowStart = AppWindow.Position;
            windowStartSize = AppWindow.Size;
            dragHasPosition = false;
            enabledAtPress = Clippy.IsClippyEnabled;
            dragArmed = true;
        }

        // Mouse-up / capture lost before the drag started: it was just a click. Once a drag has started the
        // timer below owns the gesture, because moving or resizing the window can make Windows drop the pointer
        // capture in the middle of a drag, and that must not end it.
        private void ClippyButton_PointerEnded(object sender, PointerRoutedEventArgs e)
        {
            if (!dragging)
                dragArmed = false;
        }

        [System.Runtime.InteropServices.DllImport("user32.dll", EntryPoint = "GetAsyncKeyState")]
        private static extern short NativeGetAsyncKeyState(int virtualKey);

        [System.Runtime.InteropServices.DllImport("user32.dll", EntryPoint = "GetSystemMetrics")]
        private static extern int NativeGetSystemMetrics(int index);

        // The main mouse button (left, or right if the buttons are swapped in Windows), read from the hardware.
        private static bool IsMainMouseButtonDown()
        {
            int virtualKey = NativeGetSystemMetrics(23 /* SM_SWAPBUTTON */) != 0 ? 0x02 : 0x01;
            return (NativeGetAsyncKeyState(virtualKey) & 0x8000) != 0;
        }

        // Press Clippy and move the mouse past a small threshold: that starts a drag.
        private void ClippyButton_PointerMoved(object sender, PointerRoutedEventArgs e)
        {
            if (!dragArmed || dragging)
                return;
            if (!e.GetCurrentPoint((UIElement)sender).Properties.IsLeftButtonPressed)
            {
                dragArmed = false;
                return;
            }

            NativeGetCursorPos(out var now);
            int dx = now.X - dragStart.X;
            int dy = now.Y - dragStart.Y;
            double threshold = DragThresholdDip * NativeGetDpiForWindow(this.GetWindowHandle()) / 96.0;
            if (dx * dx + dy * dy < threshold * threshold)
                return; // still a click

            BeginDrag();
        }

        private void BeginDrag()
        {
            dragging = true;
            dragArmed = false;
            lastDx = int.MinValue;
            lastDy = int.MinValue;
            buttonUpTicks = 0;
            App.Log($"Drag started (mouse button reads as down: {IsMainMouseButtonDown()})", null);

            if (dragTimer == null)
            {
                dragTimer = DispatcherQueue.CreateTimer();
                dragTimer.Interval = TimeSpan.FromMilliseconds(15);
                dragTimer.IsRepeating = true;
                dragTimer.Tick += DragTimer_Tick;
            }
            dragTimer.Start();
        }

        // While dragging, a timer follows the mouse (instead of pointer events) and ends the drag when the
        // mouse button is physically released. The window follows the cursor with the same single-call,
        // target-monitor-DPI placement that "Display" in Settings uses, so it works on every monitor.
        private void DragTimer_Tick(Microsoft.UI.Dispatching.DispatcherQueueTimer sender, object args)
        {
            try
            {
                // Two "button is up" readings in a row end the drag (one stray reading must not).
                if (!IsMainMouseButtonDown())
                {
                    if (++buttonUpTicks >= 2)
                    {
                        sender.Stop();
                        FinishDrag();
                    }
                    return;
                }
                buttonUpTicks = 0;

                NativeGetCursorPos(out var now);
                int dx = now.X - dragStart.X;
                int dy = now.Y - dragStart.Y;
                if (dx == lastDx && dy == lastDy)
                    return;
                lastDx = dx;
                lastDy = dy;

                // Plain window move: it only changes the position, never the size, which is what kept
                // dragging reliable. The proper size for the monitor Clippy lands on is applied on drop.
                AppWindow.Move(new global::Windows.Graphics.PointInt32(windowStart.X + dx, windowStart.Y + dy));
                dragRight = windowStart.X + dx + windowStartSize.Width;
                dragBottom = windowStart.Y + dy + windowStartSize.Height;
                dragHasPosition = true;
            }
            catch (Exception ex)
            {
                App.Log("Drag failed", ex);
                sender.Stop();
                FinishDrag();
            }
        }

        private void FinishDrag()
        {
            if (dragFinishing)
                return;
            dragFinishing = true;

            // Remember where Clippy ended up (his bottom-right corner).
            if (dragHasPosition)
                Settings.SetAnchor(dragRight, dragBottom);
            App.Log($"Drag ended (moved: {dragHasPosition}, corner: {dragRight},{dragBottom})", null);

            // The mouse-up of a drag may still toggle the button like a click. Give that a moment to happen
            // (the toggle handlers ignore it while "dragging" is set), then put the button and the chat back
            // the way they were before the drag and re-fit Clippy to the monitor he was dropped on.
            var settle = DispatcherQueue.CreateTimer();
            settle.Interval = TimeSpan.FromMilliseconds(200);
            settle.IsRepeating = false;
            settle.Tick += (t, _) =>
            {
                t.Stop();
                revertingToggle = true;
                try
                {
                    Clippy.IsClippyEnabled = enabledAtPress;
                    ClippyButton.IsChecked = enabledAtPress;
                }
                catch (Exception ex)
                {
                    App.Log("Restoring the chat after a drag failed", ex);
                }
                finally
                {
                    revertingToggle = false;
                    dragging = false;
                    dragFinishing = false;
                }

                // Re-fit Clippy to the monitor he was dropped on. The window is first made slightly wider, which
                // forces the window content to re-layout at that monitor's scaling (a same-size resize does not).
                nudgeNextPlace = true;
                try { Reposition(); }
                finally { nudgeNextPlace = false; }
            };
            settle.Start();
        }

        [System.Runtime.InteropServices.DllImport("user32.dll", EntryPoint = "MonitorFromPoint")]
        private static extern IntPtr NativeMonitorFromPoint(NativePoint point, uint flags);

        [System.Runtime.InteropServices.DllImport("shcore.dll", EntryPoint = "GetDpiForMonitor")]
        private static extern int NativeGetDpiForMonitor(IntPtr monitor, int dpiType, out uint dpiX, out uint dpiY);

        // The scale factor (1.0 = 100%) of the monitor with these bounds, read from the monitor itself so
        // Clippy never has to be moved onto it first just to find out its DPI.
        private double GetMonitorScale(global::Windows.Graphics.RectInt32 bounds)
        {
            try
            {
                var center = new NativePoint { X = bounds.X + bounds.Width / 2, Y = bounds.Y + bounds.Height / 2 };
                IntPtr monitor = NativeMonitorFromPoint(center, 2 /* MONITOR_DEFAULTTONEAREST */);
                if (monitor != IntPtr.Zero && NativeGetDpiForMonitor(monitor, 0 /* effective DPI */, out uint dpiX, out _) == 0 && dpiX > 0)
                    return dpiX / 96.0;
            }
            catch (Exception ex)
            {
                App.Log("GetMonitorScale failed", ex);
            }
            return 1.0;
        }

        private double placedHeightDip = 1000;

        // Puts Clippy at the saved spot, or in the default corner of the chosen monitor.
        private void Place(double width, double height)
        {
            if (Settings.TryGetAnchor(out int ax, out int ay))
            {
                if (PlaceAt(width, height, ax, ay, true))
                    return;
                Settings.ClearAnchor(); // that monitor is gone: back to the default corner
            }
            PlaceAt(width, height, null, null, true);
        }

        // Puts the window's bottom-right corner at (rightIn, bottomIn), or in the default corner of the chosen
        // monitor when no corner is given. width/height are in device-independent pixels. Returns false only
        // when a corner was given but is not on any monitor (nothing is moved then).
        // The window is positioned and sized in ONE call, in physical pixels, using the target monitor's own
        // DPI, so it works the same on monitors with different scaling.
        private bool PlaceAt(double width, double height, int? rightIn, int? bottomIn, bool log)
        {
            try
            {
                DisplayArea area;
                int right, bottom;

                if (rightIn.HasValue && bottomIn.HasValue)
                {
                    area = FindDisplayContaining(rightIn.Value - 1, bottomIn.Value - 1);
                    if (area == null)
                        return false;
                    right = rightIn.Value;
                    bottom = bottomIn.Value;
                }
                else
                {
                    area = GetTargetDisplay();
                    var o = area.OuterBounds;
                    right = o.X + o.Width - 200;   // same corner as upstream:
                    bottom = o.Y + o.Height - 100; // 200px from the right edge, 100px from the bottom
                }

                var bounds = area.OuterBounds; // physical pixels, includes the monitor's origin
                double scale = GetMonitorScale(bounds);

                // Keep the window on this monitor: shrink to the room left above/left of the corner, but never
                // below a usable size (in that case it shifts to fit instead).
                width = Math.Min(width, Math.Max((right - bounds.X) / scale, Math.Min(width, 300)));
                height = Math.Min(height, Math.Max((bottom - bounds.Y) / scale, Math.Min(height, 450)));

                int widthPx = Math.Max(1, (int)Math.Round(width * scale));
                int heightPx = Math.Max(1, (int)Math.Round(height * scale));
                int x = Math.Max(bounds.X, right - widthPx);
                int y = Math.Max(bounds.Y, bottom - heightPx);

                // If the log shows this line as the last thing before a crash, the next call is the culprit.
                if (log)
                    App.Log($"Place: monitor=({bounds.X},{bounds.Y} {bounds.Width}x{bounds.Height}) scale={scale} window=({x},{y} {widthPx}x{heightPx})", null);

                if (nudgeNextPlace)
                    AppWindow.MoveAndResize(new global::Windows.Graphics.RectInt32(x, y, widthPx + 2, heightPx));
                AppWindow.MoveAndResize(new global::Windows.Graphics.RectInt32(x, y, widthPx, heightPx));
                placedHeightDip = height;
                if (log)
                {
                    var actual = AppWindow.Size;
                    App.Log($"Place result: window is {actual.Width}x{actual.Height}", null);
                }
                return true;
            }
            catch (Exception ex)
            {
                App.Log("Place failed", ex);
                FallbackPlace(width, height);
                return rightIn.HasValue ? true : false;
            }
        }

        // Last resort when the normal placement fails: the default corner of the primary monitor, so the
        // window is never left at the system's default size.
        private void FallbackPlace(double width, double height)
        {
            try
            {
                var o = DisplayArea.Primary.OuterBounds;
                double scale = GetMonitorScale(o);
                int widthPx = Math.Max(1, (int)Math.Round(Math.Min(width, 380) * scale));
                int heightPx = Math.Max(1, (int)Math.Round(Math.Min(height, 700) * scale));
                AppWindow.MoveAndResize(new global::Windows.Graphics.RectInt32(o.X + o.Width - 200 - widthPx, o.Y + o.Height - 100 - heightPx, widthPx, heightPx));
            }
            catch (Exception ex)
            {
                App.Log("Fallback placement failed", ex);
            }
        }

        private void Collapse() => Place(150, 150);

        private void Expand()
        {
            Place(380, 1000);
            Content.MaxHeight = placedHeightDip;
        }

		// Bool to Visibility
		public Visibility BoolToVis(bool b) => b ? Visibility.Visible : Visibility.Collapsed;

		// Bool to inverted visibility
		public Visibility InvertBoolToVis(bool b) => b ? Visibility.Collapsed : Visibility.Visible;

		private void Background_PointerPressed(object sender, PointerRoutedEventArgs e) => ClippyInputHelper.PointerPress(this.GetWindowHandle());

        private void Background_PointerMoved(object sender, PointerRoutedEventArgs e) => ClippyInputHelper.PointerHover(this.GetWindowHandle());

		private void TextBox_PreviewKeyDown(object sender, KeyRoutedEventArgs e)
		{
			// AcceptsReturn is true in XAML, so the box would insert a newline on Enter.
			// Enter sends the message; Shift+Enter still inserts a newline.
			if (e.Key != global::Windows.System.VirtualKey.Enter)
				return;

			var shift = Microsoft.UI.Input.InputKeyboardSource.GetKeyStateForCurrentThread(global::Windows.System.VirtualKey.Shift);
			if ((shift & global::Windows.UI.Core.CoreVirtualKeyStates.Down) == global::Windows.UI.Core.CoreVirtualKeyStates.Down)
				return;

			e.Handled = true; // swallow the newline

			// The TextBox binding only commits when focus leaves the box, so copy the text across first.
			if (sender is TextBox box)
				Clippy.CurrentText = box.Text;

			if (!string.IsNullOrWhiteSpace(Clippy.CurrentText) && Clippy.SendPromptCommand.CanExecute(null))
				Clippy.SendPromptCommand.Execute(null);
		}

		private void TextBox_KeyUp(object sender, KeyRoutedEventArgs e)
		{
			/*if (e.Key == VirtualKey.Enter)
			{
				// If SHIFT is pressed, this next IF is skipped over, so the default behavior of "AcceptsReturn" is used.
				var keyState = CoreWindow.GetForCurrentThread().GetKeyState(VirtualKey.Shift);
				if ((keyState & CoreVirtualKeyStates.Down) != CoreVirtualKeyStates.Down)
				{
					// Force update x:Bind text
					Clippy.CurrentText = (sender as TextBox).Text;

					if (Clippy.SendPromptCommand.CanExecute(this))
						Clippy.SendPromptCommand.Execute(this);
				}
			} */
		}

		private void Exit_Click(object sender, RoutedEventArgs e)
		{
			RemoveTrayIcon();
			Application.Current.Exit();
		}

		private void Hide_Click(object sender, RoutedEventArgs e)
		{
            this.Hide();
		}
	}
}
