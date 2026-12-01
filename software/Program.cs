using System;
using System.IO;
using System.Threading;
using System.Windows.Forms;

namespace TecTemperatureApp;

internal static class Program
{
	[STAThread]
	private static void Main()
	{
		ApplicationConfiguration.Initialize();
		Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
		Application.ThreadException += (object _, ThreadExceptionEventArgs e) =>
		{
			Report(e.Exception);
		};
		AppDomain.CurrentDomain.UnhandledException += (object _, UnhandledExceptionEventArgs e) =>
		{
			Report(e.ExceptionObject as Exception);
		};
		Application.Run(new MainForm());
	}

	private static void Report(Exception? ex)
	{
		try
		{
			File.AppendAllText(Path.Combine(AppContext.BaseDirectory, "错误日志.txt"), $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {ex}\r\n\r\n");
		}
		catch
		{
		}
		MessageBox.Show(ex?.Message ?? "未知错误", "程序异常（详情见 错误日志.txt）", MessageBoxButtons.OK, MessageBoxIcon.Hand);
	}
}
