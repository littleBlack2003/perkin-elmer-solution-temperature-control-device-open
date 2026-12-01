using System;
using System.Drawing;
using System.IO;
using System.IO.Ports;
using System.Linq;
using System.Media;
using System.Runtime.CompilerServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Win32;

namespace TecTemperatureApp;

public sealed class MainForm : Form
{
	private static readonly float UiScale = GetUiScale();

	private readonly Tec207dClient _client;

	private readonly Func<string, bool> _confirmUnverifiedDisconnect;

	private readonly System.Windows.Forms.Timer _poll = new System.Windows.Forms.Timer
	{
		Interval = 500
	};

	private readonly ComboBox _cmbPort = new ComboBox
	{
		DropDownStyle = ComboBoxStyle.DropDownList,
		Width = S(110f)
	};

	private readonly TextBox _txtBaud = new TextBox
	{
		Text = "9600",
		Width = S(70f)
	};

	private readonly ToolTip _tips = new ToolTip();

	private readonly Button _btnRefresh = new Button
	{
		Text = "刷新",
		AutoSize = true
	};

	private readonly Button _btnConnect = new Button
	{
		Text = "连接",
		AutoSize = true
	};

	private readonly Button _btnPt100 = new Button
	{
		Text = "重发保护及 PT100 配置",
		AutoSize = true
	};

	private readonly Label _lblDev = new Label
	{
		Text = "未连接",
		AutoSize = true,
		ForeColor = Color.Gray
	};

	private readonly Label _lblPv1 = MakePvLabel(Color.OrangeRed);

	private readonly Label _lblPv2 = MakePvLabel(Color.RoyalBlue);

	private readonly NumericUpDown _numTarget1 = MakeTarget();

	private readonly NumericUpDown _numTarget2 = MakeTarget();

	private readonly Button _btnOutput1 = new Button
	{
		Text = "开启输出",
		AutoSize = true,
		ForeColor = Color.DarkGreen
	};

	private readonly Button _btnOutput2 = new Button
	{
		Text = "开启输出",
		AutoSize = true,
		ForeColor = Color.DarkGreen
	};

	private readonly Button _btnSet1 = new Button
	{
		Text = "设定目标",
		AutoSize = true
	};

	private readonly Button _btnSet2 = new Button
	{
		Text = "设定目标",
		AutoSize = true
	};

	private readonly Button _btnAutotune1 = new Button
	{
		Text = "PID 自整定",
		AutoSize = true
	};

	private readonly Button _btnAutotune2 = new Button
	{
		Text = "PID 自整定",
		AutoSize = true
	};

	private readonly Button _btnCancelAutotune1 = new Button
	{
		Text = "取消整定",
		AutoSize = true,
		ForeColor = Color.DarkOrange
	};

	private readonly Button _btnCancelAutotune2 = new Button
	{
		Text = "取消整定",
		AutoSize = true,
		ForeColor = Color.DarkOrange
	};

	private readonly Label _lblInfo1 = new Label
	{
		Text = "—",
		AutoSize = true,
		ForeColor = Color.Gray
	};

	private readonly Label _lblInfo2 = new Label
	{
		Text = "—",
		AutoSize = true,
		ForeColor = Color.Gray
	};

	private readonly Label _lblStable1 = new Label
	{
		Text = "—",
		AutoSize = true
	};

	private readonly Label _lblStable2 = new Label
	{
		Text = "—",
		AutoSize = true
	};

	private readonly NumericUpDown _numStableBand = new NumericUpDown
	{
		Minimum = 0.05m,
		Maximum = 2m,
		DecimalPlaces = 2,
		Increment = 0.05m,
		Value = 0.20m,
		Width = S(60f)
	};

	private readonly NumericUpDown _numStableSec = new NumericUpDown
	{
		Minimum = 5m,
		Maximum = 600m,
		Increment = 5m,
		Value = 30m,
		Width = S(60f)
	};

	private readonly CheckBox _chkBeep = new CheckBox
	{
		Text = "稳定提示音",
		AutoSize = true,
		Checked = true
	};

	private readonly bool[] _stable = new bool[2];

	private readonly TrendChart _chart = new TrendChart
	{
		Dock = DockStyle.Fill,
		Height = 200
	};

	private readonly TextBox _txtLog = new TextBox
	{
		Multiline = true,
		ReadOnly = true,
		ScrollBars = ScrollBars.Vertical,
		Dock = DockStyle.Fill,
		Font = new Font("Consolas", 9f)
	};

	private readonly ComboBox _heater = new ComboBox
	{
		DropDownStyle = ComboBoxStyle.DropDownList,
		Width = S(150f)
	};

	private readonly double?[] _confirmed = new double?[2];

	private readonly long?[] _since = new long?[2];

	private bool _sessionActive;

	private bool _transition;

	private bool _communicationOk;

	private bool _closing;

	private long? _lastSampleTick;

	private long? _lastCompletedSampleTick;

	private readonly SemaphoreSlim _bus = new SemaphoreSlim(1, 1);

	private CancellationTokenSource? _pollCancellation;

	private CancellationTokenSource? _commandCancellation;

	private readonly bool?[] _output = new bool?[2];

	private readonly double?[] _deviceTarget = new double?[2];

	private const int FreshnessMs = 3000;

	private readonly double[] _currentLimits = new double[2];

	private readonly bool[] _protectionFault = new bool[2];

	private readonly NumericUpDown[] _clampInputs = new NumericUpDown[2]
	{
		NewClampInput(),
		NewClampInput()
	};

	private bool _configurationReady;

	private readonly Label _difference = new Label
	{
		AutoSize = true,
		Text = "两路温差：—"
	};

	private readonly Label _ready = new Label
	{
		AutoSize = true,
		Text = "恒温采谱：未连接"
	};

	private readonly Label _recordState = new Label
	{
		AutoSize = true,
		Text = "未开始记录"
	};

	private readonly Button _retryCsv = new Button
	{
		AutoSize = true,
		Text = "选择目录并恢复记录",
		Visible = false
	};

	private readonly Label[] _deviceTargets = new Label[2]
	{
		new Label
		{
			AutoSize = true
		},
		new Label
		{
			AutoSize = true
		}
	};

	private readonly NumericUpDown[] _slopes = new NumericUpDown[2]
	{
		new NumericUpDown(),
		new NumericUpDown()
	};

	private readonly double[] _appliedSlope = new double[2];

	private readonly Label[] _pidStatus = new Label[2]
	{
		new Label
		{
			AutoSize = true
		},
		new Label
		{
			AutoSize = true
		}
	};

	private readonly bool[] _pidObserved = new bool[2];

	private readonly int[] _dutyCaps = new int[2];

	private StreamWriter? _csv;

	private string _csvPath = "";

	private SplitContainer? _bottomSplit;

	private readonly bool[] _stopUnconfirmed = new bool[2];

	private readonly DateTime[] _lastResWarn = new DateTime[2]
	{
		DateTime.MinValue,
		DateTime.MinValue
	};

	private DateTime? _lastSave;

	private const string NoElectricalReading = "实测输出电压 — V    电流 — A    输出比例 — %";
	private readonly Label[] _electricalReadings =
	{
		new Label { AutoSize = true, Text = NoElectricalReading },
		new Label { AutoSize = true, Text = NoElectricalReading }
	};

	private const string CsvColumns = "时间,参比PV(°C),样品PV(°C),参比SV(°C),样品SV(°C),参比整定模式,样品整定模式,绝对温差(°C),同温判定,参比输出使能,样品输出使能,设备故障码,恒温采谱状态,参比输出电压(V),样品输出电压(V),参比输出电流(A),样品输出电流(A),参比输出比例(%),样品输出比例(%)";

	private static float GetUiScale()
	{
		try
		{
			using Graphics graphics = Graphics.FromHwnd(IntPtr.Zero);
			float num = graphics.DpiY / 96f;
			if (num > 1.01f)
			{
				return num;
			}
		}
		catch
		{
		}
		try
		{
			using RegistryKey registryKey = Registry.CurrentUser.OpenSubKey("Control Panel\\Desktop\\WindowMetrics");
			if (registryKey?.GetValue("AppliedDPI") is int num2 && num2 >= 96)
			{
				return (float)num2 / 96f;
			}
		}
		catch
		{
		}
		return 1f;
	}

