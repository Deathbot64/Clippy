using System;
using System.Collections.Generic;
using System.Text;

namespace Clippy.Core.Services
{
    public interface ISettingsService
    {
        public bool AutoPin { get; set; }
        public bool TrayClippy { get; set; }
        public bool TranslucentBackground { get; set; }
        public bool KeyboardEnabled { get; set; }
        public int Tokens { get; set; }
        public string OllamaEndpoint { get; set; }
        public string OllamaModel { get; set; }
        public int MonitorIndex { get; set; }
        public bool WebSearchEnabled { get; set; }
        public string SearxngUrl { get; set; }
    }
}
