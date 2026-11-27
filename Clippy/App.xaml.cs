using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Data;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Navigation;
using Microsoft.UI.Xaml.Shapes;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices.WindowsRuntime;
using Windows.ApplicationModel;
using Windows.ApplicationModel.Activation;
using Windows.Foundation;
using Windows.Foundation.Collections;
using Clippy.Core.ViewModels;
using Clippy.Core.Services;
using Clippy.Services;
using System.Threading.Tasks;
using System.Runtime.ExceptionServices;
using WinUIEx;
using System.Threading;

// To learn more about WinUI, the WinUI project structure,
// and more about our project templates, see: http://aka.ms/winui-project-info.

namespace Clippy
{
    /// <summary>
    /// Provides application-specific behavior to supplement the default Application class.
    /// </summary>
    public partial class App : Application
	{
		private const string MutexID = "Clippy2025Mutex";
		private static Mutex? SingleInstanceMutex;
		private const string ShowSignalID = "Clippy2025ShowSignal";
		private static EventWaitHandle? ShowSignal;

		/// <summary>
		/// Gets the current <see cref="App"/> instance in use
		/// </summary>
		public new static App Current => (App)Application.Current;

        /// <summary>
        /// Gets the <see cref="IServiceProvider"/> instance to resolve application services.
        /// </summary>
        public IServiceProvider Services { get; }

        /// <summary>
        /// Initializes the singleton application object.  This is the first line of authored code
        /// executed, and as such is the logical equivalent of main() or WinMain().
        /// </summary>
        public App()
        {
            Services = ConfigureServices();
            this.InitializeComponent();
            UnhandledException += OnUnhandledException;
            TaskScheduler.UnobservedTaskException += OnUnobservedException;
            AppDomain.CurrentDomain.FirstChanceException += CurrentDomain_FirstChanceException;
            AppDomain.CurrentDomain.UnhandledException += (s, e) => Log("AppDomain.UnhandledException", e.ExceptionObject as Exception);

			CheckSingleInstance();
			Log("Clippy started (build fix22)", null);
		}

		private void CheckSingleInstance()
		{
			bool isNewInstance;
			SingleInstanceMutex = new Mutex(true, MutexID, out isNewInstance);
			ShowSignal = new EventWaitHandle(false, EventResetMode.AutoReset, ShowSignalID);
			if (!isNewInstance)
			{
				// Clippy is already running (possibly hidden): ask that copy to show itself, then quit.
				Log("Another Clippy instance is already running, asking it to show itself and exiting.", null);
				try { ShowSignal.Set(); } catch { }
				System.Environment.Exit(0);
			}

			// First instance: wait in the background for "show yourself" requests from later launches.
			var listener = new Thread(() =>
			{
				while (true)
				{
					ShowSignal.WaitOne();
					try
					{
						var window = m_window;
						window?.DispatcherQueue.TryEnqueue(() =>
						{
							window.Show();
							window.SetForegroundWindow();
							window.BringToFront();
						});
					}
					catch (Exception ex)
					{
						Log("Show request failed", ex);
					}
				}
			})
			{
				IsBackground = true,
				Name = "ClippyShowSignalListener"
			};
			listener.Start();
		}

		private static IServiceProvider ConfigureServices()
        {
            var services = new ServiceCollection();

            services.AddSingleton<SearxngSearchService>();
            services.AddSingleton<OllamaChatService>();
            services.AddSingleton<IChatService>(sp => sp.GetRequiredService<OllamaChatService>());
            services.AddSingleton<IKeyService, KeyService>();
            services.AddSingleton<ISettingsService, SettingsService>();
            services.AddSingleton<ClippyViewModel>();

            return services.BuildServiceProvider();
        }

        /// <summary>
        /// Invoked when the application is launched normally by the end user.  Other entry points
        /// will be used such as when the application is launched to open a specific file.
        /// </summary>
        /// <param name="args">Details about the launch request and process.</param>
        protected override void OnLaunched(Microsoft.UI.Xaml.LaunchActivatedEventArgs args)
        {
            // Always create the window. Upstream skipped it when Windows started Clippy at sign-in, which
            // left an invisible copy running (no window, no Win+Shift+C hook) that made every later launch
            // quietly exit because of the single-instance check.
            ShowClippy();
        }

        public void ShowClippy()
        {
			if (m_window is null)
				m_window = new MainWindow();
			m_window.Activate();
            m_window.Show();
        }

        public void OpenSettings()
		{
			if (s_window is null)
				s_window = new SettingsWindow();
			s_window.Activate();
			s_window.Closed += (sender, e) => { s_window = null; };
		}

        private MainWindow m_window;

		private Window s_window;

		private static void OnUnobservedException(object? sender, UnobservedTaskExceptionEventArgs e)
		{
			Log("UnobservedTaskException", e.Exception);
			e.SetObserved();
		}

        // Upstream swallows every unhandled exception silently. It still does (the app keeps running),
        // but the error is now written to clippy-errors.log in the app's LocalState folder.
        private static void OnUnhandledException(object? sender, Microsoft.UI.Xaml.UnhandledExceptionEventArgs e)
        {
            Log("UnhandledException", e.Exception);
            e.Handled = true;
        }

        public static void Log(string message, Exception? exception)
        {
            try
            {
                var path = System.IO.Path.Combine(global::Windows.Storage.ApplicationData.Current.LocalFolder.Path, "clippy-errors.log");
                if (System.IO.File.Exists(path) && new System.IO.FileInfo(path).Length > 200_000)
                    System.IO.File.Delete(path); // keep the log small: start over when it gets big
                System.IO.File.AppendAllText(path, $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {message}\n{exception}\n\n");
            }
            catch
            {
                // logging must never be the thing that crashes the app
            }
        }

        private void CurrentDomain_FirstChanceException(object? sender, FirstChanceExceptionEventArgs e)
        {
        }
    }
}
