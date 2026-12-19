using System;
using System.Collections.Generic;
using Funfun.Sim;
using Funfun.Sim.Content;
using Funfun.Sim.Ecs;
using Funfun.Sim.State;
using Funfun.Game.Assets;
using Godot;

namespace Funfun.Game.World;

/// <summary>
/// 静态装饰：按「簇」摆放的树带、花丛、石头、木箱、篱笆与干草垛。
/// 纯视觉，不占实体 id、不参与逻辑；耕地/道路/水面/建筑足迹与所有可点实体
/// （含 1 格缓冲）不摆装饰，保证可点击地块永远不被压住。
/// </summary>
public partial class DecorView : Node2D
{

    /// <summary>
    /// 丰收季（秋）少量装饰点缀：4 个干草垛 + 2 个木桶，确定性放在未占用草地格，
    /// 避开耕地/道路/水面/建筑/实体及 1 格禁区；只切可见性，不参与任何规则。
    /// </summary>
    private void AddSeasonAccents(MapDef map)
    {
        const int autumnMask = 1 << 2;
        int placedHay = 0;
        int placedBarrel = 0;
        for (int attempt = 0; attempt < 600 && (placedHay < 4 || placedBarrel < 2); attempt++)
        {
            int x = 2 + Hash(attempt, 131, 132) % Mathf.Max(1, map.Width - 4);
            int y = 2 + Hash(attempt, 131, 133) % Mathf.Max(1, map.Height - 4);
            if (_occupied.Contains((x, y)))
            {
                continue;
            }

            bool nearFarm = Near(_farmland, x, y, 3);
            bool nearRoad = Near(_road, x, y, 2);
            if (!nearFarm && !nearRoad && attempt % 4 != 0)
            {
                continue;
            }

            if (placedHay < 4)
            {
                AddSeasonProp(
                    ResourceCatalog.Instance.HayBale(1),
                    x,
                    y,
                    autumnMask,
                    withShadow: true,
                    withAO: true);
                placedHay++;
            }
            else
            {
                int col = 3 + Hash(x, y, 91) % 2;
                AddSeasonProp(
                    ResourceCatalog.Instance.BarrelSprite(col, 0),
                    x,
                    y,
                    autumnMask,
                    withShadow: true,
                    withAO: true);
                placedBarrel++;
            }

            Reserve(x, y, 0);
        }

        // 兜底扫描：小地图或候选哈希不理想时也保证 4 草垛 + 2 木桶。
        for (int y = 2; y < map.Height - 2 && (placedHay < 4 || placedBarrel < 2); y++)
        {
            for (int x = 2; x < map.Width - 2 && (placedHay < 4 || placedBarrel < 2); x++)
            {
                if (_occupied.Contains((x, y)))
                {
                    continue;
                }

                if (placedHay < 4)
                {
                    AddSeasonProp(
                        ResourceCatalog.Instance.HayBale(1),
                        x,
                        y,
                        autumnMask,
                        withShadow: true,
                        withAO: true);
                    placedHay++;
                }
                else
                {
                    int col = 3 + Hash(x, y, 91) % 2;
                    AddSeasonProp(
                        ResourceCatalog.Instance.BarrelSprite(col, 0),
                        x,
                        y,
                        autumnMask,
                        withShadow: true,
                        withAO: true);
                    placedBarrel++;
                }

                Reserve(x, y, 0);
            }
        }
    }

    private void AddSeasonProp(
        Texture2D texture,
        int cellX,
        int cellY,
        int seasonsMask,
        bool withShadow,
        bool withAO)
    {
        int spritesBefore = _sprites.Count;
        int shadowsBefore = _shadows.Count;
        int aoBefore = _ao.Count;
        Sprite2D sprite = Add(texture, cellX, cellY, WorldMetrics.Scale, withShadow, withAO);
        var nodes = new List<CanvasItem> { sprite };
        for (int i = shadowsBefore; i < _shadows.Count; i++)
        {
            nodes.Add(_shadows[i]);
        }

        for (int i = aoBefore; i < _ao.Count; i++)
        {
            nodes.Add(_ao[i]);
        }

        if (_sprites.Count <= spritesBefore)
        {
            return;
        }

        _seasonProps.Add(new SeasonProp
        {
            Sprite = sprite,
            Nodes = nodes.ToArray(),
            SeasonsMask = seasonsMask,
        });
    }

