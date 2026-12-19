using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Funfun.Sim;
using Funfun.Sim.Commands;
using Funfun.Sim.Content;
using Funfun.Sim.Ecs;
using Funfun.Sim.Rules;
using Funfun.Sim.State;
using Funfun.Sim.Time;
using Funfun.Game.Assets;
using Funfun.Game.Audio;
using Funfun.Game.Camera;
using Funfun.Game.Input;
using Funfun.Game.Sim;
using Funfun.Game.UI;
using Funfun.Game.World;
using Godot;

namespace Funfun.Game.App;

public partial class Main
{
    /// <summary>
    /// 第 54 批 smoke：草地四变体 / 道路四向过渡 / 耕地四边过渡 / 三层遮挡探针。
    /// 由 RunSmoke 调用，断言与报告文本原样搬自 Main.Smoke.cs。
    /// </summary>
    private bool RunTerrainVariantSmoke(out string report)
    {
        // 第 54 批：草地四变体、道路四向过渡、耕地四边过渡都必须被实际用到。
        int grassVariantsUsed = _world.GrassVariantsUsed;
        int roadMaskCoverage = _world.RoadMaskCoverage;
        int farmlandMaskCoverage = _world.FarmlandMaskCoverage;
        bool terrainMixOk = grassVariantsUsed == 0b1111
            && (roadMaskCoverage & 0b1111) == 0b1111
            && (farmlandMaskCoverage & 0b1111) == 0b1111;
        // 树冠/建筑/采集树三层遮挡探针：每层都要能进入淡出目标。
        int occlusionLayers = _world.DebugProbeOcclusion();
        bool occlusionOk = occlusionLayers == 0b111;
        report = "terrainMix: grassVariants=" + grassVariantsUsed.ToString("b4")
            + " roadMasks=" + roadMaskCoverage.ToString("b16")
            + " farmlandMasks=" + farmlandMaskCoverage.ToString("b16")
            + " mixOk=" + terrainMixOk + "\n"
            + "occlusion: layers=" + occlusionLayers.ToString("b3") + " trees=" + _world.TreeDecorCount
            + " ok=" + occlusionOk + "\n";
        return terrainMixOk && occlusionOk;
    }
}
