using System;

namespace GameCore
{
	/// <summary>朝向四方向(表现层精灵行/翻转)。</summary>
	public enum Facing4
	{
		Down = 0,
		Up = 1,
		Left = 2,
		Right = 3,
	}

	/// <summary>精灵朝向映射结果:四方向 + 是否水平翻转(素材只画一侧,另一侧镜像)。</summary>
	public readonly struct FacingView
	{
		public readonly Facing4 Facing;
		public readonly bool FlipH;

		public FacingView(Facing4 facing, bool flipH)
		{
			Facing = facing;
			FlipH = flipH;
		}
	}

	/// <summary>
	/// 表现层纯数学(07 §7.2 帧率解耦 / 输入映射 / 插值)。
	/// 与 Godot 类型解耦,单测覆盖见 tests/Game.Tests。
	/// </summary>
	public static class PresentationMath
	{
		/// <summary>格边长(世界像素;素材 16px)。</summary>
		public const int CellSize = 16;

		/// <summary>
		/// 累积器消费:渲染帧 delta → 本帧应跑的模拟 tick 数(30Hz)。
		/// 掉帧时最多补 <paramref name="maxCatchUp"/> 个 tick;仍超限则直接跳变并清空累积
		/// (07 §7.2:防指令风暴)。<paramref name="overflow"/> 为 true 时调用方应清空命令队列。
		/// </summary>
		public static int ConsumeSimTicks(ref float accumulator, float frameDelta, float step,
			int maxCatchUp, out bool overflow)
		{
			overflow = false;
			if (step <= 0f) return 0;
			if (frameDelta < 0f) frameDelta = 0f;

			accumulator += frameDelta;
			int ticks = 0;
			while (accumulator >= step && ticks < maxCatchUp)
			{
				accumulator -= step;
				ticks++;
			}
			if (accumulator >= step)
			{
				// 追赶超限:放弃剩余时间片(渲染跳变),清空命令防止越积越多。
				accumulator = 0f;
				overflow = true;
			}
			return ticks;
		}

		/// <summary>渲染插值系数(0..1):本帧已消费的 tick 进度。</summary>
		public static float InterpolationAlpha(float accumulator, float step)
		{
			if (step <= 0f) return 1f;
			float a = accumulator / step;
			return a < 0f ? 0f : (a > 1f ? 1f : a);
		}

		/// <summary>格坐标 → 世界像素(格左上角)。</summary>
		public static float CellToPixel(int cell) => cell * (float)CellSize;

		/// <summary>格中心世界像素。</summary>
		public static float CellCenterPixel(int cell) => cell * (float)CellSize + CellSize * 0.5f;

		/// <summary>世界像素 → 格坐标(向下取整,支持负坐标)。</summary>
		public static int PixelToCell(float pixel) => (int)Math.Floor(pixel / CellSize);

		/// <summary>二维方向 → 8 方向枚举(0=N,1=NE,2=E,3=SE,4=S,5=SW,6=W,7=NW);零向量返回 -1。</summary>
		public static int Dir8FromVector(int dx, int dy)
		{
			int sx = Math.Sign(dx);
			int sy = Math.Sign(dy);
			if (sx == 0 && sy == 0) return -1;
			return (sx, sy) switch
			{
				(0, -1) => 0, // N
				(1, -1) => 1,  // NE
				(1, 0) => 2,   // E
				(1, 1) => 3,   // SE
				(0, 1) => 4,   // S
				(-1, 1) => 5,  // SW
				(-1, 0) => 6,  // W
				(-1, -1) => 7, // NW
				_ => -1,
			};
		}

		/// <summary>8 方向 → 精灵四方向(素材为 4 方向,对角并入主轴)。</summary>
		public static FacingView FacingFromDir8(int dir8)
		{
			return dir8 switch
			{
				0 => new FacingView(Facing4.Up, false),
				1 => new FacingView(Facing4.Up, false),
				2 => new FacingView(Facing4.Right, false),
				3 => new FacingView(Facing4.Down, false),
				4 => new FacingView(Facing4.Down, false),
				5 => new FacingView(Facing4.Left, false),
				6 => new FacingView(Facing4.Left, false),
				7 => new FacingView(Facing4.Up, false),
				_ => new FacingView(Facing4.Down, false),
			};
		}

		/// <summary>四方向行组(角色素材行约定:0=下,1=上,2=侧;侧向的另一侧由 FlipH 镜像)。</summary>
		public static int FacingRowGroup(Facing4 facing)
		{
			return facing switch
			{
				Facing4.Down => 0,
				Facing4.Up => 1,
				Facing4.Left => 2,
				Facing4.Right => 2,
				_ => 0,
			};
		}

		/// <summary>侧向镜像:素材朝右,朝左翻转。</summary>
		public static bool FacingFlipH(Facing4 facing) => facing == Facing4.Left;

		/// <summary>线性插值。</summary>
		public static float Lerp(float a, float b, float t)
		{
			if (t <= 0f) return a;
			if (t >= 1f) return b;
			return a + (b - a) * t;
		}

		/// <summary>实体渲染位置:格坐标中心 + 插值(07 §7.2 pos(t)=lerp(prev,curr,α))。</summary>
		public static (float X, float Y) InterpolateEntity(int prevX, int prevY, int currX, int currY, float alpha)
		{
			return (
				Lerp(CellCenterPixel(prevX), CellCenterPixel(currX), alpha),
				Lerp(CellCenterPixel(prevY), CellCenterPixel(currY), alpha));
		}

		/// <summary>格哈希(装饰/瓦片变体选择;纯函数,不影响模拟确定性)。</summary>
		public static uint CellHash(int x, int y)
		{
			unchecked
			{
				uint h = (uint)x * 0x9E3779B1u ^ (uint)y * 0x85EBCA77u;
				h ^= h >> 15;
				h *= 0x2C1B3C6Du;
				h ^= h >> 12;
				return h;
			}
		}
	}
}
