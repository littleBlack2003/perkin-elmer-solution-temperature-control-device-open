using System;
using System.IO;
using System.Text.RegularExpressions;
using System.Threading;

namespace TecTemperatureApp;

public sealed class Tec207dClient : IDisposable
{
	internal sealed record StopResult(int Channel, bool? Output, string Detail)
	{
		public bool ConfirmedOff => Output == false;

		public string Status
		{
			get
			{
				string text = $"通道{Channel} ";
				bool? output = Output;
				string text2;
				if (output.HasValue)
				{
					text2 = ((output == true) ? "仍在输出" : "已确认关闭");
				}
				else
				{
					text2 = "输出未知";
				}
				return text + text2 + ((Detail.Length == 0) ? "" : ("（" + Detail + "）"));
			}
		}
	}

	internal sealed record SetpointResult(bool Applied, double? Target, bool? Output, string Message);

	internal const string OutputVoltageQuery = "DATADEMAND=2";
	private const double DocumentedVoltageCountsPerVolt = 100_000_000.0;
	private const double Tec207d5007VoltageCountsPerVolt = 1_000_000.0;
	private double? _voltageCountsPerVolt;

	public sealed class Snapshot
	{
		public double? Temp1;

		public double? Temp2;

		public double? Res1;

		public double? Res2;

		public double? Duty1;

		public double? Duty2;

		public double?[] OutputVolts { get; } = new double?[2];

		public double?[] OutputAmps { get; } = new double?[2];

		public long? ErrorBits;

		public long?[] PidModes { get; } = new long?[2];

		public bool?[] Output { get; } = new bool?[2];

		public double?[] Targets { get; } = new double?[2];

		public long StartedAt { get; } = Environment.TickCount64;

		public DateTime Timestamp { get; } = DateTime.Now;
	}

	private readonly IControllerPort _port;

	private readonly object _sync = new object();

	public bool IsOpen => _port.IsOpen;

	public Tec207dClient()
		: this(new ControllerPort())
	{
	}

	internal Tec207dClient(IControllerPort port)
	{
		_port = port;
	}

	public void Open(string portName, int baudRate = 38400)
	{
		_voltageCountsPerVolt = null;
		_port.Open(portName, baudRate);
	}

	public void Close()
	{
		_port.Close();
	}

	public string? Transact(string command)
	{
		string text = command.TrimEnd('@');
		string text2;
		lock (_sync)
		{
			text2 = _port.Exchange(text)?.Trim();
		}
		if (text.EndsWith("=?") || text == OutputVoltageQuery)
		{
			return text2;
		}
		if (text2 != "OK" + text + "@")
		{
			throw new IOException("设备应答与指令不符：" + text);
		}
		return text2;
	}

	private static long? GetLong(string? response, string key)
	{
		if (response == null)
		{
			return null;
		}
		Match match = Regex.Match(response.Trim(), "^OK" + Regex.Escape(key) + "=(-?\\d+)@$");
		if (!match.Success || !long.TryParse(match.Groups[1].Value, out var result))
		{
			return null;
		}
		return result;
	}

	private static double ToCelsius(long raw)
	{
		return (double)raw / 100000.0;
	}

	public void SetTargetTemp(int channel, double celsius)
	{
		double value = Math.Round(celsius * 100000.0);
		Transact($"TC{channel}:TG={value}");
		if (GetTargetTemp(channel) != celsius)
		{
			throw new IOException("目标温度读回不符");
		}
	}

	public double? GetTargetTemp(int channel)
	{
		long? num = GetLong(Transact($"TC{channel}:TG=?@"), $"TC{channel}:TG");
		if (num.HasValue)
		{
			long valueOrDefault = num.GetValueOrDefault();
			return ToCelsius(valueOrDefault);
		}
		return null;
	}

	public double? GetActualTemp(int channel)
	{
		long? num = GetLong(Transact($"TC{channel}:TCADJTEMP=?@"), $"TC{channel}:TCADJTEMP");
		if (num.HasValue)
		{
			long valueOrDefault = num.GetValueOrDefault();
			return ToCelsius(valueOrDefault);
		}
		return null;
	}

	public void SetEnable(int channel, bool on)
	{
		string text = $"TC{channel}:ENABLE";
		int num = (on ? 1 : 0);
		Transact($"{text}={num}");
		if (GetLong(Transact(text + "=?"), text) != num)
		{
			throw new IOException("输出状态读回不符");
		}
	}

