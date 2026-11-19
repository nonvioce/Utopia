using System;

namespace GameCore
{
	/// <summary>
	/// 精灵光照派生(技术设计 12 §4.2)。
	/// 纯函数,与 Godot 类型解耦;单测见 tests/Game.Tests/SpriteLightingTests.cs。
	/// </summary>
	public static class SpriteLighting
	{
		/// <summary>
		/// 8bit RGBA → 0..1 亮度(BT.601 权重)。
		/// 不做 alpha 预乘:透明像素通常亮度接近 0,由 <see cref="Normals"/> 单独兜底。
		/// </summary>
		public static float[] Luminance(byte[] rgba, int width, int height)
		{
			int n = width * height;
			var luma = new float[n];
			for (int i = 0; i < n; i++)
			{
				int o = i * 4;
				luma[i] = (0.299f * rgba[o] + 0.587f * rgba[o + 1] + 0.114f * rgba[o + 2]) / 255f;
			}
			return luma;
		}

		/// <summary>
		/// 亮度 → 切线空间法线,输出长度 <c>width*height*3</c>。
		/// 约定:法线指向亮侧(即光源方向),z 恒为正。
		/// <paramref name="strength"/> 越小越平;内部取 <c>1/strength</c> 作为 z 分量。
		/// alpha &lt; 128 的像素固定回退 <c>(0,0,1)</c>:草点缀/道具是透明底,否则会被拉塌。
		/// 图像外按"无梯度"处理(取当前像素值),避免图集边缘渗色。
		/// </summary>
		public static float[] Normals(float[] luma, byte[] alpha, int width, int height, float strength)
		{
			int n = width * height;
			var normals = new float[n * 3];
			float z = 1f / MathF.Max(strength, 0.01f);

			for (int y = 0; y < height; y++)
			{
				for (int x = 0; x < width; x++)
				{
					int i = y * width + x;
					int o = i * 3;
					if (alpha[i] < 128)
					{
						normals[o] = 0f;
						normals[o + 1] = 0f;
						normals[o + 2] = 1f;
						continue;
					}

					float self = luma[i];
					float dx = (Sample(luma, alpha, width, height, x + 1, y, self) -
					            Sample(luma, alpha, width, height, x - 1, y, self)) * 0.5f;
					float dy = (Sample(luma, alpha, width, height, x, y + 1, self) -
					            Sample(luma, alpha, width, height, x, y - 1, self)) * 0.5f;

					float len = MathF.Sqrt(dx * dx + dy * dy + z * z);
					normals[o] = dx / len;
					normals[o + 1] = dy / len;
					normals[o + 2] = z / len;
				}
			}
			return normals;
		}

		/// <summary>
		/// 越界或邻居透明时返回 <paramref name="fallback"/>(=当前像素):
		/// 前者防图集边缘渗色,后者防精灵轮廓内侧出现假的向内斜边。
		/// </summary>
		static float Sample(float[] luma, byte[]? alpha, int width, int height, int x, int y,
			float fallback)
		{
			if (x < 0 || x >= width || y < 0 || y >= height) return fallback;
			int i = y * width + x;
			if (alpha != null && alpha[i] < 128) return fallback;
			return luma[i];
		}

		/// <summary>
		/// 按 tile 网格分块计算法线,返回与原图同尺寸的 <c>w*h*3</c>。
		/// **必须分块**:整张图集一起算会让相邻瓦片互相读亮度,瓦片接缝出现假梯度。
		/// </summary>
		public static float[] NormalsTiles(float[] luma, byte[] alpha, int width, int height,
			int tileWidth, int tileHeight, float strength)
		{
			var normals = new float[width * height * 3];
			if (width <= 0 || height <= 0 || tileWidth <= 0 || tileHeight <= 0)
				return normals;

			int cols = (width + tileWidth - 1) / tileWidth;
			int rows = (height + tileHeight - 1) / tileHeight;

			for (int ty = 0; ty < rows; ty++)
			{
				for (int tx = 0; tx < cols; tx++)
				{
					int w = Math.Min(tileWidth, width - tx * tileWidth);
					int h = Math.Min(tileHeight, height - ty * tileHeight);
					var subLuma = new float[w * h];
					var subAlpha = new byte[w * h];
					for (int y = 0; y < h; y++)
					{
						int src = (ty * tileHeight + y) * width + tx * tileWidth;
						Array.Copy(luma, src, subLuma, y * w, w);
						Array.Copy(alpha, src, subAlpha, y * w, w);
					}

					float[] tileNormals = Normals(subLuma, subAlpha, w, h, strength);
					for (int y = 0; y < h; y++)
					{
						int dst = ((ty * tileHeight + y) * width + tx * tileWidth) * 3;
						Array.Copy(tileNormals, y * w * 3, normals, dst, w * 3);
					}
				}
			}
			return normals;
		}

