using System;

namespace GameCore
{
	/// <summary>
	/// 光输入调色板:按方块 ID 索引的遮挡/自发光/基色(技术设计 12 §6.1)。
	/// 全是长度 256 的定长表,避免运行期查内容库。
	/// </summary>
	public readonly struct LightPalette
	{
		/// <summary>遮挡高度百分比(0 = 不遮挡)。</summary>
		public readonly byte[]? Occluder;
		public readonly byte[]? EmissiveR;
		public readonly byte[]? EmissiveG;
		public readonly byte[]? EmissiveB;
		public readonly byte[]? AlbedoR;
		public readonly byte[]? AlbedoG;
		public readonly byte[]? AlbedoB;

		public LightPalette(byte[] occluder, byte[] emissiveR, byte[] emissiveG, byte[] emissiveB,
			byte[] albedoR, byte[] albedoG, byte[] albedoB)
		{
			Occluder = occluder;
			EmissiveR = emissiveR;
			EmissiveG = emissiveG;
			EmissiveB = emissiveB;
			AlbedoR = albedoR;
			AlbedoG = albedoG;
			AlbedoB = albedoB;
		}
	}

	/// <summary>一帧的光输入缓冲:行优先。</summary>
	public readonly struct LightFrame
	{
		/// <summary>遮挡位(0/1),长度 width*height。</summary>
		public readonly byte[] Occluder;
		/// <summary>自发光 RGBA,长度 width*height*4。</summary>
		public readonly byte[] Emissive;
		/// <summary>基色 RGBA,长度 width*height*4。</summary>
		public readonly byte[] Albedo;
		public readonly int Width;
		public readonly int Height;

		public LightFrame(byte[] occluder, byte[] emissive, byte[] albedo, int width, int height)
		{
			Occluder = occluder;
			Emissive = emissive;
			Albedo = albedo;
			Width = width;
			Height = height;
		}
	}

	/// <summary>
	/// 方块网格 → 光输入缓冲(技术设计 12 §6.1)。
	/// 纯数组运算,单测见 tests/Game.Tests/LightBufferTests.cs。
	/// </summary>
	public static class LightBuffer
	{
		/// <summary>
		/// <paramref name="blocks"/> 长度不等于 width*height 时按全 0(空气)处理,不抛异常:
		/// 区块尚未加载时宁可不照亮,也不要把整屏点亮。
		/// </summary>
		public static LightFrame Build(int[] blocks, int width, int height, LightPalette palette)
		{
			if (width < 0) width = 0;
			if (height < 0) height = 0;

			int n = width * height;
			var occluder = new byte[n];
			var emissive = new byte[n * 4];
			var albedo = new byte[n * 4];
			if (n == 0) return new LightFrame(occluder, emissive, albedo, width, height);

			bool aligned = blocks != null && blocks.Length == n;
			for (int i = 0; i < n; i++)
			{
				int id = aligned ? blocks![i] : 0;
				if (id < 0 || id > 255) id = 0;

				occluder[i] = Get(palette.Occluder, id) > 0 ? (byte)1 : (byte)0;

				int o = i * 4;
				byte er = Get(palette.EmissiveR, id);
				byte eg = Get(palette.EmissiveG, id);
				byte eb = Get(palette.EmissiveB, id);
				emissive[o] = er;
				emissive[o + 1] = eg;
				emissive[o + 2] = eb;
				emissive[o + 3] = er > 0 || eg > 0 || eb > 0 ? (byte)255 : (byte)0;

				albedo[o] = Get(palette.AlbedoR, id);
				albedo[o + 1] = Get(palette.AlbedoG, id);
				albedo[o + 2] = Get(palette.AlbedoB, id);
				albedo[o + 3] = 255;
			}
			return new LightFrame(occluder, emissive, albedo, width, height);
		}

		static byte Get(byte[]? table, int id)
		{
			if (table == null || id < 0 || id >= table.Length) return 0;
			return table[id];
		}
	}

	/// <summary>
	/// 光调色板的分类规则(技术设计 12 §6.1)。
	/// 与 SimCore 解耦:这里只认 ToolKind 的字节值,由桥负责把内容表映射进来。
	/// ToolKind:0 无 / 1 镐 / 2 斧 / 3 铲(见 ContentContracts.Items.ToolKind)。
	/// </summary>
	public static class LightPaletteRules
	{
		/// <summary>
		/// 采集物对光的遮挡高度百分比。
		/// 树(斧)=100、矿与岩石(镐)=80、其余(灌木/花草/作物)=0。
		/// </summary>
		public static int OccluderPercent(byte toolKind)
		{
			return toolKind switch
			{
				2 => 100,
				1 => 80,
				_ => 0,
			};
		}
	}
}