	private void Verify(string key, long value)
	{
		if (GetLong(Transact(key + "=?"), key) != value)
		{
			throw new IOException($"{key} 读回失败，预期 {value}");
		}
	}

	private void WriteVerified(string key, long value)
	{
		Transact($"{key}={value}");
		Verify(key, value);
	}

	public void ConfigureProtection()
	{
		WriteVerified("OVERTTEMP", 1L);
		WriteVerified("CONTMODE", 0L);
	}

	public void StartHeating(int ch, double? approved, double requested, int cap, double amps, CancellationToken token = default(CancellationToken))
	{
		token.ThrowIfCancellationRequested();
		bool flag = approved != requested;
		if (!flag)
		{
			bool flag2 = ((requested < 0.0 || requested > 100.0) ? true : false);
			flag = flag2;
		}
		if (flag || GetTargetTemp(ch) != requested)
		{
			throw new IOException("目标无效或与设备不符，请重新设定目标");
		}
		Check($"TC{ch}:AUTOPID", 0L);
		Check("OVERTTEMP", 1L);
		Check("CONTMODE", 0L);
		Check($"TC{ch}:MODE", 2L);
		Check($"TC{ch}:ONSENSOR", 1L);
		Check($"TC{ch}:OVERTEMPUP", 10200000L);
		Check($"TC{ch}:OVERTEMPLOWER", 0L);
		Check($"TC{ch}:SETCURRENT", CurrentRegister(amps));
		if (cap <= 0)
		{
			throw new IOException("输出限制为零");
		}
		Check($"TC{ch}:LIMITED", cap);
		VerifyPt100(ch);
		RequireHealthyChannel(ch);
		token.ThrowIfCancellationRequested();
		SetEnable(ch, on: true);
		void Check(string key, long value)
		{
			token.ThrowIfCancellationRequested();
			Verify(key, value);
		}
	}

	private void RequireHealthyChannel(int ch)
	{
		string text = ControllerAlarms.BlockingReason(GetErrorBits(), ch);
		if (text != null)
		{
			throw new IOException(text);
		}
		double? actualTemp = GetActualTemp(ch);
		if (actualTemp.HasValue)
		{
			double valueOrDefault = actualTemp.GetValueOrDefault();
			if (valueOrDefault >= 0.0 && valueOrDefault < 102.0)
			{
				actualTemp = GetResistanceOhms(ch);
				if (actualTemp.HasValue)
				{
					valueOrDefault = actualTemp.GetValueOrDefault();
					if (valueOrDefault >= 90.0 && valueOrDefault <= 180.0)
					{
						return;
					}
				}
				throw new IOException("本路 PT100 电阻无效或超出自检范围");
			}
		}
		throw new IOException("本路温度无效或达到保护阈值");
	}

	private string RequestOff(int ch)
	{
		try
		{
			Transact($"TC{ch}:ENABLE=0");
			return "";
		}
		catch (Exception ex)
		{
			return ex.Message;
		}
	}

	private StopResult ConfirmOff(int ch, string writeIssue)
	{
		try
		{
			bool? output = ReadOutput(ch);
			return new StopResult(ch, output, output.HasValue ? writeIssue : "未读到有效的输出状态");
		}
		catch (Exception ex)
		{
			return new StopResult(ch, null, ex.Message);
		}
	}

	internal StopResult StopChannel(int ch)
	{
		return ConfirmOff(ch, RequestOff(ch));
	}

	internal StopResult[] StopBoth()
	{
		string writeIssue = RequestOff(1);
		string writeIssue2 = RequestOff(2);
		return new StopResult[2]
		{
			ConfirmOff(1, writeIssue),
			ConfirmOff(2, writeIssue2)
		};
	}

	private bool? ReadOutput(int ch)
	{
		return ReadChannel(ch, "ENABLE") switch
		{
			0L => (bool?)false, 
			1L => true, 
			_ => null, 
		};
	}

