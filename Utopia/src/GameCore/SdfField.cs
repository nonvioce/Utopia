using System;

namespace GameCore.World
{
	/// <summary>
	/// 地形距离场(SDF)纯函数(技术设计 07 §7.5 / 08 §8.1 SdfCompute)。
	///
	/// <para><b>M0 实现</b>:区块 32×32 格,地形分两类(草 / 石;采集物格按其下层草地参与融合)。
	/// 距离变换采用精确欧氏距离(1D 下包络 EDT,整数平方距离),比 8SSEDT 近似更准,
	/// 同输入逐位确定;对照暴力距离场的单测见 tests/Game.Tests/SdfFieldTests。</para>
	///
	/// <para><b>纹理编码</b>(64×64 RGBA8,2 texel/格):
	/// R = 有符号距离(128 + 世界像素,草侧为正/石侧为负,0..255 饱和)——
	/// shader 以 smoothstep(-blend, +blend, R-128) 做窄带融合;
	/// G = 本格类型(1 草 / 2 石);B = 到另一类型的距离(世界像素,0..255);
	/// A = 255(预留)。</para>
	/// </summary>
	public static class SdfField
	{
		/// <summary>区块边长(格,与 ChunkPos.Size 对齐)。</summary>
		public const int ChunkCells = 32;

		/// <summary>地形类型:草(自然地形兜底)。</summary>
		public const byte Grass = 1;

		/// <summary>地形类型:石头(阻挡地形)。</summary>
		public const byte Stone = 2;

		/// <summary>每格纹理采样数(2 → 64×64;窄带过渡约 1 格宽)。</summary>
		public const int TexelsPerCell = 2;

		/// <summary>SDF 纹理边长(texel)。</summary>
		public const int TextureSize = ChunkCells * TexelsPerCell;

		/// <summary>每 texel 对应的世界像素(16px 格 / 2 texel)。</summary>
		public const int TexelWorldPx = 8;

		private const double Inf = 1e9;

		/// <summary>
		/// 精确平方欧氏距离变换(单位:格或 texel,取决于输入尺寸)。
		/// <paramref name="mask"/> 中等于 <paramref name="targetType"/> 的格距离为 0。
		/// </summary>
		public static void ComputeDistanceSquared(ReadOnlySpan<byte> mask, int size, byte targetType, Span<int> distSq)
		{
			if (mask.Length < size * size) throw new ArgumentException("mask 尺寸不足", nameof(mask));
			if (distSq.Length < size * size) throw new ArgumentException("输出尺寸不足", nameof(distSq));

			int n = size;
			var f = new double[n];
			var d = new double[n];
			var v = new int[n];
			var z = new double[n + 1];
			var temp = new double[n * n];

			// 行变换:每行到本行最近目标格的列距离²。
			for (int y = 0; y < n; y++)
			{
				for (int x = 0; x < n; x++)
					f[x] = mask[y * n + x] == targetType ? 0.0 : Inf;
				Edt1D(f, n, d, v, z);
				for (int x = 0; x < n; x++) temp[y * n + x] = d[x];
			}

			// 列变换:叠加行距离,得到精确平方欧氏距离。
			for (int x = 0; x < n; x++)
			{
				for (int y = 0; y < n; y++) f[y] = temp[y * n + x];
				Edt1D(f, n, d, v, z);
				for (int y = 0; y < n; y++)
				{
					double val = d[y];
					// 量程保护:最远 32²+32²≈2048;四舍五入到整数(确定性)。
					distSq[y * n + x] = (int)Math.Round(val);
				}
			}
		}

		/// <summary>一维平方距离变换(Felzenszwalb 下包络;O(n))。</summary>
		private static void Edt1D(double[] f, int n, double[] d, int[] v, double[] z)
		{
			int k = 0;
			v[0] = 0;
			z[0] = -Inf;
			z[1] = Inf;
			for (int q = 1; q < n; q++)
			{
				double s = ((f[q] + (double)q * q) - (f[v[k]] + (double)v[k] * v[k]))
						   / (2.0 * q - 2.0 * v[k]);
				while (s <= z[k])
				{
					k--;
					s = ((f[q] + (double)q * q) - (f[v[k]] + (double)v[k] * v[k]))
						/ (2.0 * q - 2.0 * v[k]);
				}
				k++;
				v[k] = q;
				z[k] = s;
				z[k + 1] = Inf;
			}

			k = 0;
			for (int q = 0; q < n; q++)
			{
				while (z[k + 1] < q) k++;
				double dq = q - v[k];
				d[q] = dq * dq + f[v[k]];
			}
		}

