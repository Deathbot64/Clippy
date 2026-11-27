using Clippy.Core.Services;
using Clippy.Helpers;
using CommunityToolkit.Mvvm.ComponentModel;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Windows.Storage;

namespace Clippy.Services
{
    public class SettingsService : ObservableObject, ISettingsService
    {
        private static ApplicationDataContainer Settings = ApplicationData.Current.LocalSettings;

        private bool autoPin = (bool)(Settings.Values["AutoPin"] ?? true);
        public bool AutoPin
        {
            get => autoPin;
            set
            {
                Settings.Values["AutoPin"] = value;
                SetProperty(ref autoPin, value);
            }
        }

        private bool trayClippy = (bool)(Settings.Values["TrayClippy"] ?? true);
        public bool TrayClippy
        {
            get => trayClippy;
            set
            {
                Settings.Values["TrayClippy"] = value;
                SetProperty(ref trayClippy, value);
                //if (value)
                   // ClippyTrayListener.Recreate();
               // else
                    // ClippyTrayListener.Remove();
            }
        }

        private bool translucentBackground = (bool)(Settings.Values["TranslucentBackground"] ?? false);
        public bool TranslucentBackground
        {
            get => translucentBackground;
            set
            {
                Settings.Values["TranslucentBackground"] = value;
                SetProperty(ref translucentBackground, value);
            }
        }

        private int tokens = (int)(Settings.Values["Tokens"] ?? 100);
        public int Tokens
        {
            get => tokens;
            set
            {
                if (value > 50 && value < 2000)
                {
                    Settings.Values["Tokens"] = value;
                    SetProperty(ref tokens, value);
                }
                else
                    SetProperty(ref tokens, 100);
            }
        }

        private string ollamaEndpoint = (string)(Settings.Values["OllamaEndpoint"] ?? OllamaChatService.DefaultEndpoint);
        public string OllamaEndpoint
        {
            get => ollamaEndpoint;
            set
            {
                var trimmed = (value ?? "").Trim();
                Settings.Values["OllamaEndpoint"] = trimmed;
                SetProperty(ref ollamaEndpoint, trimmed);
            }
        }

        private string ollamaModel = (string)(Settings.Values["OllamaModel"] ?? OllamaChatService.DefaultModel);
        public string OllamaModel
        {
            get => ollamaModel;
            set
            {
                var trimmed = (value ?? "").Trim();
                Settings.Values["OllamaModel"] = trimmed;
                SetProperty(ref ollamaModel, trimmed);
            }
        }

        // Where the user dragged Clippy: screen position (physical pixels) of the window's bottom-right corner.
        // Not saved until Clippy has been dragged.
        public bool TryGetAnchor(out int x, out int y)
        {
            x = 0;
            y = 0;
            if (Settings.Values["AnchorX"] is int ax && Settings.Values["AnchorY"] is int ay)
            {
                x = ax;
                y = ay;
                return true;
            }
            return false;
        }

        public void SetAnchor(int x, int y)
        {
            Settings.Values["AnchorX"] = x;
            Settings.Values["AnchorY"] = y;
        }

        public void ClearAnchor()
        {
            Settings.Values.Remove("AnchorX");
            Settings.Values.Remove("AnchorY");
        }

        private bool webSearchEnabled = (bool)(Settings.Values["WebSearchEnabled"] ?? false);
        public bool WebSearchEnabled
        {
            get => webSearchEnabled;
            set
            {
                Settings.Values["WebSearchEnabled"] = value;
                SetProperty(ref webSearchEnabled, value);
            }
        }

        private string searxngUrl = (string)(Settings.Values["SearxngUrl"] ?? "");
        public string SearxngUrl
        {
            get => searxngUrl;
            set
            {
                var trimmed = (value ?? "").Trim();
                Settings.Values["SearxngUrl"] = trimmed;
                SetProperty(ref searxngUrl, trimmed);
            }
        }

        // Which monitor Clippy lives on: index into DisplayArea.FindAll(), or -1 for the primary monitor.
        private int monitorIndex = (int)(Settings.Values["MonitorIndex"] ?? -1);
        public int MonitorIndex
        {
            get => monitorIndex;
            set
            {
                Settings.Values["MonitorIndex"] = value;
                SetProperty(ref monitorIndex, value);
            }
        }

        private bool keyboardEnabled = (bool)(Settings.Values["KeyboardEnabled"] ?? true);
        public bool KeyboardEnabled
        {
            get => keyboardEnabled;
            set
            {
                Settings.Values["KeyboardEnabled"] = value;
                SetProperty(ref keyboardEnabled, value);
            }
        }
    }
}