	internal SetpointResult ApplySetpoint(int ch, double target, double slope, bool expectedOn, CancellationToken token)
	{
		long num = SlopeRegister(slope);
		double? num2 = null;
		bool flag = !double.IsFinite(target);
		if (!flag)
		{
			bool flag2 = ((target < 0.0 || target > 100.0) ? true : false);
			flag = flag2;
		}
		if (flag)
		{
			throw new ArgumentOutOfRangeException("target");
		}
		try
		{
			token.ThrowIfCancellationRequested();
			WriteVerified($"TC{ch}:SPEED", num);
			token.ThrowIfCancellationRequested();
			SetTargetTemp(ch, target);
			bool flag3 = ReadOutput(ch) ?? throw new IOException("输出状态未确认");
			if (flag3 && !expectedOn)
			{
				throw new IOException("原已关闭的通道出现意外输出");
			}
			return new SetpointResult(Applied: true, target, flag3, "目标、限速和输出已确认");
		}
		catch (Exception ex) when (!(ex is OperationCanceledException))
		{
			token.ThrowIfCancellationRequested();
			try
			{
				num2 = GetTargetTemp(ch);
				if (num2 == target && ReadChannel(ch, "SPEED") == num)
				{
					bool? flag4 = ReadOutput(ch);
					if (flag4.HasValue)
					{
						bool valueOrDefault = flag4 == true;
						if (!valueOrDefault | expectedOn)
						{
							return new SetpointResult(Applied: true, num2, valueOrDefault, "首次应答异常，已重新核对目标、限速和输出");
						}
					}
				}
			}
			catch (Exception ex2) when (!(ex2 is OperationCanceledException))
			{
			}
			StopResult stopResult = StopChannel(ch);
			return new SetpointResult(Applied: false, num2, stopResult.Output, "设定未确认：" + ex.Message + "。" + stopResult.Status);
		}
	}

	public void SetModeHeating(int channel)
	{
		WriteVerified($"TC{channel}:MODE", 2L);
	}

	public void SetPolarity(int channel, int p)
	{
		Transact($"TC{channel}:PIDPOL={p}");
	}

	public void SetSlopePerMinute(int channel, double celsiusPerMinute)
	{
		WriteVerified($"TC{channel}:SPEED", SlopeRegister(celsiusPerMinute));
	}

	internal void VerifySlope(int channel, double rate, CancellationToken token)
	{
		token.ThrowIfCancellationRequested();
		Verify($"TC{channel}:SPEED", SlopeRegister(rate));
	}

	internal void CancelAutotune(int channel)
	{
		WriteVerified($"TC{channel}:AUTOPID", 0L);
	}

	internal static long SlopeRegister(double rate)
	{
		if (!double.IsFinite(rate) || (rate != 0.0 && (rate < 0.1 || rate > 5.0)))
		{
			throw new ArgumentOutOfRangeException("rate");
		}
		return (long)Math.Round(rate * 1000.0 / 60.0);
	}

	private long? ReadChannel(int ch, string name)
	{
		string text = $"TC{ch}:{name}";
		return GetLong(Transact(text + "=?"), text);
	}

	public void StartVerifiedAutotune(int ch, double target, int cap, CancellationToken token = default(CancellationToken))
	{
		if (ReadChannel(ch, "AUTOPID") != 0)
		{
			throw new IOException("整定模式未确认空闲");
		}
		VerifyPt100(ch);
		RequireHealthyChannel(ch);
		if (cap <= 0 || GetMaxDutyPercent(ch) != (double)cap)
		{
			throw new IOException("最大输出百分比为零或读回不符");
		}
		if (GetTargetTemp(ch) != target)
		{
			throw new IOException("设备目标值不符");
		}
		if (ReadChannel(ch, "ENABLE") != 1)
		{
			throw new IOException("请先开启本通道输出");
		}
		token.ThrowIfCancellationRequested();
		Transact($"TC{ch}:AUTOPID=1");
		if (ReadChannel(ch, "AUTOPID") != 1)
		{
			throw new IOException("已发送启动指令，运行状态未确认，请查看后续状态");
		}
	}

	public string ReadPidParameters(int ch, CancellationToken token = default(CancellationToken))
	{
		token.ThrowIfCancellationRequested();
		long? num = ReadChannel(ch, "KP");
		token.ThrowIfCancellationRequested();
		long? num2 = ReadChannel(ch, "KI");
		token.ThrowIfCancellationRequested();
		long? num3 = ReadChannel(ch, "KD");
		return $"设备参数 KP={num?.ToString() ?? "未读到"}, KI={num2?.ToString() ?? "未读到"}, KD={num3?.ToString() ?? "未读到"}";
	}

	public void SetPid(int channel, int kp, int ki, int kd)
	{
		Transact($"TC{channel}:KP={kp}");
		Transact($"TC{channel}:KI={ki}");
		Transact($"TC{channel}:KD={kd}");
	}

	internal static long CurrentRegister(double amps)
	{
		double num = amps * 10.0;
		if (!double.IsFinite(amps) || amps < 0.5 || amps > 15.0 || num != Math.Round(num))
		{
			throw new ArgumentOutOfRangeException("amps", "控制器钳位电流范围为 0.5 至 15 A，步进 0.1 A");
		}
		return (long)num;
	}