    /// <summary>按季节切丰收季装饰可见性；只改 Visible，不增删节点。</summary>
    public void SetSeason(int seasonIndex)
    {
        _seasonIndex = ((seasonIndex % 4) + 4) % 4;
        int bit = 1 << _seasonIndex;
        int visible = 0;
        foreach (SeasonProp prop in _seasonProps)
        {
            bool show = (prop.SeasonsMask & bit) != 0;
            for (int i = 0; i < prop.Nodes.Length; i++)
            {
                prop.Nodes[i].Visible = show;
            }

            if (show)
            {
                visible++;
            }
        }

        VisibleSeasonAccentCount = visible;
    }

    /// <summary>种一棵树并登记树冠矩形，供遮挡淡出使用。</summary>
    private void AddTree(int cellX, int cellY)
    {
        Sprite2D sprite = Add(
            ResourceCatalog.Instance.TreeSprite,
            cellX,
            cellY,
            WorldMetrics.Scale,
            withShadow: true,
            withAO: true);
        Vector2 size = sprite.Texture.GetSize() * sprite.Scale;
        _trees.Add(new TreeProp
        {
            Sprite = sprite,
            Rect = new Rect2(sprite.Position, size),
        });
    }

    private void AddFlowerCluster(int x, int y, int count)
    {
        for (int i = 0; i < count; i++)
        {
            int cx = x + (Hash(x, y, 41 + i) % 3) - 1;
            int cy = y + (Hash(x, y, 47 + i) % 3) - 1;
            if (_occupied.Contains((cx, cy)))
            {
                continue;
            }

            int variant = Hash(cx, cy, 53) % 100;
            Add(ResourceCatalog.Instance.FlowerVariant(variant), cx, cy, WorldMetrics.Scale, withShadow: false);
            _occupied.Add((cx, cy));
        }
    }

    private void AddRockCluster(int x, int y, int count)
    {
        for (int i = 0; i < count; i++)
        {
            int cx = x + (Hash(x, y, 61 + i) % 3) - 1;
            int cy = y + (Hash(x, y, 67 + i) % 3) - 1;
            if (_occupied.Contains((cx, cy)))
            {
                continue;
            }

            var rock = new AtlasTexture
            {
                Atlas = ResourceCatalog.Instance.Rock,
                Region = new Rect2(Mathf.PosMod(Hash(cx, cy, 71), 8) * 16, 0, 16, 16),
            };
            Add(rock, cx, cy, WorldMetrics.Scale, withShadow: true, withAO: true);
            Reserve(cx, cy, 0);
        }
    }

    private void AddBarrelCluster(int x, int y, int count)
    {
        for (int i = 0; i < count; i++)
        {
            int cx = x + (Hash(x, y, 81 + i) % 3) - 1;
            int cy = y + (Hash(x, y, 87 + i) % 3) - 1;
            if (_occupied.Contains((cx, cy)))
            {
                continue;
            }

            int col = 3 + Hash(cx, cy, 91) % 2;
            Add(ResourceCatalog.Instance.BarrelSprite(col, 0), cx, cy, WorldMetrics.Scale, withShadow: true, withAO: true);
            _occupied.Add((cx, cy));
        }
    }

    private void AddFenceRun(int x, int y)
    {
        int length = 2 + Hash(x, y, 101) % 3;
        bool horizontal = Hash(x, y, 102) % 2 == 0;
        for (int i = 0; i < length; i++)
        {
            int cx = horizontal ? x + i : x;
            int cy = horizontal ? y : y + i;
            if (_occupied.Contains((cx, cy)))
            {
                continue;
            }

            Add(ResourceCatalog.Instance.FenceSprite(horizontal ? 1 : 0, horizontal ? 0 : 1),
                cx, cy, WorldMetrics.Scale, withShadow: false, withAO: true);
            _occupied.Add((cx, cy));
        }
    }

    private void AddHayBale(int x, int y)
    {
        if (_occupied.Contains((x, y)))
        {
            return;
        }

        Add(ResourceCatalog.Instance.HayBale(1), x, y, WorldMetrics.Scale, withShadow: true, withAO: true);
        Reserve(x, y, 0);
    }

    private void AddGrassTufts(int x, int y, int count)
    {
        for (int i = 0; i < count; i++)
        {
            int cx = x + (Hash(x, y, 111 + i) % 3) - 1;
            int cy = y + (Hash(x, y, 117 + i) % 3) - 1;
            if (_occupied.Contains((cx, cy)))
            {
                continue;
            }

            AtlasTexture tuft = Hash(cx, cy, 121) % 2 == 0
                ? ResourceCatalog.Instance.GrassTuft(Hash(cx, cy, 122))
                : ResourceCatalog.Instance.FlowerTuft(Hash(cx, cy, 123));
            Add(tuft, cx, cy, WorldMetrics.Scale, withShadow: false);
            _occupied.Add((cx, cy));
        }
    }
}
