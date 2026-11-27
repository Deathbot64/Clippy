using Clippy.Core.Services;
using Clippy.Services;
using Clippy.Windows;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Composition.SystemBackdrops;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Data;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Navigation;
using System;
using System.Collections.Generic;
using System.Diagnostics.Tracing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Runtime.InteropServices.WindowsRuntime;
using Windows.ApplicationModel.Core;
using Windows.Foundation;
using Windows.Foundation.Collections;
using Windows.System;
using WinUIEx;
using WinRT;
using Windows.ApplicationModel;

// To learn more about WinUI, the WinUI project structure,
// and more about our project templates, see: http://aka.ms/winui-project-info.

namespace Clippy
{
    /// <summary>
    /// An empty window that can be used on its own or navigated to within a Frame.
    /// </summary>
    public sealed partial class SettingsWindow : WindowEx
    {
        private SettingsService Settings = (SettingsService)App.Current.Services.GetService<ISettingsService>();
        private OllamaChatService Ollama = App.Current.Services.GetRequiredService<OllamaChatService>();
        private SearxngSearchService Search = App.Current.Services.GetRequiredService<SearxngSearchService>();

        public SettingsWindow()
        {
            this.InitializeComponent();
            this.ExtendsContentIntoTitleBar = true;
            SetTitleBar(AppTitleBar);
			SetupStartup();
			SetupMonitors();
		}

		private async void SetupStartup()
		{
			var startup = await StartupTask.GetAsync("ClippyStartupTaskId");
			UpdateToggleState(startup.State);
		}
		private bool populatingMonitors;

		private void SetupMonitors()
		{
			var areas = Microsoft.UI.Windowing.DisplayArea.FindAll();
			populatingMonitors = true;
			MonitorCombo.Items.Clear();
			int primary = 0;
			for (int i = 0; i < areas.Count; i++)
			{
				var size = areas[i].OuterBounds;
				if (areas[i].IsPrimary) primary = i;
				MonitorCombo.Items.Add($"Display {i + 1}{(areas[i].IsPrimary ? " (primary)" : "")} - {size.Width} x {size.Height}");
			}
			MonitorCombo.SelectedIndex = (Settings.MonitorIndex >= 0 && Settings.MonitorIndex < areas.Count) ? Settings.MonitorIndex : primary;
			populatingMonitors = false;
		}

		private void MonitorCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
		{
			if (populatingMonitors || MonitorCombo.SelectedIndex < 0) return;
			Settings.MonitorIndex = MonitorCombo.SelectedIndex;
		}

		private async void TestSearch_Click(object sender, RoutedEventArgs e)
		{
			SearchStatusText.Text = "Searching...";
			try
			{
				var results = await Search.SearchAsync("clippy");
				SearchStatusText.Text = results.Count == 0
					? "Connected, but the search returned no results."
					: $"Works! Got {results.Count} results. Top: {results[0].Title} ({results[0].Url})";
			}
			catch (Exception ex)
			{
				SearchStatusText.Text = ex.Message;
			}
		}

		private async void TestOllama_Click(object sender, RoutedEventArgs e)
		{
			OllamaStatusText.Text = "Connecting...";
			try
			{
				using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(8));
				var installed = await Ollama.ListModelsAsync(cts.Token);

				if (installed.Count == 0)
					OllamaStatusText.Text = $"Connected to {Ollama.Endpoint}, but no models are installed. Try: ollama pull {Ollama.Model}";
				else if (!OllamaChatService.IsInstalled(installed, Ollama.Model))
					OllamaStatusText.Text = $"Connected, but \"{Ollama.Model}\" isn't installed on that server. Installed: {string.Join(", ", installed)}";
				else
					OllamaStatusText.Text = $"Connected! \"{Ollama.Model}\" is ready. Installed: {string.Join(", ", installed)}";
			}
			catch (OperationCanceledException)
			{
				OllamaStatusText.Text = $"No answer from {Ollama.Endpoint} after 8 seconds. Check the address, firewall and that Ollama is listening on the network.";
			}
			catch (Exception ex)
			{
				OllamaStatusText.Text = ex.Message;
			}
		}

		private async void Star_Click(object sender, RoutedEventArgs e) => await Launcher.LaunchUriAsync(new Uri("ms-windows-store://review/?ProductId=9NWK37S35V5T"));

		private async void Hub_Click(object sender, RoutedEventArgs e) => await Launcher.LaunchUriAsync(new Uri("https://discord.gg/3WYcKat"));

        private async void GitHub_Click(object sender, RoutedEventArgs e) => await Launcher.LaunchUriAsync(new Uri("https://github.com/FireCubeStudios/Clippy"));

        private void Exit_Click(object sender, RoutedEventArgs e) => Application.Current.Exit();

		private void UpdateToggleState(StartupTaskState state)
		{
			StartupToggle.IsEnabled = true;
			StartupErrorText.Visibility = Visibility.Collapsed;
			switch (state)
			{
				case StartupTaskState.Enabled:
					StartupToggle.IsOn = true;
					break;
				case StartupTaskState.Disabled:
					break;
				case StartupTaskState.DisabledByUser:
					StartupToggle.IsOn = false;
					StartupErrorText.Visibility = Visibility.Visible;
					StartupErrorText.Text = "Unable to change state of startup task via the application - enable via Startup page in Windows Settings";
					break;
				default:
					StartupToggle.IsEnabled = false;
					break;
			}
		}

		private async void StartupToggle_Toggled(object sender, RoutedEventArgs e)
		{
			bool enable = StartupToggle.IsOn;
			var startup = await StartupTask.GetAsync("ClippyStartupTaskId");
			StartupErrorText.Visibility = Visibility.Collapsed;
			switch (startup.State)
			{
				case StartupTaskState.Enabled when !enable:
					startup.Disable();
					break;
				case StartupTaskState.Disabled when enable:
					var updatedState = await startup.RequestEnableAsync();
					UpdateToggleState(updatedState);
					break;
				case StartupTaskState.DisabledByUser when enable:
					StartupToggle.IsOn = false;
					StartupErrorText.Visibility = Visibility.Visible;
					StartupErrorText.Text = "Unable to change state of startup task via the application - enable via Startup page in Windows Settings";
					break;
				default:
					break;
			}
		}
	}
}
