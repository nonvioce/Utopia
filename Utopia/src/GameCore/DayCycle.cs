using System;

namespace GameCore
{
	/// <summary>某一时刻的太阳/月亮状态(技术设计 12 §8)。</summary>
	public readonly struct SunState
	{
		/// <summary>高度角(度,负 = 地平线下)。</summary>
		public readonly float Altitude;
		/// <summary>方位角(度,0 = 东、90 = 南、180 = 西、270 = 北)。</summary>
		public readonly float Azimuth;
		/// <summary>光色 R。</summary>
		public readonly float R;
		/// <summary>光色 G。</summary>
		public readonly float G;
		/// <summary>光色 B。</summary>
		public readonly float B;
		/// <summary>强度(0..1)。</summary>
		public readonly float Energy;
		/// <summary>true = 月亮(太阳已落到地平线下)。</summary>
		public readonly bool IsMoon;

		public SunState(float altitude, float azimuth, float r, float g, float b, float energy, bool isMoon)
		{
			Altitude = altitude;
			Azimuth = azimuth;
			R = r;
			G = g;
			B = b;
			Energy = energy;
			IsMoon = isMoon;
		}
	}

	/// <summary>
	/// 昼夜曲线(技术设计 12 §8):tick → 太阳高度角/方位角/颜色/强度。
	/// 纯函数,单测见 tests/Game.Tests/DayCycleTests.cs。
	/// </summary>
	public static class DayCycle
	{
		/// <summary>1 游戏日 = 9000 tick(与 SimClock.TicksPerDay 一致)。</summary>
		public const int TicksPerDay = 9000;

		/// <summary>日落 tick(与 SimClock 的 Day→Dusk 边界一致):太阳在 [0, DuskTick) 位于地平线上。</summary>
		public const int DuskTick = 5250;

		/// <summary>地平线附近的淡入淡出宽度(度):避免日/月切换时能量与色相硬跳。</summary>
		const float HorizonFadeDeg = 8f;

		// 色板:黎明 / 正午 / 黄昏 / 月光。
		const float DawnR = 1.00f, DawnG = 0.70f, DawnB = 0.48f;
		const float NoonR = 1.00f, NoonG = 0.96f, NoonB = 0.86f;
		const float DuskR = 1.00f, DuskG = 0.54f, DuskB = 0.30f;
		const float MoonR = 0.43f, MoonG = 0.52f, MoonB = 0.72f;

		/// <summary>
		/// <paramref name="tickOfDay"/> 取模到 [0, ticksPerDay)。
		/// 白天占 [0, DuskTick),太阳按半正弦升起落下;其余时间为月亮。
		/// 地平线 ±<see cref="HorizonFadeDeg"/> 度内能量渐隐,日/月切换不跳变。
		/// </summary>
		public static SunState At(int tickOfDay, int ticksPerDay, float maxAltitudeDeg)
		{
			if (ticksPerDay <= 0) ticksPerDay = TicksPerDay;
			int wrapped = ((tickOfDay % ticksPerDay) + ticksPerDay) % ticksPerDay;
			float t = (float)wrapped / ticksPerDay;
			float dayFrac = Math.Clamp((float)DuskTick / TicksPerDay, 0.01f, 0.99f);

			bool isMoon = t >= dayFrac;
			float altitude;
			float azimuth;
			float r, g, b;
			float energy;

			if (!isMoon)
			{
				float x = t / dayFrac;                       // 0..1 白天
				altitude = MathF.Sin(MathF.PI * x) * maxAltitudeDeg;
				azimuth = 180f * x;
				float k = maxAltitudeDeg <= 0f ? 0f : Math.Clamp(altitude / maxAltitudeDeg, 0f, 1f);
				if (x <= 0.5f)
				{
					r = DawnR + (NoonR - DawnR) * k;
					g = DawnG + (NoonG - DawnG) * k;
					b = DawnB + (NoonB - DawnB) * k;
				}
				else
				{
					r = DuskR + (NoonR - DuskR) * k;
					g = DuskG + (NoonG - DuskG) * k;
					b = DuskB + (NoonB - DuskB) * k;
				}
				energy = 0.08f + 0.92f * k;
			}
			else
			{
				float x = (t - dayFrac) / (1f - dayFrac);    // 0..1 夜间
				altitude = -MathF.Sin(MathF.PI * x) * maxAltitudeDeg;
				azimuth = 180f + 180f * x;
				r = MoonR;
				g = MoonG;
				b = MoonB;
				energy = 0.32f;
			}

			energy *= Math.Clamp(MathF.Abs(altitude) / HorizonFadeDeg, 0f, 1f);
			return new SunState(altitude, azimuth, r, g, b, energy, isMoon);
		}
	}
}
