using System;
using System.Text.Json.Nodes;
using GameCore;
using SimCore.Infra;

namespace Utopia.Bridge
{
	/// <summary>日月状态桥(技术设计 12 §8):GDScript 每帧取一次。</summary>
	public partial class SimHost
	{
		/// <summary>太阳最大高度角(度)。俯视 2D 不需要真实纬度,取一个观感好的固定值。</summary>
		public const float SunMaxAltitudeDeg = 70f;

		/// <summary>
		/// 传**绝对 tick**,当日 tick 与日长由 <see cref="SimClock"/> 决定,
		/// 避免表现层再复制一份 9000/36000。
		/// </summary>
		public string get_sun_state_json(long tick)
		{
			ulong abs = tick <= 0 ? 0UL : (ulong)tick;
			int tickOfDay = Calendar.TickOfDay(abs);
			SunState s = DayCycle.At(tickOfDay, SimClock.TicksPerDay, SunMaxAltitudeDeg);
			var o = new JsonObject
			{
				["altitude"] = s.Altitude,
				["azimuth"] = s.Azimuth,
				["r"] = s.R,
				["g"] = s.G,
				["b"] = s.B,
				["energy"] = s.Energy,
				["is_moon"] = s.IsMoon,
			};
			return o.ToJsonString();
		}
	}
}
