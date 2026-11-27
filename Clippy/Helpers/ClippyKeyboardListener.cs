using Clippy.Core.Services;
using Microsoft.Extensions.DependencyInjection;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using WinUIEx;

namespace Clippy.Helpers
{
    public class ClippyKeyboardListener
    {
        private static WindowEx Clippy;

        // Which keys of the Win+Shift+C chord are currently held down
        private static bool IsWin = false;
        private static bool IsShift = false;
        private static bool IsC = false;

        // Holding the keys makes Windows send KeyDown repeatedly; this makes one press toggle only once.
        private static bool chordHandled = false;

        // The low-level hook reports the left/right variants, not the generic VK_SHIFT.
        private const uint VK_LWIN = 0x5B;
        private const uint VK_RWIN = 0x5C;
        private const uint VK_SHIFT = 0x10;
        private const uint VK_LSHIFT = 0xA0;
        private const uint VK_RSHIFT = 0xA1;
        private const uint VK_C = 0x43;

        private static KeyboardHelper KeyboardHook;

        private static ISettingsService Settings = App.Current.Services.GetService<ISettingsService>();

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool IsWindowVisible(IntPtr hWnd);

        public static void Setup(WindowEx clippy)
        {
            Clippy = clippy;
            KeyboardHook = new KeyboardHelper();
            KeyboardHook.KeyboardPressed += OnKeyPressed;
        }

        private static void OnKeyPressed(object sender, KeyboardHelperEventArgs e)
        {
            bool down = e.KeyboardState == KeyboardHelper.KeyboardState.KeyDown
                     || e.KeyboardState == KeyboardHelper.KeyboardState.SysKeyDown;
            bool up = e.KeyboardState == KeyboardHelper.KeyboardState.KeyUp
                   || e.KeyboardState == KeyboardHelper.KeyboardState.SysKeyUp;
            if (!down && !up)
                return;

            // Always track key state (even while the shortcut is disabled) so it can't get stuck.
            uint key = (uint)e.KeyboardData.VirtualCode;
            if (key == VK_LWIN || key == VK_RWIN)
                IsWin = down;
            else if (key == VK_SHIFT || key == VK_LSHIFT || key == VK_RSHIFT)
                IsShift = down;
            else if (key == VK_C)
                IsC = down;
            else
                return;

            if (IsWin && IsShift && IsC)
            {
                if (!chordHandled)
                {
                    chordHandled = true;
                    if (Settings.KeyboardEnabled)
                        Toggle();
                }
            }
            else if (!IsC)
            {
                chordHandled = false; // C released: the next press may toggle again
            }
        }

        // Win+Shift+C: open the chat if it is closed, close it (Clippy stays) if it is open.
        private static void Toggle()
        {
            if (Clippy is global::Clippy.MainWindow window)
                window.ToggleChat();
        }
    }
}
