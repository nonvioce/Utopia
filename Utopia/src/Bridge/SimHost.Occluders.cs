using System.Globalization;
using System.Text.Json.Nodes;
using GameCore;
using SimCore.Content;
using SimCore.Domain.WorldCore;

namespace Utopia.Bridge
{
	/// <summary>
	/// 遮挡体桥(技术设计 12 §5.1)。
	/// 高度表由内容数据推出:树(斧)= 100%、矿/岩石(镐)= 80%、其余采集物不遮挡。
	/// </summary>
	public partial class SimHost
	{
		/// <summary>方块 ID → 遮挡高度百分比(0 = 不遮挡)。GDScript 启动时取一次。</summary>
		public string get_light_occluders_json()
		{
			var map = new JsonObject
			{
				[Key(BlockIds.Stone)] = 80,
				[Key(BlockIds.PlacedStone)] = 90,
				[Key(BlockIds.Fence)] = 50,
				[Key(BlockIds.FallenLog)] = 30,
			};

			if (_engine != null)
			{
				for (int block = 1; block <= 255; block++)
				{
					ushort gid = _engine.Content.GatherableOfTerrain((ushort)block);
					if (gid == 0 || !_engine.Content.TryGetGatherable(gid, out GatherableDto g)) continue;
					int height = g.ToolType switch
					{
						ToolKind.Axe => 100,
						ToolKind.Pickaxe => 80,
						_ => 0,
					};
					if (height > 0) map[Key(block)] = height;
				}
			}
			return map.ToJsonString();
		}

		static string Key(int blockId) => blockId.ToString(CultureInfo.InvariantCulture);

		/// <summary>
		/// 32×32 方块掩码 → 遮挡矩形,扁平 [x,y,w,h, ...](格坐标,区块内偏移)。
		/// <paramref name="heights"/> 长度 256,按方块 ID 索引。
		/// </summary>
		public int[] build_occluder_rects(int[] blocks, int size, int[] heights, int maxRects)
		{
			var rects = OccluderMap.Build(blocks, size, heights, maxRects);
			var outp = new int[rects.Length * 4];
			for (int i = 0; i < rects.Length; i++)
			{
				outp[i * 4] = rects[i].x;
				outp[i * 4 + 1] = rects[i].y;
				outp[i * 4 + 2] = rects[i].w;
				outp[i * 4 + 3] = rects[i].h;
			}
			return outp;
		}
	}
}
