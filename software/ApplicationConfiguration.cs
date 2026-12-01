using System.Windows.Forms;

namespace TecTemperatureApp;

internal static class ApplicationConfiguration
{
	public static void Initialize()
	{
		Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
		Application.EnableVisualStyles();
		Application.SetCompatibleTextRenderingDefault(defaultValue: false);
	}
}
