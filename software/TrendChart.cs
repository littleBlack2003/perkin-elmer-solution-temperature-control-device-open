using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace TecTemperatureApp;

public sealed class TrendChart : Panel
{
	private readonly List<(DateTime t, double? v1, double? v2)> _points = new List<(DateTime, double?, double?)>();

	private readonly Timer _trim = new Timer();

	public TimeSpan Window { get; set; } = TimeSpan.FromMinutes(10.0);

	public double? Target1 { get; set; }

	public double? Target2 { get; set; }

	public TrendChart()
	{
		DoubleBuffered = true;
		ResizeRedraw = true;
		_trim.Interval = 1000;
		_trim.Tick += (object? _, EventArgs _) =>
		{
			Trim();
			Invalidate();
		};
		_trim.Start();
	}

	public void Add(DateTime t, double? v1, double? v2)
	{
		_points.Add((t, v1, v2));
		Trim();
		Invalidate();
	}

	public void Clear()
	{
		_points.Clear();
		Invalidate();
	}

	protected override void Dispose(bool disposing)
	{
		if (disposing)
		{
			_trim.Dispose();
		}
		base.Dispose(disposing);
	}

	private void Trim()
	{
		DateTime cutoff = DateTime.Now - Window;
		_points.RemoveAll(((DateTime t, double? v1, double? v2) p) => p.t < cutoff);
	}

	protected override void OnPaint(PaintEventArgs e)
	{
		base.OnPaint(e);
		Graphics graphics = e.Graphics;
		graphics.Clear(Color.White);
		int num = 46;
		int num2 = 10;
		int num3 = 10;
		int num4 = 20;
		int num5 = Math.Max(10, Width - num - num2);
		int num6 = Math.Max(10, Height - num3 - num4);
		double num7 = 0.0;
		double num8 = 110.0;
		double? target = Target1;
		if (target.HasValue)
		{
			double valueOrDefault = target.GetValueOrDefault();
			num7 = Math.Min(num7, valueOrDefault - 10.0);
			num8 = Math.Max(num8, valueOrDefault + 10.0);
		}
		target = Target2;
		if (target.HasValue)
		{
			double valueOrDefault2 = target.GetValueOrDefault();
			num7 = Math.Min(num7, valueOrDefault2 - 10.0);
			num8 = Math.Max(num8, valueOrDefault2 + 10.0);
		}
		using Pen pen = new Pen(Color.FromArgb(225, 225, 225));
		using Font font = new Font("Consolas", 8f);
		using SolidBrush brush = new SolidBrush(Color.Gray);
		for (int i = 0; i <= 5; i++)
		{
			int num9 = num3 + num6 * i / 5;
			graphics.DrawLine(pen, num, num9, num + num5, num9);
			graphics.DrawString((num8 - (num8 - num7) * (double)i / 5.0).ToString("0"), font, brush, 4f, num9 - 6);
		}
		DrawTarget(graphics, num, num3, num5, num6, num7, num8, Target1, Color.OrangeRed);
		DrawTarget(graphics, num, num3, num5, num6, num7, num8, Target2, Color.RoyalBlue);
		DrawSeries(graphics, num, num3, num5, num6, num7, num8, ((DateTime t, double? v1, double? v2) p) => p.v1, Color.OrangeRed);
		DrawSeries(graphics, num, num3, num5, num6, num7, num8, ((DateTime t, double? v1, double? v2) p) => p.v2, Color.RoyalBlue);
		DateTime now = DateTime.Now;
		for (int num10 = 0; num10 <= 4; num10++)
		{
			DateTime dateTime = now - TimeSpan.FromTicks(Window.Ticks * (4 - num10) / 4);
			int num11 = num + num5 * num10 / 4;
			graphics.DrawString(dateTime.ToString("HH:mm:ss"), font, brush, num11 - 24, num3 + num6 + 4);
		}
	}

	private void DrawTarget(Graphics g, float padL, float padT, float plotW, float plotH, double yMin, double yMax, double? target, Color color)
	{
		if (!target.HasValue)
		{
			return;
		}
		double valueOrDefault = target.GetValueOrDefault();
		if (valueOrDefault < yMin || valueOrDefault > yMax)
		{
			return;
		}
		float num = padT + (float)((yMax - valueOrDefault) / (yMax - yMin) * (double)plotH);
		using Pen pen = new Pen(color)
		{
			DashStyle = DashStyle.Dash
		};
		g.DrawLine(pen, padL, num, padL + plotW, num);
	}

	private void DrawSeries(Graphics g, float padL, float padT, float plotW, float plotH, double yMin, double yMax, Func<(DateTime t, double? v1, double? v2), double?> get, Color color)
	{
		PointF? pointF = null;
		using Pen pen = new Pen(color, 1.6f);
		foreach (var point in _points)
		{
			double? num = get(point);
			if (num.HasValue)
			{
				double valueOrDefault = num.GetValueOrDefault();
				double num2 = (double)padL + (double)plotW * (1.0 - (DateTime.Now - point.t).TotalMilliseconds / Window.TotalMilliseconds);
				float y = padT + (float)((yMax - valueOrDefault) / (yMax - yMin) * (double)plotH);
				PointF pointF2 = new PointF((float)num2, y);
				if (pointF.HasValue)
				{
					PointF valueOrDefault2 = pointF.GetValueOrDefault();
					g.DrawLine(pen, valueOrDefault2, pointF2);
				}
				pointF = pointF2;
			}
			else
			{
				pointF = null;
			}
		}
	}
}
