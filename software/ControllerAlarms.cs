using System.Collections.Generic;

namespace TecTemperatureApp;

internal static class ControllerAlarms
{
	private const long KnownBits = 1647L;

	private static readonly string[] SystemMessages = new string[4] { "控制器高温降额", "控制器过温停机", "供电电压过低", "供电电压过高" };

	public static string? BlockingReason(long? code, int channel)
	{
		if (code.HasValue)
		{
			long valueOrDefault = code.GetValueOrDefault();
			List<string> list = new List<string>();
			for (int i = 0; i < SystemMessages.Length; i++)
			{
				if ((valueOrDefault & (1L << i)) != 0L)
				{
					list.Add(SystemMessages[i]);
				}
			}
			if ((valueOrDefault & -1648) != 0L)
			{
				list.Add($"未知故障位 0x{valueOrDefault & -1648:X}");
			}
			if ((valueOrDefault & ((channel == 1) ? 32 : 512)) != 0L)
			{
				list.Add("本路温度越界");
			}
			if (list.Count != 0)
			{
				return string.Join("、", list);
			}
			return null;
		}
		return "故障状态未确认";
	}

	public static bool IsLimited(long? code, int channel)
	{
		if (code.HasValue)
		{
			long valueOrDefault = code.GetValueOrDefault();
			return (valueOrDefault & ((channel == 1) ? 64 : 1024)) != 0;
		}
		return false;
	}
}