		/// <summary>
		/// 32×32 掩码 → 最近两类地形与距离(格单位,量化 u8;07 §7.5 的 top-2 输出)。
		/// 距离为精确欧氏距离四舍五入,>255 饱和。
		/// </summary>
		public static void ComputeTop2(ReadOnlySpan<byte> mask, Span<byte> type1, Span<byte> dist1,
			Span<byte> type2, Span<byte> dist2)
		{
			int cells = ChunkCells * ChunkCells;
			if (mask.Length < cells) throw new ArgumentException("mask 必须为 32×32", nameof(mask));
			if (type1.Length < cells || dist1.Length < cells || type2.Length < cells || dist2.Length < cells)
				throw new ArgumentException("输出缓冲不足");

			Span<int> grassSq = stackalloc int[cells];
			Span<int> stoneSq = stackalloc int[cells];
			ComputeDistanceSquared(mask, ChunkCells, Grass, grassSq);
			ComputeDistanceSquared(mask, ChunkCells, Stone, stoneSq);

			for (int i = 0; i < cells; i++)
			{
				bool isGrass = mask[i] != Stone;
				int near = isGrass ? grassSq[i] : stoneSq[i];
				int far = isGrass ? stoneSq[i] : grassSq[i];
				type1[i] = isGrass ? Grass : Stone;
				type2[i] = isGrass ? Stone : Grass;
				dist1[i] = QuantizeDistance(near);
				dist2[i] = QuantizeDistance(far);
			}
		}

		private static byte QuantizeDistance(int sq)
		{
			double d = Math.Sqrt(sq);
			if (d >= 255.0) return 255;
			return (byte)Math.Round(d);
		}

		/// <summary>
		/// 32×32 掩码 → 64×64 RGBA8 有符号距离纹理(见类注释的通道约定)。
		/// 纯整数/浮点确定运算,可在工作线程执行(不触 Godot API)。
		/// </summary>
		public static void ComputeChannelTexture(ReadOnlySpan<byte> mask32, Span<byte> rgba)
		{
			const int cells = ChunkCells;
			const int ts = TextureSize;
			const int texels = ts * ts;
			if (mask32.Length < cells * cells) throw new ArgumentException("mask 必须为 32×32", nameof(mask32));
			if (rgba.Length < texels * 4) throw new ArgumentException("RGBA 缓冲不足");

			// 2× 最近邻上采样(格 → texel),避免先模糊地形边界。
			var mask = new byte[texels];
			for (int y = 0; y < ts; y++)
			{
				int cy = y / TexelsPerCell;
				for (int x = 0; x < ts; x++)
					mask[y * ts + x] = mask32[cy * cells + x / TexelsPerCell];
			}

			var grassSq = new int[texels];
			var stoneSq = new int[texels];
			ComputeDistanceSquared(mask, ts, Grass, grassSq);
			ComputeDistanceSquared(mask, ts, Stone, stoneSq);

			for (int i = 0; i < texels; i++)
			{
				bool isGrass = mask[i] != Stone;
				int otherSq = isGrass ? stoneSq[i] : grassSq[i];
				double otherPx = Math.Sqrt(otherSq) * TexelWorldPx;
				double signed = (isGrass ? otherPx : -otherPx);

				int r = (int)Math.Round(128.0 + signed);
				if (r < 0) r = 0;
				else if (r > 255) r = 255;
				int b = (int)Math.Round(otherPx);
				if (b > 255) b = 255;

				int o = i * 4;
				rgba[o] = (byte)r;
				rgba[o + 1] = isGrass ? Grass : Stone;
				rgba[o + 2] = (byte)b;
				rgba[o + 3] = 255;
			}
		}
	}
}
