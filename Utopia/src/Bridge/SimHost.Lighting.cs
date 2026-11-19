using System;
using System.Text.Json.Nodes;
using SimCore.Content;
using SimCore.Domain.WorldCore;
using GameCore;

namespace Utopia.Bridge
{
	/// <summary>
	/// 表现层光照派生桥(技术设计 12 §4.3)。
	/// GDScript 只负责取图集与建纹理,数值计算全在这里;纯算法见 GameCore.SpriteLighting。
	/// 参数/返回值用 byte[],Godot 会自动与 PackedByteArray 互转。
	/// </summary>
	public partial class SimHost
	{
		/// <summary>RGBA 图集 → 法线字节(width*height*3,0..255)。按 tile 分块,避免跨瓦片渗色。</summary>
		public byte[] bake_normal_atlas(byte[] rgba, int width, int height,
			int tileWidth, int tileHeight, float strength)
		{
			if (width <= 0 || height <= 0 || rgba == null || rgba.Length != width * height * 4)
				return System.Array.Empty<byte>();

			float[] luma = SpriteLighting.Luminance(rgba, width, height);
			byte[] alpha = ExtractAlpha(rgba, width * height);
			float[] normals = SpriteLighting.NormalsTiles(luma, alpha, width, height,
				tileWidth, tileHeight, strength);
			return SpriteLighting.EncodeNormals(normals);
		}

		/// <summary>
		/// RGBA 图集 → 逐 tile 的预烘焙光字节(每 tile 4 字节:RG=方向、B=强度、A=置信度)。
		/// 混合图集必须按 tile 估计,整张图估计会互相抵消(见 SpriteLighting.EstimatePaintedLightTiles)。
		/// </summary>
		public byte[] bake_painted_light(byte[] rgba, int width, int height, int tileWidth, int tileHeight)
		{
			if (width <= 0 || height <= 0 || rgba == null || rgba.Length != width * height * 4)
				return System.Array.Empty<byte>();

			float[] luma = SpriteLighting.Luminance(rgba, width, height);
			PaintedLight[] tiles = SpriteLighting.EstimatePaintedLightTiles(
				luma, width, height, tileWidth, tileHeight);
			return SpriteLighting.EncodePainted(tiles);
		}

		/// <summary>派生图缓存键;换资源包或图集内容变化必须换键。</summary>
		public string normal_cache_key(string packId, string texturePath, long atlasHash)
		{
			return SpriteLighting.CacheKey(packId, texturePath, atlasHash);
		}

		static byte[] ExtractAlpha(byte[] rgba, int pixels)
		{
			var alpha = new byte[pixels];
			for (int i = 0; i < pixels; i++) alpha[i] = rgba[i * 4 + 3];
			return alpha;
		}

		// ===== 光输入缓冲(技术设计 12 §6.1) =====

		LightPalette? _lightPalette;

		/// <summary>返回 [occluder, emissive, albedo],元素是 PackedByteArray。</summary>
		public Godot.Collections.Array build_light_frame(int[] blocks, int width, int height)
		{
			LightPalette palette = _lightPalette ?? BuildLightPalette();
			_lightPalette = palette;

			LightFrame frame = LightBuffer.Build(blocks, width, height, palette);
			return new Godot.Collections.Array
			{
				frame.Occluder,
				frame.Emissive,
				frame.Albedo,
			};
		}

		/// <summary>调试用:返回非零条目数量,便于核对调色板是否建对。</summary>
		public string light_palette_json()
		{
			LightPalette p = _lightPalette ?? BuildLightPalette();
			_lightPalette = p;
			int occluders = 0, emitters = 0, colors = 0;
			for (int id = 0; id < 256; id++)
			{
				if (p.Occluder?[id] > 0) occluders++;
				if (p.EmissiveR?[id] > 0) emitters++;
				if (p.AlbedoR?[id] > 0) colors++;
			}
			var o = new JsonObject
			{
				["occluders"] = occluders,
				["emitters"] = emitters,
				["colors"] = colors,
			};
			return o.ToJsonString();
		}

		LightPalette BuildLightPalette()
		{
			var occluder = new byte[256];
			var er = new byte[256];
			var eg = new byte[256];
			var eb = new byte[256];
			var ar = new byte[256];
			var ag = new byte[256];
			var ab = new byte[256];

			// 遮挡:复用内容侧规则(树=斧 100 / 矿=镐 80 / 石/栅栏/倒木)。
			JsonNode? node = JsonNode.Parse(get_light_occluders_json());
			if (node is JsonObject obj)
			{
				foreach (var kv in obj)
				{
					if (!int.TryParse(kv.Key, System.Globalization.NumberStyles.Integer,
						System.Globalization.CultureInfo.InvariantCulture, out int id))
						continue;
					if (id <= 0 || id >= 256) continue;
					occluder[id] = (byte)Math.Clamp(kv.Value?.GetValue<int>() ?? 0, 0, 255);
				}
			}

			// 自发光:只放"会自己发亮"的方块,不放直接光(直接光由 Light2D 负责)。
			SetEmissive(er, eg, eb, BlockIds.Campfire, 255, 180, 100);
			SetEmissive(er, eg, eb, BlockIds.Torch, 255, 170, 90);

			// 基色:近似即可,RC 只拿它当反弹色。
			SetAlbedo(ar, ag, ab, BlockIds.Grass, 60, 120, 60);
			SetAlbedo(ar, ag, ab, BlockIds.Stone, 110, 110, 110);
			SetAlbedo(ar, ag, ab, BlockIds.PlacedStone, 120, 120, 120);
			SetAlbedo(ar, ag, ab, BlockIds.WoodFloor, 140, 100, 60);
			SetAlbedo(ar, ag, ab, BlockIds.Farmland, 110, 80, 50);
			SetAlbedo(ar, ag, ab, BlockIds.Sand, 200, 180, 130);
			SetAlbedo(ar, ag, ab, BlockIds.Water, 30, 90, 160);
			SetAlbedo(ar, ag, ab, BlockIds.Campfire, 120, 60, 30);
			SetAlbedo(ar, ag, ab, BlockIds.Torch, 120, 90, 50);
			SetAlbedo(ar, ag, ab, BlockIds.Bed, 160, 80, 80);
			SetAlbedo(ar, ag, ab, BlockIds.Fence, 130, 100, 70);
			SetAlbedo(ar, ag, ab, BlockIds.FallenLog, 110, 80, 50);

			// 其余存在的方块/采集物:统一给植被绿,避免反弹光变灰。
			if (_engine != null)
			{
				for (int id = 1; id < 256; id++)
				{
					if (ar[id] > 0) continue;
					bool exists = _engine.Content.TryGetBlock((ushort)id, out _) ||
						_engine.Content.GatherableOfTerrain((ushort)id) != 0;
					if (exists) SetAlbedo(ar, ag, ab, id, 70, 110, 70);
				}
			}

			return new LightPalette(occluder, er, eg, eb, ar, ag, ab);
		}

		static void SetEmissive(byte[] r, byte[] g, byte[] b, int id, byte vr, byte vg, byte vb)
		{
			if (id <= 0 || id >= 256) return;
			r[id] = vr;
			g[id] = vg;
			b[id] = vb;
		}

		static void SetAlbedo(byte[] r, byte[] g, byte[] b, int id, byte vr, byte vg, byte vb)
		{
			if (id <= 0 || id >= 256) return;
			r[id] = vr;
			g[id] = vg;
			b[id] = vb;
		}
	}
}