	public void SetMaxCurrentLimit(int channel, double amps)
	{
		WriteVerified($"TC{channel}:SETCURRENT", CurrentRegister(amps));
	}

	internal void VerifyCurrentLimit(int channel, double amps)
	{
		Verify($"TC{channel}:SETCURRENT", CurrentRegister(amps));
	}

	public void SetOverTempHigh(int channel, double celsius)
	{
		WriteVerified($"TC{channel}:OVERTEMPUP", (long)Math.Round(celsius * 100000.0));
	}

	public void SetOverTempLow(int channel, double celsius)
	{
		WriteVerified($"TC{channel}:OVERTEMPLOWER", (long)Math.Round(celsius * 100000.0));
	}

	public void SetNoSensorProtect(int channel)
	{
		WriteVerified($"TC{channel}:ONSENSOR", 1L);
	}

	public void SetPowerOnModeOff(int channel)
	{
		WriteVerified($"TC{channel}:POWERMODE", 2L);
	}

	public double? GetMaxDutyPercent(int channel)
	{
		long? num = GetLong(Transact($"TC{channel}:LIMITED=?@"), $"TC{channel}:LIMITED");
		if (num.HasValue)
		{
			long valueOrDefault = num.GetValueOrDefault();
			return valueOrDefault;
		}
		return null;
	}

	public void SetMaxDutyPercent(int channel, int percent)
	{
		if (percent < 0 || percent > 90)
		{
			throw new ArgumentOutOfRangeException("percent");
		}
		Transact($"TC{channel}:LIMITED={percent}");
		if (GetMaxDutyPercent(channel) != (double)percent)
		{
			throw new IOException($"通道{channel}最大输出百分比读回不符或超时");
		}
	}

	public string? GetModel()
	{
		return Transact("TEC=?@");
	}

	public string? GetFirmwareVersion()
	{
		return Transact("FPV=?@");
	}

	internal string IdentifyVoltageScale()
	{
		_voltageCountsPerVolt = null;
		Match model = Regex.Match(GetModel() ?? "", @"^OK:?TEC=([A-Za-z0-9]+)@$");
		Match firmware = Regex.Match(GetFirmwareVersion() ?? "", @"^OK:?FPV=([0-9]+)@$");
		if (!model.Success || !firmware.Success)
			return "电压标度待确认：型号或固件应答无效。电压留空，可重发配置后再读。";

		string name = model.Groups[1].Value;
		string revision = firmware.Groups[1].Value;
		bool measuredScale = string.Equals(name, "207D", StringComparison.OrdinalIgnoreCase) && revision == "5007";
		_voltageCountsPerVolt = measuredScale ? Tec207d5007VoltageCountsPerVolt : DocumentedVoltageCountsPerVolt;
		string basis = measuredScale ? "CH1 实测校核" : "RD105 协议示例";
		return $"TEC{name} 固件 {revision}，两路 OUTV 每伏 {_voltageCountsPerVolt:0} 计数（{basis}）";
	}

	public long? GetErrorBits()
	{
		return GetLong(Transact("ERRORCODE=?@"), "ERRORCODE");
	}

	public double? GetInteriorTemp()
	{
		return GetLong(Transact("SINTERIORTEMP=?@"), "SINTERIORTEMP");
	}

	public void SetTtlBaud(int index)
	{
		Transact($"BOUNDTABLEONE={index}");
	}

	public void SetSensorModel(int channel, int model)
	{
		WriteVerified($"TC{channel}:POLYOMIAL", model);
	}

	public int? GetSensorModel(int channel)
	{
		long? num = GetLong(Transact($"TC{channel}:POLYOMIAL=?@"), $"TC{channel}:POLYOMIAL");
		if (num.HasValue)
		{
			long valueOrDefault = num.GetValueOrDefault();
			return (int)valueOrDefault;
		}
		return null;
	}

	public void SetPtNominalOhms(int channel, double ohms)
	{
		WriteVerified($"TC{channel}:PT1000RP", (long)Math.Round(ohms * 1000.0));
	}

	public double? GetPtNominalOhms(int channel)
	{
		long? num = GetLong(Transact($"TC{channel}:PT1000RP=?@"), $"TC{channel}:PT1000RP");
		if (num.HasValue)
		{
			long valueOrDefault = num.GetValueOrDefault();
			return (double)valueOrDefault / 1000.0;
		}
		return null;
	}