		/// <summary>
		/// 估计整张图"素材自带的那束光":平均梯度方向 + 强度 + 置信度。
		/// 均匀图/噪声图置信度接近 0,调用方应按置信度减弱压平。
		/// v1 只给全局方向(不逐像素);逐像素版本要等色块聚类,见计划偏差记录。
		/// </summary>
		public static PaintedLight EstimatePaintedLight(float[] luma, int width, int height)
		{
			int n = width * height;
			if (n <= 0) return new PaintedLight(0f, 0f, 0f, 0f);

			float sumDx = 0f, sumDy = 0f, sumAbs = 0f;
			for (int y = 0; y < height; y++)
			{
				for (int x = 0; x < width; x++)
				{
					float self = luma[y * width + x];
					float dx = (Sample(luma, null, width, height, x + 1, y, self) -
					            Sample(luma, null, width, height, x - 1, y, self)) * 0.5f;
					float dy = (Sample(luma, null, width, height, x, y + 1, self) -
					            Sample(luma, null, width, height, x, y - 1, self)) * 0.5f;
					sumDx += dx;
					sumDy += dy;
					sumAbs += MathF.Abs(dx) + MathF.Abs(dy);
				}
			}
			sumDx /= n;
			sumDy /= n;
			sumAbs /= n;

			float len = MathF.Sqrt(sumDx * sumDx + sumDy * sumDy);
			if (len < 1e-5f) return new PaintedLight(0f, 0f, 0f, 0f);

			float confidence = Math.Clamp(len / 0.25f, 0f, 1f);
			float intensity = Math.Clamp(sumAbs * 4f, 0f, 1f);
			return new PaintedLight(sumDx / len, sumDy / len, intensity, confidence);
		}

		/// <summary>
		/// 按 tile 网格分块估计预烘焙光,返回行优先的 tile 顺序。
		/// 混合图集(43 个互不相关的瓦片)整体估计会互相抵消到置信度 0,
		/// 必须逐块估,否则 delight 永远不生效。
		/// 末尾若图集尺寸不能被 tile 整除,最后一行/列按剩余像素估计。
		/// </summary>
		public static PaintedLight[] EstimatePaintedLightTiles(float[] luma, int width, int height,
			int tileWidth, int tileHeight)
		{
			if (width <= 0 || height <= 0 || tileWidth <= 0 || tileHeight <= 0)
				return System.Array.Empty<PaintedLight>();

			int cols = (width + tileWidth - 1) / tileWidth;
			int rows = (height + tileHeight - 1) / tileHeight;
			var tiles = new PaintedLight[cols * rows];

			for (int ty = 0; ty < rows; ty++)
			{
				for (int tx = 0; tx < cols; tx++)
				{
					int w = Math.Min(tileWidth, width - tx * tileWidth);
					int h = Math.Min(tileHeight, height - ty * tileHeight);
					var sub = new float[w * h];
					for (int y = 0; y < h; y++)
						Array.Copy(luma, (ty * tileHeight + y) * width + tx * tileWidth,
							sub, y * w, w);
					tiles[ty * cols + tx] = EstimatePaintedLight(sub, w, h);
				}
			}
			return tiles;
		}

		/// <summary>派生图缓存键:换资源包/换图集必须换 key,否则会挂错法线。</summary>
		public static string CacheKey(string packId, string texturePath, long atlasHash)
		{
			return packId + "/" + atlasHash.ToString("x16");
		}

		/// <summary>法线 → 8bit 编码:[-1,1] 线性映射到 [0,255],供 GPU 直接采样。</summary>
		public static byte[] EncodeNormals(float[] normals)
		{
			var outp = new byte[normals.Length];
			for (int i = 0; i < normals.Length; i++)
				outp[i] = EncodeUnit(normals[i]);
			return outp;
		}

		/// <summary>预烘焙光 → 8bit 编码:RG=方向、B=强度、A=置信度。</summary>
		public static byte[] EncodePainted(PaintedLight[] lights)
		{
			var outp = new byte[lights.Length * 4];
			for (int i = 0; i < lights.Length; i++)
			{
				var p = lights[i];
				outp[i * 4] = EncodeUnit(p.DirX);
				outp[i * 4 + 1] = EncodeUnit(p.DirY);
				outp[i * 4 + 2] = EncodeScale(p.Intensity);
				outp[i * 4 + 3] = EncodeScale(p.Confidence);			}
			return outp;
		}

		static byte EncodeUnit(float v)
		{
			return (byte)Math.Clamp((int)MathF.Round((v + 1f) * 0.5f * 255f), 0, 255);
		}

		static byte EncodeScale(float v)
		{
			return (byte)Math.Clamp((int)MathF.Round(v * 255f), 0, 255);
		}
	}

	/// <summary>素材自带的预烘焙光:方向(单位向量)、强度、置信度。</summary>
	public readonly struct PaintedLight
	{
		public readonly float DirX;
		public readonly float DirY;
		public readonly float Intensity;
		public readonly float Confidence;

		public PaintedLight(float dirX, float dirY, float intensity, float confidence)
		{
			DirX = dirX;
			DirY = dirY;
			Intensity = intensity;
			Confidence = confidence;
		}
	}
}
