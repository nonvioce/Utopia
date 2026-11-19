using System;
using System.Collections.Generic;

namespace GameCore
{
	/// <summary>
	/// 方块掩码 → 遮挡矩形(技术设计 12 §5.1)。
	/// 只对"有高度"的方块生成;每区块一个 LightOccluder2D,用合并后的矩形当多边形。
	/// 纯函数,单测见 tests/Game.Tests/OccluderMapTests.cs。
	/// </summary>
	public static class OccluderMap
	{
		/// <summary>
		/// <paramref name="heightPercent"/> 按方块 ID 索引,0 表示不遮挡(草/水/沙滩/耕地)。
		/// 先向右再向下扩展成极大矩形;返回按面积降序,超过 <paramref name="maxRects"/> 截断。
		/// </summary>
		public static (int x, int y, int w, int h)[] Build(int[] blocks, int size,
			int[] heightPercent, int maxRects)
		{
			if (blocks == null || heightPercent == null || size <= 0 ||
			    blocks.Length != size * size || maxRects <= 0)
				return Array.Empty<(int, int, int, int)>();

			var used = new bool[size * size];
			var rects = new List<(int x, int y, int w, int h)>();

			for (int y = 0; y < size; y++)
			{
				for (int x = 0; x < size; x++)
				{
					int i = y * size + x;
					if (used[i] || !Solid(blocks[i], heightPercent)) continue;

					int w = 1;
					while (x + w < size && !used[i + w] && Solid(blocks[i + w], heightPercent)) w++;

					int h = 1;
					while (y + h < size && RowFree(blocks, size, heightPercent, used, x, y + h, w)) h++;

					for (int dy = 0; dy < h; dy++)
						for (int dx = 0; dx < w; dx++)
							used[(y + dy) * size + x + dx] = true;

					rects.Add((x, y, w, h));
				}
			}

			rects.Sort((a, b) => (b.w * b.h).CompareTo(a.w * a.h));
			if (rects.Count > maxRects)
				rects.RemoveRange(maxRects, rects.Count - maxRects);
			return rects.ToArray();
		}

		static bool Solid(int blockId, int[] heightPercent)
		{
			if (blockId <= 0 || blockId >= heightPercent.Length) return false;
			return heightPercent[blockId] > 0;
		}

		static bool RowFree(int[] blocks, int size, int[] heightPercent, bool[] used,
			int x, int y, int w)
		{
			for (int dx = 0; dx < w; dx++)
			{
				int i = y * size + x + dx;
				if (used[i] || !Solid(blocks[i], heightPercent)) return false;
			}
			return true;
		}
	}
}