	public void SetPtCoefficients(int channel, double a, double b, double c)
	{
		WriteVerified($"TC{channel}:PTA", (long)Math.Round(a * 1000000000.0));
		WriteVerified($"TC{channel}:PTB", (long)Math.Round(b * 1000000000000.0));
		WriteVerified($"TC{channel}:PTC", (long)Math.Round(c * 10000000000000000.0));
	}

	public void ConfigurePt100(int channel)
	{
		SetSensorModel(channel, 1);
		SetPtNominalOhms(channel, 100.0);
		SetPtCoefficients(channel, 0.0039083, -5.775E-07, -4.183E-12);
	}

	private void VerifyPt100(int channel)
	{
		Verify($"TC{channel}:POLYOMIAL", 1L);
		Verify($"TC{channel}:PT1000RP", 100000L);
		Verify($"TC{channel}:PTA", 3908300L);
		Verify($"TC{channel}:PTB", -577500L);
		Verify($"TC{channel}:PTC", -41830L);
	}

	public void ConfigurePt1000(int channel)
	{
		SetSensorModel(channel, 1);
		SetPtNominalOhms(channel, 1000.0);
		SetPtCoefficients(channel, 0.0039083, -5.775E-07, -4.183E-12);
	}

	public double? GetResistanceOhms(int channel)
	{
		long? num = GetLong(Transact($"TC{channel}:RESISTOR=?@"), $"TC{channel}:RESISTOR");
		if (num.HasValue)
		{
			long valueOrDefault = num.GetValueOrDefault();
			if (valueOrDefault > 0)
			{
				return (double)valueOrDefault / 1000000.0;
			}
		}
		return null;
	}

	public Snapshot PollSnapshot(CancellationToken token = default(CancellationToken))
	{
		Snapshot snapshot = new Snapshot
		{
			ErrorBits = Read("ERRORCODE")
		};
		for (int i = 0; i < 2; i++)
		{
			int value = i + 1;
			bool?[] output = snapshot.Output;
			int num = i;
			output[num] = Read($"TC{value}:ENABLE") switch
			{
				0L => (bool?)false, 
				1L => true, 
				_ => null, 
			};
			snapshot.Targets[i] = ToCelsius(Read($"TC{value}:TG"));
			snapshot.PidModes[i] = Read($"TC{value}:AUTOPID");
		}
		snapshot.Res1 = Resistance(1);
		snapshot.Res2 = Resistance(2);
		snapshot.Duty1 = Duty(1);
		snapshot.Duty2 = Duty(2);
		snapshot.Temp1 = Temperature(1);
		snapshot.Temp2 = Temperature(2);
		token.ThrowIfCancellationRequested();
		string? keyData = Transact(OutputVoltageQuery);
		for (int i = 0; i < 2; i++)
		{
			token.ThrowIfCancellationRequested();
			int channel = i + 1;
			snapshot.OutputVolts[i] = ParseOutputVolts(keyData, channel, _voltageCountsPerVolt);
			long? milliamps = ReadChannel(channel, "CURRENT");
			snapshot.OutputAmps[i] = milliamps >= 0 ? milliamps / 1000.0 : null;
		}
		token.ThrowIfCancellationRequested();
		return snapshot;
		double? Duty(int ch)
		{
			long num2 = Read($"TC{ch}:PWMDUTY");
			if (num2 < -2000000 || num2 > 2000000)
			{
				return null;
			}
			return (double)num2 / 20000.0;
		}
		long Read(string key)
		{
			token.ThrowIfCancellationRequested();
			return GetLong(Transact(key + "=?"), key) ?? throw new IOException(key + " 无有效应答");
		}
		double? Resistance(int ch)
		{
			long num2 = Read($"TC{ch}:RESISTOR");
			if (num2 <= 0)
			{
				return null;
			}
			return (double)num2 / 1000000.0;
		}
		double? Temperature(int ch)
		{
			long num2 = Read($"TC{ch}:TCADJTEMP");
			if (num2 < -40000000 || num2 > 100000000)
			{
				return null;
			}
			return ToCelsius(num2);
		}
	}

	internal static double? ParseOutputVolts(string? response, int channel, double? countsPerVolt)
	{
		if (response == null || !countsPerVolt.HasValue)
			return null;
		Match match = Regex.Match(response, $@"(?:^|@)(?:OK)?TC{channel}:OUTV=(-?\d+)@");
		return match.Success && long.TryParse(match.Groups[1].Value, out long raw)
			? raw / countsPerVolt.Value
			: null;
	}

	public void Dispose()
	{
		Close();
	}
}