	private static int S(float px)
	{
		return (int)Math.Round(px * UiScale);
	}

	private static NumericUpDown NewClampInput()
	{
		return new NumericUpDown
		{
			DecimalPlaces = 1,
			Minimum = 0.5m,
			Maximum = 2.0m,
			Increment = 0.1m,
			Value = 2.0m
		};
	}

	private void LockPowerSettings(bool locked)
	{
		_heater.Enabled = !locked;
		NumericUpDown[] clampInputs = _clampInputs;
		for (int i = 0; i < clampInputs.Length; i++)
		{
			clampInputs[i].Enabled = !locked;
		}
	}

	public MainForm()
		: this(new Tec207dClient())
	{
	}

	internal MainForm(Tec207dClient client, Func<string, bool>? confirmUnverifiedDisconnect = null)
	{
		_client = client;
		_confirmUnverifiedDisconnect = confirmUnverifiedDisconnect ?? ((Func<string, bool>)((string message) => MessageBox.Show(this, message, "停机未全部确认", MessageBoxButtons.YesNo, MessageBoxIcon.Exclamation, MessageBoxDefaultButton.Button2) == DialogResult.Yes));
		Font = new Font("Microsoft YaHei UI", 9.5f);
		AutoScaleMode = AutoScaleMode.None;
		Text = "上位机12.01 — 双通道温控（TEC207D，V0.6.11.10-485）";
		_lblStable1.Font = (_lblStable2.Font = new Font(Font.FontFamily, 10f, FontStyle.Bold));
		Rectangle rectangle = Screen.PrimaryScreen?.WorkingArea ?? new Rectangle(0, 0, 1920, 1080);
		int val = (int)((double)((float)rectangle.Width / UiScale) * 0.94);
		int val2 = (int)((double)((float)rectangle.Height / UiScale) * 0.94);
		MinimumSize = new Size(S(880f), S(620f));
		Size = new Size(Math.Max(MinimumSize.Width, Math.Min(S(1360f), val)), Math.Max(MinimumSize.Height, Math.Min(S(920f), val2)));
		StartPosition = FormStartPosition.CenterScreen;
		try
		{
			RegistryKey registryKey = Registry.CurrentUser.OpenSubKey("Control Panel\\Desktop\\WindowMetrics");
			File.WriteAllText(Path.Combine(AppContext.BaseDirectory, "启动诊断.txt"), $"UiScale            = {UiScale}\nDeviceDpi(ctor)    = {DeviceDpi}\nScreenDc.DpiY      = {Graphics.FromHwnd(IntPtr.Zero).DpiY}\nRegAppliedDPI      = {registryKey?.GetValue("AppliedDPI") ?? "null"}\nWin.Size           = {Size.Width}x{Size.Height}\nScreen.WorkingArea = {rectangle.Width}x{rectangle.Height}\n");
		}
		catch
		{
		}
		_numStableBand.ValueChanged += (object? _, EventArgs _) =>
		{
			ResetQualification();
		};
		_numStableSec.ValueChanged += (object? _, EventArgs _) =>
		{
			ResetQualification();
		};
		NumericUpDown[] array = new NumericUpDown[4]
		{
			_numTarget1,
			_numTarget2,
			_slopes[0],
			_slopes[1]
		};
		for (int num = 0; num < array.Length; num++)
		{
			array[num].ValueChanged += (object? _, EventArgs _) =>
			{
				ClearReady();
				RefreshControls();
			};
		}
		BuildUi();
		_tips.SetToolTip(_txtBaud, "RS-485 默认 9600；TEC207D 的 TTL/Screen 口默认 38400");
		Shown += (object? _, EventArgs _) =>
		{
			ApplySplitRatio();
		};
		Resize += (object? _, EventArgs _) =>
		{
			ApplySplitRatio();
		};
		_btnRefresh.Click += (object? _, EventArgs _) =>
		{
			RefreshPorts();
		};
		_btnConnect.Click += async (object? _, EventArgs _) =>
		{
			await ToggleConnectAsync();
		};
		_btnPt100.Click += async (object? _, EventArgs _) =>
		{
			await ResendPt100Async();
		};
		_btnSet1.Click += async (object? _, EventArgs _) =>
		{
			await SetTargetAsync(1, _numTarget1);
		};
		_btnSet2.Click += async (object? _, EventArgs _) =>
		{
			await SetTargetAsync(2, _numTarget2);
		};
		_btnOutput1.Click += async (object? _, EventArgs _) =>
		{
			await SetEnableAsync(1, _output[0] == false);
		};
		_btnOutput2.Click += async (object? _, EventArgs _) =>
		{
			await SetEnableAsync(2, _output[1] == false);
		};
		_btnAutotune1.Click += async (object? _, EventArgs _) =>
		{
			await RunAutotuneAsync(1);
		};
		_btnAutotune2.Click += async (object? _, EventArgs _) =>
		{
			await RunAutotuneAsync(2);
		};
		_btnCancelAutotune1.Click += async (object? _, EventArgs _) =>
		{
			await CancelAutotuneAsync(1);
		};
		_btnCancelAutotune2.Click += async (object? _, EventArgs _) =>
		{
			await CancelAutotuneAsync(2);
		};
		_poll.Tick += async (object? _, EventArgs _) =>
		{
			await PollAsync();
		};
		_heater.Items.AddRange(new object[2] { "20 W / 最高 2 A", "40 W / 最高 2 A" });
		_heater.SelectedIndexChanged += (object? _, EventArgs _) =>
		{
			NumericUpDown[] clampInputs = _clampInputs;
			for (int i = 0; i < clampInputs.Length; i++)
			{
				clampInputs[i].Maximum = 2.0m;
			}
		};
		_heater.SelectedIndex = 0;
		FormClosing += async (object? _, FormClosingEventArgs e) =>
		{
			if (!_closing)
			{
				if (_transition)
				{
					e.Cancel = true;
				}
				else if (_sessionActive)
				{
					e.Cancel = true;
					if (await StopAndDisconnect())
					{
						_closing = true;
						Close();
					}
				}
			}
		};
		RefreshControls();
		RefreshPorts();
	}

	private static Label MakePvLabel(Color c)
	{
		return new Label
		{
			Text = "--.- °C",
			AutoSize = true,
			Font = new Font("Consolas", 26f, FontStyle.Bold),
			ForeColor = c
		};
	}

	private static NumericUpDown MakeTarget()
	{
		return new NumericUpDown
		{
			Minimum = 0m,
			Maximum = 100m,
			DecimalPlaces = 1,
			Increment = 0.5m,
			Value = 25m,
			Width = S(90f)
		};
	}

