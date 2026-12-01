namespace TecTemperatureApp;

internal interface IControllerPort
{
	bool IsOpen { get; }

	void Open(string name, int baud);

	string? Exchange(string request);

	void Close();
}