	private void BuildUi()
	{
		FlowLayoutPanel flowLayoutPanel = new FlowLayoutPanel
		{
			Dock = DockStyle.Fill,
			AutoSize = true,
			AutoSizeMode = AutoSizeMode.GrowAndShrink,
			WrapContents = true,
			Padding = new Padding(6, 8, 6, 4)
		};
		flowLayoutPanel.Controls.Add(new Label
		{
			Text = "串口：",
			AutoSize = true,
			Margin = new Padding(0, 6, 2, 0)
		});
		flowLayoutPanel.Controls.Add(_cmbPort);
		flowLayoutPanel.Controls.Add(new Label
		{
			Text = "波特率：",
			AutoSize = true,
			Margin = new Padding(10, 6, 2, 0)
		});
		flowLayoutPanel.Controls.Add(_txtBaud);
		flowLayoutPanel.Controls.Add(_btnRefresh);
		flowLayoutPanel.Controls.Add(new Label
		{
			Text = "加热棒",
			AutoSize = true
		});
		flowLayoutPanel.Controls.Add(_heater);
		flowLayoutPanel.Controls.Add(_btnConnect);
		flowLayoutPanel.Controls.Add(_btnPt100);
		flowLayoutPanel.Controls.Add(_lblDev);
		_lblDev.Margin = new Padding(10, 8, 0, 0);
		FlowLayoutPanel flowLayoutPanel2 = new FlowLayoutPanel
		{
			Dock = DockStyle.Fill,
			AutoSize = true,
			AutoSizeMode = AutoSizeMode.GrowAndShrink,
			WrapContents = true,
			Padding = new Padding(6, 2, 6, 2)
		};
		flowLayoutPanel2.Controls.Add(new Label
		{
			Text = "稳定判定：|PV−SV| ≤",
			AutoSize = true,
			Margin = new Padding(0, 6, 2, 0)
		});
		flowLayoutPanel2.Controls.Add(_numStableBand);
		flowLayoutPanel2.Controls.Add(new Label
		{
			Text = "°C，持续",
			AutoSize = true,
			Margin = new Padding(2, 6, 2, 0)
		});
		flowLayoutPanel2.Controls.Add(_numStableSec);
		flowLayoutPanel2.Controls.Add(new Label
		{
			Text = "秒；",
			AutoSize = true,
			Margin = new Padding(2, 6, 6, 0)
		});
		flowLayoutPanel2.Controls.Add(_chkBeep);
		flowLayoutPanel2.Controls.Add(_difference);
		flowLayoutPanel2.Controls.Add(_ready);
		TableLayoutPanel tableLayoutPanel = new TableLayoutPanel
		{
			Dock = DockStyle.Fill,
			ColumnCount = 2,
			RowCount = 1,
			AutoSize = true,
			AutoSizeMode = AutoSizeMode.GrowAndShrink
		};
		tableLayoutPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50f));
		tableLayoutPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50f));
		tableLayoutPanel.Controls.Add(BuildChannelPanel(0, "通道1 · 参比", _lblPv1, _numTarget1, _btnSet1, _btnOutput1, _btnAutotune1, _btnCancelAutotune1, _lblStable1, _lblInfo1), 0, 0);
		tableLayoutPanel.Controls.Add(BuildChannelPanel(1, "通道2 · 样品", _lblPv2, _numTarget2, _btnSet2, _btnOutput2, _btnAutotune2, _btnCancelAutotune2, _lblStable2, _lblInfo2), 1, 0);
		GroupBox groupBox = new GroupBox
		{
			Text = "温度趋势（10 min） · 橙红 CH1 参比 / 蓝 CH2 样品",
			Dock = DockStyle.Fill
		};
		groupBox.Controls.Add(_chart);
		GroupBox groupBox2 = new GroupBox
		{
			Text = "日志与记录",
			Dock = DockStyle.Fill
		};
		FlowLayoutPanel flowLayoutPanel3 = new FlowLayoutPanel
		{
			Dock = DockStyle.Top,
			AutoSize = true,
			WrapContents = true
		};
		Button button = new Button
		{
			Text = "显示 CSV 路径",
			AutoSize = true
		};
		button.Click += (object? _, EventArgs _) =>
		{
			Log((_csvPath.Length > 0) ? ("CSV：" + _csvPath) : "尚无记录文件");
		};
		_retryCsv.Click += (object? _, EventArgs _) =>
		{
			ChooseRecordingFolder();
		};
		flowLayoutPanel3.Controls.Add(button);
		flowLayoutPanel3.Controls.Add(_recordState);
		flowLayoutPanel3.Controls.Add(_retryCsv);
		groupBox2.Controls.Add(_txtLog);
		groupBox2.Controls.Add(flowLayoutPanel3);
		_bottomSplit = new SplitContainer
		{
			Dock = DockStyle.Fill,
			Orientation = Orientation.Vertical
		};
		_bottomSplit.Panel1.Controls.Add(groupBox);
		_bottomSplit.Panel2.Controls.Add(groupBox2);
		TableLayoutPanel tableLayoutPanel2 = new TableLayoutPanel
		{
			Dock = DockStyle.Fill,
			ColumnCount = 1,
			RowCount = 4,
			Padding = new Padding(6)
		};
		tableLayoutPanel2.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
		tableLayoutPanel2.RowStyles.Add(new RowStyle(SizeType.AutoSize));
		tableLayoutPanel2.RowStyles.Add(new RowStyle(SizeType.AutoSize));
		tableLayoutPanel2.RowStyles.Add(new RowStyle(SizeType.AutoSize));
		tableLayoutPanel2.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
		tableLayoutPanel2.Controls.Add(flowLayoutPanel, 0, 0);
		tableLayoutPanel2.Controls.Add(flowLayoutPanel2, 0, 1);
		tableLayoutPanel2.Controls.Add(tableLayoutPanel, 0, 2);
		tableLayoutPanel2.Controls.Add(_bottomSplit, 0, 3);
		Controls.Add(tableLayoutPanel2);
	}

	private void ApplySplitRatio()
	{
		SplitContainer bottomSplit = _bottomSplit;
		if (bottomSplit == null)
		{
			return;
		}
		try
		{
			int num = bottomSplit.Width - bottomSplit.Panel2MinSize - bottomSplit.SplitterWidth;
			if (num > bottomSplit.Panel1MinSize)
			{
				int num2 = Math.Max(bottomSplit.Panel1MinSize, Math.Min((int)((double)bottomSplit.Width * 0.62), num));
				if (num2 != bottomSplit.SplitterDistance)
				{
					bottomSplit.SplitterDistance = num2;
				}
			}
		}
		catch
		{
		}
	}

	private GroupBox BuildChannelPanel(int index, string title, Label pv, NumericUpDown target, Button set, Button outputButton, Button autotune, Button cancelAutotune, Label stable, Label info)
	{
		GroupBox groupBox = new GroupBox
		{
			Text = title,
			Dock = DockStyle.Fill,
			Padding = new Padding(12, 6, 12, 8),
			AutoSize = true,
			AutoSizeMode = AutoSizeMode.GrowAndShrink
		};
		TableLayoutPanel tableLayoutPanel = new TableLayoutPanel
		{
			Dock = DockStyle.Top,
			ColumnCount = 1,
			RowCount = 5,
			AutoSize = true,
			AutoSizeMode = AutoSizeMode.GrowAndShrink
		};
		tableLayoutPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
		FlowLayoutPanel flowLayoutPanel = new FlowLayoutPanel
		{
			Dock = DockStyle.Fill,
			AutoSize = true,
			WrapContents = false,
			Margin = new Padding(0)
		};
		flowLayoutPanel.Controls.Add(pv);
		FlowLayoutPanel flowLayoutPanel2 = new FlowLayoutPanel
		{
			Dock = DockStyle.Fill,
			AutoSize = true,
			WrapContents = false,
			Margin = new Padding(0, 2, 0, 4)
		};
		flowLayoutPanel2.Controls.Add(stable);
		FlowLayoutPanel flowLayoutPanel3 = new FlowLayoutPanel
		{
			Dock = DockStyle.Fill,
			AutoSize = true,
			WrapContents = false,
			Margin = new Padding(0, 2, 0, 2)
		};
		flowLayoutPanel3.Controls.Add(new Label
		{
			Text = "SV:",
			AutoSize = true,
			Margin = new Padding(0, 8, 2, 0)
		});
		flowLayoutPanel3.Controls.Add(target);
		flowLayoutPanel3.Controls.Add(new Label
		{
			Text = "°C",
			AutoSize = true,
			Margin = new Padding(2, 8, 8, 0)
		});
		flowLayoutPanel3.Controls.Add(set);
		flowLayoutPanel3.Controls.Add(outputButton);
		outputButton.Margin = new Padding(8, 6, 0, 0);
		FlowLayoutPanel flowLayoutPanel4 = new FlowLayoutPanel
		{
			Dock = DockStyle.Fill,
			AutoSize = true,
			WrapContents = false,
			Margin = new Padding(0)
		};
		flowLayoutPanel4.Controls.Add(autotune);
		flowLayoutPanel4.Controls.Add(cancelAutotune);
		flowLayoutPanel4.Controls.Add(info);
		cancelAutotune.Margin = new Padding(6, 0, 0, 0);
		info.Margin = new Padding(12, 8, 0, 0);
		tableLayoutPanel.Controls.Add(flowLayoutPanel, 0, 0);
		tableLayoutPanel.Controls.Add(flowLayoutPanel2, 0, 1);
		tableLayoutPanel.Controls.Add(flowLayoutPanel3, 0, 2);
		tableLayoutPanel.Controls.Add(flowLayoutPanel4, 0, 3);
		FlowLayoutPanel flowLayoutPanel5 = new FlowLayoutPanel
		{
			Dock = DockStyle.Fill,
			AutoSize = true
		};
		flowLayoutPanel5.Controls.Add(new Label
		{
			Text = "最大输出电流 (A)",
			AutoSize = true
		});
		NumericUpDown numericUpDown = _clampInputs[index];
		numericUpDown.AccessibleName = title + " 最大输出电流 (A)";
		numericUpDown.Width = S(65f);
		flowLayoutPanel5.Controls.Add(numericUpDown);
		tableLayoutPanel.Controls.Add(flowLayoutPanel5, 0, 4);
		tableLayoutPanel.RowCount = 6;
		_pidStatus[index].Text = "PID：未连接";
		tableLayoutPanel.Controls.Add(_pidStatus[index], 0, 5);
		tableLayoutPanel.RowCount = 7;
		FlowLayoutPanel flowLayoutPanel6 = new FlowLayoutPanel
		{
			Dock = DockStyle.Fill,
			AutoSize = true
		};
		NumericUpDown numericUpDown2 = _slopes[index];
		numericUpDown2.DecimalPlaces = 1;
		numericUpDown2.Increment = 0.1m;
		numericUpDown2.Maximum = 5m;
		numericUpDown2.Width = S(60f);
		flowLayoutPanel6.Controls.Add(new Label
		{
			Text = "升温限速 ℃/min（0 不限）",
			AutoSize = true
		});
		flowLayoutPanel6.Controls.Add(numericUpDown2);
		flowLayoutPanel6.Controls.Add(_deviceTargets[index]);
		tableLayoutPanel.Controls.Add(flowLayoutPanel6, 0, 6);
		tableLayoutPanel.RowCount = 8;
		tableLayoutPanel.Controls.Add(_electricalReadings[index], 0, 7);
		set.Text = "应用目标和限速";
		groupBox.Controls.Add(tableLayoutPanel);
		outputButton.Enabled = false;
		set.Enabled = false;
		autotune.Enabled = false;
		cancelAutotune.Enabled = false;
		return groupBox;
	}

	private void RefreshPorts()
	{
		_cmbPort.Items.Clear();
		ComboBox.ObjectCollection items = _cmbPort.Items;
		object[] portNames = SerialPort.GetPortNames();
		items.AddRange(portNames);
		if (_cmbPort.Items.Count > 0)
		{
			_cmbPort.SelectedIndex = 0;
		}
		try
		{
			string settingFile = Path.Combine(AppContext.BaseDirectory, "串口设置.txt");
			if (File.Exists(settingFile))
			{
				string[] lines = File.ReadAllLines(settingFile);
				if (lines.Length > 0)
				{
					int savedIndex = _cmbPort.Items.IndexOf(lines[0].Trim());
					if (savedIndex >= 0)
					{
						_cmbPort.SelectedIndex = savedIndex;
					}
				}
				if (lines.Length > 1 && int.TryParse(lines[1].Trim(), out int savedBaud) && savedBaud > 0)
				{
					_txtBaud.Text = savedBaud.ToString();
				}
			}
		}
		catch
		{
		}
	}

	private void Log(string msg)
	{
		if (_txtLog.TextLength > 200000)
		{
			_txtLog.Clear();
		}
		_txtLog.AppendText($"[{DateTime.Now:HH:mm:ss}] {msg}\r\n");
	}

	private NumericUpDown TargetBox(int ch)
	{
		if (ch != 1)
		{
			return _numTarget2;
		}
		return _numTarget1;
	}

	private Button OutputButton(int ch)
	{
		if (ch != 1)
		{
			return _btnOutput2;
		}
		return _btnOutput1;
	}

	private void RefreshControls()
	{
		bool flag = !_transition && _commandCancellation == null;
		bool flag2 = flag && _sessionActive && _communicationOk && _configurationReady;
		_btnConnect.Enabled = !_transition;
		_btnConnect.Text = (_sessionActive ? "停两路并断开" : "连接");
		ComboBox cmbPort = _cmbPort;
		TextBox txtBaud = _txtBaud;
		bool flag3 = (_btnRefresh.Enabled = !_sessionActive && !_transition);
		bool enabled = (txtBaud.Enabled = flag3);
		cmbPort.Enabled = enabled;
		LockPowerSettings(_sessionActive || _transition);
		_btnPt100.Enabled = _sessionActive & flag;
		for (int i = 1; i <= 2; i++)
		{
			int num = i - 1;
			bool? flag6 = _output[num];
			bool flag7 = flag2 && flag6.HasValue && !_stopUnconfirmed[num] && !_protectionFault[num];
			bool flag8 = flag7 && _confirmed[num] == (double)TargetBox(i).Value && (double)_slopes[num].Value == _appliedSlope[num] && _dutyCaps[num] > 0;
			((i == 1) ? _btnSet1 : _btnSet2).Enabled = flag7;
			((i == 1) ? _btnAutotune1 : _btnAutotune2).Enabled = flag8 && flag6 == true && !_pidObserved[num];
			((i == 1) ? _btnCancelAutotune1 : _btnCancelAutotune2).Enabled = flag && _sessionActive && _pidObserved[num];
			OutputButton(i).Enabled = flag && _sessionActive && ((flag6 != false) | flag8);
			NumericUpDown numericUpDown = TargetBox(i);
			enabled = (_slopes[num].Enabled = flag);
			numericUpDown.Enabled = enabled;
		}
	}

	private void SetOutput(int ch, bool? state)
	{
		int num = ch - 1;
		if (_output[num] != state)
		{
			ResetChannelQualification(num);
		}
		_output[num] = state;
		if (state == false)
		{
			_stopUnconfirmed[num] = false;
		}
		Button button = OutputButton(ch);
		string text;
		Color color;
		if (state.HasValue)
		{
			text = ((state != true) ? "开启输出" : "停止输出");
			color = ((state != true) ? Color.DarkGreen : Color.Firebrick);
		}
		else
		{
			text = "停止（状态未知）";
			color = Color.DarkOrange;
		}
		button.Text = text;
		button.ForeColor = color;
	}

	private async Task ToggleConnectAsync()
	{
		if (_transition)
		{
			return;
		}
		if (!_sessionActive)
		{
			_transition = true;
			_configurationReady = (_communicationOk = false);
			RefreshControls();
			try
			{
				string port = _cmbPort.Text;
				int baud = int.Parse(_txtBaud.Text);
				Array.Clear(_confirmed);
				Array.Clear(_deviceTarget);
				Array.Clear(_pidObserved);
				for (int i = 0; i < 2; i++)
				{
					_currentLimits[i] = (double)_clampInputs[i].Value;
					_appliedSlope[i] = (double)_slopes[i].Value;
				}
				await Task.Run(() =>
				{
					_client.Open(port, baud);
				});
				try
				{
					File.WriteAllLines(Path.Combine(AppContext.BaseDirectory, "串口设置.txt"), new string[2] { port, baud.ToString() });
				}
				catch
				{
				}
				Log($"串口 {port} 已打开：{baud}-8-N-1（RS-485 常用 9600，TTL 常用 38400）");
				_sessionActive = true;
				_chart.Clear();
				TrendChart chart = _chart;
				double? target = (_chart.Target2 = null);
				chart.Target1 = target;
				ResetReadings();
				_lastSave = null;
				_csvPath = "";
				await ConfigureSessionAsync(adoptTargets: true);
				return;
			}
			catch (Exception ex)
			{
				_configurationReady = false;
				SetDeviceStatus(_sessionActive ? "配置失败 · 仅监视/停机" : "未连接", Color.Firebrick);
				Log("连接或初始化失败：" + ex.Message);
				return;
			}
			finally
			{
				_transition = false;
				if (_sessionActive)
				{
					StartCsv(AppContext.BaseDirectory);
					_poll.Start();
				}
				RefreshControls();
			}
		}
		await StopAndDisconnect();
	}

	private async Task ConfigureSessionAsync(bool adoptTargets, CancellationToken token = default(CancellationToken))
	{
		_configurationReady = false;
		Tec207dClient.StopResult[] array = await Task.Run((Func<Tec207dClient.StopResult[]>)_client.StopBoth);
		ReportStops(array);
		if (array.Any((Tec207dClient.StopResult r) => !r.ConfirmedOff))
		{
			throw new IOException("两路尚未都确认关闭，未写入配置。请核实加热电源后重试");
		}
		token.ThrowIfCancellationRequested();
		Log(await Task.Run(_client.IdentifyVoltageScale, token));
		double[] array2 = await Task.Run(() =>
		{
			token.ThrowIfCancellationRequested();
			_client.ConfigureProtection();
			double[] array3 = new double[2];
			for (int i = 1; i <= 2; i++)
			{
				token.ThrowIfCancellationRequested();
				_client.CancelAutotune(i);
				token.ThrowIfCancellationRequested();
				_client.SetSlopePerMinute(i, _appliedSlope[i - 1]);
				_client.ConfigurePt100(i);
				token.ThrowIfCancellationRequested();
				double? maxDutyPercent = _client.GetMaxDutyPercent(i);
				if (!maxDutyPercent.HasValue || maxDutyPercent < 0.0 || maxDutyPercent > 90.0 || maxDutyPercent != Math.Truncate(maxDutyPercent.Value))
				{
					throw new IOException($"通道{i} 设备原有输出上限读回无效，禁止开启加热");
				}
				_dutyCaps[i - 1] = (int)maxDutyPercent.Value;
				_client.SetModeHeating(i);
				_client.SetNoSensorProtect(i);
				_client.SetPowerOnModeOff(i);
				token.ThrowIfCancellationRequested();
				_client.SetOverTempHigh(i, 102.0);
				_client.SetOverTempLow(i, 0.0);
				_client.SetMaxCurrentLimit(i, _currentLimits[i - 1]);
				array3[i - 1] = _client.GetTargetTemp(i) ?? throw new IOException($"通道{i} 目标读回失败");
			}
			return array3;
		});
		token.ThrowIfCancellationRequested();
		for (int num = 0; num < 2; num++)
		{
			double num2 = array2[num];
			if (adoptTargets && num2 >= 0.0 && num2 <= 100.0)
			{
				_confirmed[num] = num2;
				TargetBox(num + 1).Value = (decimal)num2;
			}
			UpdateDeviceTarget(num, num2);
		}
		Array.Clear(_protectionFault);
		_configurationReady = true;
		SetDeviceStatus("串口已打开 · 等待采样", Color.DimGray);
		for (int num3 = 0; num3 < 2; num3++)
		{
			Log($"通道{num3 + 1} 最大输出电流已读回确认：{_currentLimits[num3]:0.0} A。保留设备原有输出上限 {_dutyCaps[num3]}%。");
			if (_dutyCaps[num3] == 0)
			{
				Log($"通道{num3 + 1} 设备输出上限为零，本路禁止启动。");
			}
		}
	}

	private void ReportStops(Tec207dClient.StopResult[] stops)
	{
		foreach (Tec207dClient.StopResult stopResult in stops)
		{
			_stopUnconfirmed[stopResult.Channel - 1] = !stopResult.ConfirmedOff;
			SetOutput(stopResult.Channel, stopResult.Output);
			Log(stopResult.Status);
		}
	}

	private async Task<bool> StopAndDisconnect()
	{
		if (_transition || !_sessionActive)
		{
			return false;
		}
		_transition = true;
		_poll.Stop();
		_commandCancellation?.Cancel();
		_pollCancellation?.Cancel();
		ClearReady();
		RefreshControls();
		SetDeviceStatus("正在确认两路停机", Color.DarkOrange);
		await _bus.WaitAsync();
		try
		{
			Tec207dClient.StopResult[] array = await Task.Run((Func<Tec207dClient.StopResult[]>)_client.StopBoth);
			ReportStops(array);
			bool flag = array.All((Tec207dClient.StopResult s) => s.ConfirmedOff);
			if (!flag)
			{
				string text = string.Join(Environment.NewLine, array.Select((Tec207dClient.StopResult s) => s.Status));
				SetDeviceStatus("停机未全部确认", Color.Firebrick);
				if (!_confirmUnverifiedDisconnect(text + "\n请现场核实并切断加热电源。仍要断开通信吗？"))
				{
					_communicationOk = false;
					ResetReadings();
					return false;
				}
			}
			try
			{
				_client.Close();
			}
			catch (Exception ex)
			{
				Log("串口关闭异常：" + ex.Message);
			}
			CloseCsv();
			_sessionActive = (_configurationReady = (_communicationOk = false));
			Array.Clear(_pidObserved);
			Array.Clear(_confirmed);
			Array.Clear(_deviceTarget);
			Label[] pidStatus = _pidStatus;
			for (int num = 0; num < pidStatus.Length; num++)
			{
				pidStatus[num].Text = "PID：未连接";
			}
			pidStatus = _deviceTargets;
			for (int num = 0; num < pidStatus.Length; num++)
			{
				pidStatus[num].Text = "";
			}
			ResetReadings();
			SetDeviceStatus(flag ? "已断开 · 双路已停" : "已断开 · 输出未确认", flag ? Color.Gray : Color.Firebrick);
			return true;
		}
		finally
		{
			_bus.Release();
			_transition = false;
			if (_sessionActive)
			{
				_poll.Start();
			}
			RefreshControls();
		}
	}

	private async Task RunCommand(Func<CancellationToken, Task> action)
	{
		if (_transition || !_sessionActive || _commandCancellation != null)
		{
			return;
		}
		using CancellationTokenSource cancellation = new CancellationTokenSource();
		_commandCancellation = cancellation;
		_pollCancellation?.Cancel();
		ClearReady();
		RefreshControls();
		await _bus.WaitAsync();
		try
		{
			cancellation.Token.ThrowIfCancellationRequested();
			await action(cancellation.Token);
		}
		catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
		{
		}
		catch (Exception ex2)
		{
			Log("操作未确认：" + ex2.Message);
		}
		finally
		{
			_commandCancellation = null;
			_bus.Release();
			RefreshControls();
		}
	}

	private Task ResendPt100Async()
	{
		return RunCommand(async (CancellationToken token) =>
		{
			if (_output.Any((bool? o) => o == true))
			{
				Log("请先停止已开启的通道，再重发配置");
			}
			else
			{
				ResetQualification();
				await ConfigureSessionAsync(adoptTargets: false, token);
			}
		});
	}

	private Task SetTargetAsync(int ch, NumericUpDown num)
	{
		return RunCommand(async (CancellationToken token) =>
		{
			int i = ch - 1;
			if (!_configurationReady || !_communicationOk || !_output[i].HasValue || _stopUnconfirmed[i] || _protectionFault[i])
			{
				throw new IOException("设备或输出状态尚未确认，请先核实停机状态");
			}
			double requested = (double)num.Value;
			double slope = (double)_slopes[i].Value;
			bool expectedOn = _output[i] == true;
			ResetChannelQualification(i);
			Tec207dClient.SetpointResult setpointResult = await Task.Run(() => _client.ApplySetpoint(ch, requested, slope, expectedOn, token));
			if (!setpointResult.Applied)
			{
				_stopUnconfirmed[i] = setpointResult.Output != false;
			}
			SetOutput(ch, setpointResult.Output);
			_confirmed[i] = (setpointResult.Applied ? new double?(requested) : ((double?)null));
			if (setpointResult.Applied)
			{
				_appliedSlope[i] = slope;
			}
			UpdateDeviceTarget(i, setpointResult.Target);
			Log($"通道{ch} {setpointResult.Message}");
			if (setpointResult.Applied)
			{
				Log($"设备目标 {requested:0.0} ℃，限速 {(double)Tec207dClient.SlopeRegister(slope) * 0.06:0.00} ℃/min（0 不限）");
			}
			else if (setpointResult.Output != false)
			{
				SetDeviceStatus($"通道{ch} 停机未确认，请现场断热", Color.Firebrick);
			}
		});
	}

	private Task SetEnableAsync(int ch, bool on)
	{
		return RunCommand(async (CancellationToken token) =>
		{
			int i = ch - 1;
			if (!on)
			{
				Tec207dClient.StopResult stopResult = await Task.Run(() => _client.StopChannel(ch));
				_stopUnconfirmed[i] = !stopResult.ConfirmedOff;
				SetOutput(ch, stopResult.Output);
				Log(stopResult.Status);
				if (!stopResult.ConfirmedOff)
				{
					SetDeviceStatus($"通道{ch} 停机未确认，请现场断热", Color.Firebrick);
				}
			}
			else
			{
				try
				{
					if (!_communicationOk || !_configurationReady || _protectionFault[i] || _stopUnconfirmed[i] || (double)_slopes[i].Value != _appliedSlope[i])
					{
						throw new IOException("保护设置、通信或升温限速尚未确认");
					}
					double target = (double)TargetBox(ch).Value;
					await Task.Run(() =>
					{
						_client.VerifySlope(ch, _appliedSlope[i], token);
						_client.StartHeating(ch, _confirmed[i], target, _dutyCaps[i], _currentLimits[i], token);
					});
					SetOutput(ch, true);
					Log($"通道{ch} 输出已确认开启");
				}
				catch (Exception ex) when (!(ex is OperationCanceledException))
				{
					Tec207dClient.StopResult stopResult2 = await Task.Run(() => _client.StopChannel(ch));
					_stopUnconfirmed[i] = !stopResult2.ConfirmedOff;
					SetOutput(ch, stopResult2.Output);
					Log($"通道{ch} 启动失败：{ex.Message}。{stopResult2.Status}");
					if (!stopResult2.ConfirmedOff)
					{
						SetDeviceStatus($"通道{ch} 停机未确认，请现场断热", Color.Firebrick);
					}
				}
			}
		});
	}

	private Task RunAutotuneAsync(int ch)
	{
		return RunCommand(async (CancellationToken token) =>
		{
			int i = ch - 1;
			double target = (double)TargetBox(ch).Value;
			if (!_configurationReady || !_communicationOk || _stopUnconfirmed[i] || _protectionFault[i] || _confirmed[i] != target || (double)_slopes[i].Value != _appliedSlope[i])
			{
				throw new IOException("请先确认设备连接并应用目标和限速");
			}
			if (!(await CheckRunningProtectionAsync(i, token) != null))
			{
				try
				{
					await Task.Run(() =>
					{
						_client.StartVerifiedAutotune(ch, target, _dutyCaps[i], token);
					});
				}
				catch (Exception ex) when (!(ex is OperationCanceledException))
				{
					_protectionFault[i] = true;
					ResetChannelQualification(i);
					Tec207dClient.StopResult stopResult = await Task.Run(() => _client.StopChannel(ch));
					_stopUnconfirmed[i] = !stopResult.ConfirmedOff;
					SetOutput(ch, stopResult.Output);
					Log($"通道{ch} 自整定启动未确认：{ex.Message}。{stopResult.Status}。请停机后重发保护配置。");
					if (!stopResult.ConfirmedOff)
					{
						SetDeviceStatus($"通道{ch} 停机未确认，请现场断热", Color.Firebrick);
					}
					return;
				}
				ResetChannelQualification(i);
				_pidObserved[i] = true;
				_pidStatus[i].Text = "PID：设备正在自整定";
				Log($"通道{ch} 已读回自整定状态，目标 {target:0.0} ℃");
			}
		});
	}

	private Task CancelAutotuneAsync(int ch)
	{
		return RunCommand(async (CancellationToken token) =>
		{
			int i = ch - 1;
			if (!_pidObserved[i])
			{
				Log($"通道{ch} 当前未在自整定");
				return;
			}
			await Task.Run(() => _client.CancelAutotune(ch));
			token.ThrowIfCancellationRequested();
			_pidObserved[i] = false;
			_pidStatus[i].Text = "PID：自整定已取消";
			ResetChannelQualification(i);
			Log($"通道{ch} 已发送取消整定，AUTOPID=0 读回确认");
		});
	}

	private void SetDeviceStatus(string message, Color color)
	{
		_lblDev.Text = message;
		_lblDev.ForeColor = color;
	}

	private void ClearReady(string reason = "等待最新读数")
	{
		_ready.Text = "恒温采谱：" + reason;
		_ready.ForeColor = Color.DimGray;
	}

	private void ResetChannelQualification(int i)
	{
		_since[i] = null;
		_stable[i] = false;
		((i == 0) ? _lblStable1 : _lblStable2).Text = "等待稳定";
		ClearReady();
	}

	private void ResetQualification()
	{
		ResetChannelQualification(0);
		ResetChannelQualification(1);
	}

	private void ResetReadings()
	{
		_lastSampleTick = null;
		_lastCompletedSampleTick = null;
		ResetQualification();
		_difference.Text = "两路温差：—";
		Label lblPv = _lblPv1;
		string text = (_lblPv2.Text = "—");
		lblPv.Text = text;
		Label lblStable = _lblStable1;
		text = (_lblStable2.Text = "无有效读数");
		lblStable.Text = text;
		Label lblInfo = _lblInfo1;
		text = (_lblInfo2.Text = "—");
		lblInfo.Text = text;
		Label[] pidStatus = _pidStatus;
		for (int i = 0; i < pidStatus.Length; i++)
		{
			_electricalReadings[i].Text = NoElectricalReading;
			pidStatus[i].Text = (_sessionActive ? "PID：状态未知" : "PID：未连接");
		}
		ClearReady(_sessionActive ? "等待读数" : "未连接");
	}

	private void MarkUnavailable(string message)
	{
		bool flag = _communicationOk || _lblDev.Text != "通信中断 · 输出未知";
		_communicationOk = false;
		for (int i = 0; i < 2; i++)
		{
			SetOutput(i + 1, null);
			_deviceTargets[i].Text = "设备目标未确认";
		}
		ResetReadings();
		ClearReady("通信未确认");
		SetDeviceStatus("通信中断 · 输出未知", Color.Firebrick);
		if (flag)
		{
			_chart.Add(DateTime.Now, null, null);
			Log("通信中断，输出状态未知：" + message);
		}
		RefreshControls();
	}

	private void UpdateDeviceTarget(int i, double? actual)
	{
		if (_deviceTarget[i] != actual)
		{
			ResetChannelQualification(i);
		}
		_deviceTarget[i] = actual;
		if (actual != _confirmed[i])
		{
			_confirmed[i] = null;
		}
		string value = (_confirmed[i].HasValue ? "" : " · 待重新应用");
		_deviceTargets[i].Text = (actual.HasValue ? $"设备目标 {actual:0.#####} ℃{value}" : "设备目标未确认");
		if (i == 0)
		{
			_chart.Target1 = actual;
		}
		else
		{
			_chart.Target2 = actual;
		}
	}

	private async Task<Tec207dClient.StopResult?> CheckRunningProtectionAsync(int i, CancellationToken token, string? measurementFault = null)
	{
		int ch = i + 1;
		token.ThrowIfCancellationRequested();
		if (!_protectionFault[i])
		{
			try
			{
				await Task.Run(() =>
				{
					if (measurementFault != null)
					{
						throw new IOException(measurementFault);
					}
					_client.VerifySlope(ch, _appliedSlope[i], token);
					_client.VerifyCurrentLimit(ch, _currentLimits[i]);
					token.ThrowIfCancellationRequested();
					if (_client.GetMaxDutyPercent(ch) != (double)_dutyCaps[i])
					{
						throw new IOException($"最大输出百分比读回不符，预期 {_dutyCaps[i]}%");
					}
				});
				return null;
			}
			catch (Exception ex) when (!(ex is OperationCanceledException))
			{
				_protectionFault[i] = true;
				ResetChannelQualification(i);
				Log($"通道{ch} 保护校验失败（设定 {_dutyCaps[i]}%、{_currentLimits[i]:0.0} A）：{ex.Message}");
			}
		}
		Tec207dClient.StopResult stopResult = await Task.Run(() => _client.StopChannel(ch));
		_stopUnconfirmed[i] = !stopResult.ConfirmedOff;
		SetOutput(ch, stopResult.Output);
		Log(stopResult.Status + "。请在两路停机后重发保护配置。");
		return stopResult;
	}

	private void CheckCommunicationFreshness(long now)
	{
		// A successful round can take most of the timeout at 9600 baud.
		if (_communicationOk && _lastCompletedSampleTick is long completed && now - completed > FreshnessMs)
		{
			MarkUnavailable("读数已超过 3 秒");
		}
	}

	private async Task PollAsync()
	{
		if (!_sessionActive || _transition)
		{
			return;
		}
		CheckCommunicationFreshness(Environment.TickCount64);
		if (_commandCancellation != null || !_bus.Wait(0))
		{
			return;
		}
		using CancellationTokenSource cancellation = new CancellationTokenSource();
		_pollCancellation = cancellation;
		CancellationToken token = cancellation.Token;
		try
		{
			Tec207dClient.Snapshot s = await Task.Run(() => _client.PollSnapshot(token));
			token.ThrowIfCancellationRequested();
			for (int i = 0; i < 2; i++)
			{
				if (!_configurationReady || s.Output[i] != true)
				{
					continue;
				}
				double? num = ((i == 0) ? s.Temp1 : s.Temp2);
				double? num2 = ((i == 0) ? s.Res1 : s.Res2);
				object obj;
				if (num.HasValue)
				{
					double valueOrDefault2 = num.GetValueOrDefault();
					if (valueOrDefault2 >= 0.0 && valueOrDefault2 < 102.0)
					{
						if (num2.HasValue)
						{
							valueOrDefault2 = num2.GetValueOrDefault();
							if (valueOrDefault2 >= 90.0 && valueOrDefault2 <= 180.0)
							{
								obj = null;
								goto IL_024e;
							}
						}
						obj = "PT100 电阻无效或超出自检范围";
						goto IL_024e;
					}
				}
				obj = "温度无效或达到保护阈值";
				goto IL_024e;
				IL_024e:
				string measurementFault = (string)obj;
				Tec207dClient.StopResult stopResult = await CheckRunningProtectionAsync(i, token, measurementFault);
				if (stopResult != null)
				{
					s.Output[i] = stopResult.Output;
				}
				else if (_stopUnconfirmed[i] || !_confirmed[i].HasValue || _confirmed[i] != s.Targets[i])
				{
					int ch = i + 1;
					token.ThrowIfCancellationRequested();
					Tec207dClient.StopResult stopResult2 = await Task.Run(() => _client.StopChannel(ch));
					_stopUnconfirmed[i] = !stopResult2.ConfirmedOff;
					s.Output[i] = stopResult2.Output;
					Log($"通道{ch} 停机待重试或设备目标未经确认。{stopResult2.Status}");
				}
			}
			token.ThrowIfCancellationRequested();
			long completedAt = Environment.TickCount64;
			if (completedAt - s.StartedAt > FreshnessMs)
			{
				throw new IOException("采样耗时超过 3 秒，等待新读数");
			}
			CheckCommunicationFreshness(completedAt);
			if (!_lastSampleTick.HasValue || s.StartedAt - _lastSampleTick.Value > FreshnessMs)
			{
				if (_lastSampleTick.HasValue)
				{
					_chart.Add(s.Timestamp, null, null);
				}
				ResetQualification();
			}
			_lastSampleTick = s.StartedAt;
			_lastCompletedSampleTick = completedAt;
			if (!_communicationOk)
			{
				Log("设备通信已确认");
			}
			_communicationOk = true;
			PresentSnapshot(s);
			RefreshControls();
			for (int i = 0; i < 2; i++)
			{
				if (s.PidModes[i] == 1)
				{
					_pidObserved[i] = true;
				}
				if (s.PidModes[i] != 0 || !_pidObserved[i])
				{
					continue;
				}
				int ch2 = i + 1;
				try
				{
					string value = await Task.Run(() => _client.ReadPidParameters(ch2, token));
					token.ThrowIfCancellationRequested();
					Log($"通道{ch2} 已退出自整定。{value}");
					_pidObserved[i] = false;
				}
				catch (OperationCanceledException)
				{
					throw;
				}
				catch (Exception ex2)
				{
					Log($"通道{ch2} PID 参数读回失败：{ex2.Message}");
				}
			}
			RefreshControls();
		}
		catch (OperationCanceledException) when (token.IsCancellationRequested)
		{
		}
		catch (Exception ex4)
		{
			if (!token.IsCancellationRequested)
			{
				MarkUnavailable(ex4.Message);
			}
		}
		finally
		{
			_pollCancellation = null;
			_bus.Release();
		}
	}

	private void PresentSnapshot(Tec207dClient.Snapshot s)
	{
		MainForm mainForm = this;
		string message;
		if (_configurationReady)
		{
			message = ((s.ErrorBits == 0) ? "设备在线" : $"设备在线 · 状态码 {s.ErrorBits}");
		}
		else
		{
			message = "配置未完成 · 仅监视/停机";
		}
		mainForm.SetDeviceStatus(message, (_configurationReady && s.ErrorBits == 0) ? Color.DarkGreen : Color.DarkOrange);
		_chart.Add(s.Timestamp, s.Temp1, s.Temp2);
		Label label;
		string text;
		for (int i = 0; i < 2; label.Text = text, i++)
		{
			UpdateDeviceTarget(i, s.Targets[i]);
			SetOutput(i + 1, s.Output[i]);
			if (s.Output[i] == false)
			{
				_stopUnconfirmed[i] = false;
			}
			label = _pidStatus[i];
			long? num = s.PidModes[i];
			if (num.HasValue)
			{
				long valueOrDefault = num.GetValueOrDefault();
				long num2 = valueOrDefault;
				if ((ulong)num2 <= 2uL)
				{
					switch ((int)num2)
					{
					case 1:
						text = "PID：设备正在自整定";
						continue;
					case 0:
						text = "PID：自整定未运行";
						continue;
					case 2:
						text = "PID：设备模式 2";
						continue;
					}
				}
			}
			text = "PID：状态未知";
		}
		ShowChannel(0, s.Temp1, s.Res1, s.Duty1, _lblPv1, _lblInfo1, _lblStable1, s);
		ShowChannel(1, s.Temp2, s.Res2, s.Duty2, _lblPv2, _lblInfo2, _lblStable2, s);
		decimal? num3 = ((s.Temp1.HasValue && s.Temp2.HasValue) ? new decimal?(Math.Abs((decimal)s.Temp1.Value - (decimal)s.Temp2.Value)) : ((decimal?)null));
		string text2 = DifferenceResult(num3);
		_difference.Text = (num3.HasValue ? $"温差 {num3:0.000} ℃ · {text2}" : "两路温差：—");
		string text3 = SpectrumWaitReason(s, text2);
		if (text3 == null)
		{
			_ready.Text = "✓ 恒温采谱就绪";
			_ready.ForeColor = Color.DarkGreen;
		}
		else
		{
			ClearReady(text3);
		}
		TryWriteCsv(s, num3, text2, text3);
	}

	private void ShowChannel(int i, double? temperature, double? ohms, double? duty, Label reading, Label info, Label status, Tec207dClient.Snapshot s)
	{
		int num = i + 1;
		reading.Text = (temperature.HasValue ? $"{temperature:0.000} °C" : "无有效温度");
		string volts = s.OutputVolts[i]?.ToString("0.000") ?? "—";
		string amps = s.OutputAmps[i]?.ToString("0.000") ?? "—";
		string percent = duty?.ToString("0.000") ?? "—";
		_electricalReadings[i].Text = $"实测输出电压 {volts} V    电流 {amps} A    输出比例 {percent} %";
		bool flag = ohms.HasValue && (ohms < 90.0 || ohms > 180.0);
		string text = ControllerAlarms.BlockingReason(s.ErrorBits, num);
		string text2 = (ControllerAlarms.IsLimited(s.ErrorBits, num) ? " · 本路限流" : "");
		info.Text = "R=" + (ohms?.ToString("0.0") ?? "—") + " Ω" + text2;
		Label label = info;
		Color foreColor;
		if (flag || text != null)
		{
			foreColor = Color.Firebrick;
		}
		else
		{
			foreColor = ((text2.Length > 0) ? Color.DarkOrange : Color.Gray);
		}
		label.ForeColor = foreColor;
		if (flag && (DateTime.Now - _lastResWarn[i]).TotalSeconds > 30.0)
		{
			_lastResWarn[i] = DateTime.Now;
			Log($"通道{num} 电阻 {ohms:0.0} Ω 超出 PT100 自检范围，请核对探头及接线");
		}
		double? num2 = s.Targets[i];
		if (!_protectionFault[i] && !_stopUnconfirmed[i] && text == null && !flag && ohms.HasValue && s.PidModes[i] == 0 && num2.HasValue)
		{
			double valueOrDefault = num2.GetValueOrDefault();
			if (valueOrDefault >= 0.0 && valueOrDefault <= 100.0 && temperature.HasValue && Math.Abs((decimal)temperature.Value - (decimal)num2.Value) <= _numStableBand.Value)
			{
				ref long? reference = ref _since[i];
				long valueOrDefault2 = reference.GetValueOrDefault();
				if (!reference.HasValue)
				{
					valueOrDefault2 = s.StartedAt;
					reference = valueOrDefault2;
				}
				goto IL_02d4;
			}
		}
		_since[i] = null;
		goto IL_02d4;
		IL_02d4:
		long? num3 = _since[i];
		int num4;
		if (num3.HasValue)
		{
			long valueOrDefault3 = num3.GetValueOrDefault();
			num4 = ((s.StartedAt - valueOrDefault3 >= (long)_numStableSec.Value * 1000) ? 1 : 0);
		}
		else
		{
			num4 = 0;
		}
		bool flag2 = (byte)num4 != 0;
		string text3 = text;
		if (text3 == null)
		{
			if (s.PidModes[i] != 1)
			{
				if (s.PidModes[i] == 0)
				{
					if (temperature.HasValue)
					{
						if (!(!ohms.HasValue | flag))
						{
							if (num2.HasValue)
							{
								double valueOrDefault = num2.GetValueOrDefault();
								if (valueOrDefault >= 0.0 && valueOrDefault <= 100.0)
								{
									text3 = (flag2 ? "✓ 温度已稳定" : "等待温度稳定");
									goto IL_03f0;
								}
							}
							text3 = "目标未确认";
						}
						else
						{
							text3 = "检查探头电阻";
						}
					}
					else
					{
						text3 = "无有效温度";
					}
				}
				else
				{
					text3 = "PID 状态未确认";
				}
			}
			else
			{
				text3 = "整定中";
			}
		}
		goto IL_03f0;
		IL_03f0:
		string text4 = text3;
		if (_protectionFault[i])
		{
			text4 = "保护校验失败 · 停机后重发保护配置";
		}
		if (_stopUnconfirmed[i])
		{
			text4 = "停机未确认 · 请核实加热电源";
		}
		status.Text = text4;
		Label label2 = status;
		Color foreColor2;
		if (text != null || _stopUnconfirmed[i] || _protectionFault[i])
		{
			foreColor2 = Color.Firebrick;
		}
		else
		{
			foreColor2 = (flag2 ? Color.Green : Color.DarkOrange);
		}
		label2.ForeColor = foreColor2;
		flag2 = flag2 && !_protectionFault[i];
		if (flag2 && !_stable[i] && !_stopUnconfirmed[i] && _chkBeep.Checked)
		{
			SystemSounds.Asterisk.Play();
		}
		_stable[i] = flag2;
	}

	private string DifferenceResult(decimal? difference)
	{
		if (!difference.HasValue)
		{
			return "无有效双路读数";
		}
		if (!_deviceTarget[0].HasValue || _deviceTarget[0] != _deviceTarget[1])
		{
			return "非同温比较";
		}
		if (!_stable[0] || !_stable[1])
		{
			return "等待双路稳定";
		}
		if (!(difference.Value < 0.20m))
		{
			return "温差未达标";
		}
		return "温差达标";
	}

	private string? SpectrumWaitReason(Tec207dClient.Snapshot s, string differenceResult)
	{
		if (_protectionFault.Any((bool x) => x))
		{
			return "保护状态待重新确认";
		}
		if (!_configurationReady || _stopUnconfirmed.Any((bool x) => x))
		{
			return "设备状态待确认";
		}
		if (s.Output.Any((bool? v) => !v.HasValue))
		{
			return "输出状态未知";
		}
		if (s.Output.Any((bool? v) => v != true))
		{
			return "等待双路输出开启";
		}
		for (int num = 0; num < 2; num++)
		{
			if (!_confirmed[num].HasValue || _confirmed[num] != s.Targets[num] || _confirmed[num] != (double)TargetBox(num + 1).Value || (double)_slopes[num].Value != _appliedSlope[num])
			{
				return "请核对并应用设定";
			}
		}
		if (!(differenceResult == "温差达标"))
		{
			return differenceResult;
		}
		return null;
	}

	private void StartCsv(string directory)
	{
		try
		{
			string text = Path.Combine(directory, $"温度记录_{DateTime.Now:yyyyMMdd_HHmmss_fff}.csv");
			FileStream stream = new FileStream(text, FileMode.CreateNew, FileAccess.Write, FileShare.Read);
			_csv = new StreamWriter(stream, new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
			_csv.AutoFlush = true;
			_csv.WriteLine(CsvColumns);
			_csvPath = text;
			_recordState.Text = "记录中 · 等待首条数据";
			_recordState.ForeColor = Color.DarkGreen;
			_retryCsv.Visible = false;
			Log("温度记录：" + text);
		}
		catch (Exception ex)
		{
			RecordFailure(ex);
		}
	}

	private void ChooseRecordingFolder()
	{
		if (!_sessionActive || _transition || _csv != null)
		{
			return;
		}
		using FolderBrowserDialog folderBrowserDialog = new FolderBrowserDialog
		{
			Description = "选择新温度记录的保存目录"
		};
		if (folderBrowserDialog.ShowDialog(this) == DialogResult.OK && _sessionActive && !_transition && _csv == null)
		{
			StartCsv(folderBrowserDialog.SelectedPath);
		}
	}

	private void TryWriteCsv(Tec207dClient.Snapshot s, decimal? difference, string result, string? waitReason)
	{
		if (_csv == null)
		{
			return;
		}
		try
		{
			string value = FormattableString.Invariant(FormattableStringFactory.Create("{0:yyyy-MM-dd HH:mm:ss.fff},{1:0.000},{2:0.000},{3:0.#####},{4:0.#####},{5},{6},{7:0.000},{8},{9},{10},{11},{12},{13:0.000},{14:0.000},{15:0.000},{16:0.000},{17:0.000},{18:0.000}", s.Timestamp, s.Temp1, s.Temp2, s.Targets[0], s.Targets[1], s.PidModes[0], s.PidModes[1], difference, result, Enabled(s.Output[0]), Enabled(s.Output[1]), s.ErrorBits, waitReason ?? "就绪", s.OutputVolts[0], s.OutputVolts[1], s.OutputAmps[0], s.OutputAmps[1], s.Duty1, s.Duty2));
			_csv.WriteLine(value);
			_lastSave = DateTime.Now;
			_recordState.Text = $"记录中 · 最后保存 {_lastSave:HH:mm:ss}";
		}
		catch (Exception ex)
		{
			RecordFailure(ex);
		}
		static int? Enabled(bool? v)
		{
			if (!v.HasValue)
			{
				return null;
			}
			return v.Value ? 1 : 0;
		}
	}

	private void RecordFailure(Exception ex)
	{
		StreamWriter csv = _csv;
		_csv = null;
		try
		{
			csv?.Dispose();
		}
		catch (Exception ex2)
		{
			Log("关闭记录文件：" + ex2.Message);
		}
		string text = (_lastSave.HasValue ? $"最后保存 {_lastSave:HH:mm:ss}" : "尚无已保存的数据");
		_recordState.Text = "记录中断 · " + text;
		_recordState.ForeColor = Color.Firebrick;
		_retryCsv.Visible = _sessionActive;
		Log($"CSV 记录中断：{ex.Message}。{text}。可选择目录继续写新文件。");
	}

	private void CloseCsv()
	{
		try
		{
			_csv?.Dispose();
			if (_csv != null)
			{
				_recordState.Text = (_lastSave.HasValue ? $"记录结束 · 最后保存 {_lastSave:HH:mm:ss}" : "记录结束 · 无采样");
			}
		}
		catch (Exception ex)
		{
			RecordFailure(ex);
		}
		finally
		{
			_csv = null;
			_retryCsv.Visible = false;
		}
	}
}
