using System;
using System.Text.Json.Nodes;
using SimCore.Infra;
using SimCore.Save;

namespace SimCore.Domain.AppearanceCore
{
    /// <summary>
    /// B6-a 玩家外观 v0:只保存预设编号(0 = 默认不换色),不保存颜色本身。
    /// 理由:预设表在 data/appearance/presets.json 中随时可调整;存档若固化 RGB,
    /// 改配色后旧档会停在旧色。存编号还能让「同一预设」跨版本保持一致。
    /// 本域不参与 tick 顺序,不影响确定性;每次轮换只让 <see cref="Version"/> +1,
    /// 表现层据此刷新角色颜色。
    /// </summary>
    public sealed class AppearanceCore : ISaveSource
    {
        /// <summary>存档分节名。</summary>
        public const string SectionName = "appearance";

        private readonly int _presetCount;
        private int _preset;

        /// <param name="presetCount">预设条目数(来自外观预设表,至少 1)。</param>
        public AppearanceCore(int presetCount)
        {
            _presetCount = Math.Max(1, presetCount);
        }

        /// <summary>预设总数。</summary>
        public int PresetCount => _presetCount;

        /// <summary>当前预设编号(0 起;0 = 默认/无换色)。</summary>
        public int Preset => _preset;

        /// <summary>变更版本号:每次有效轮换/设值 +1(可观测变更,替代新增事件)。</summary>
        public int Version { get; private set; }

        /// <summary>推进到下一套预设并在末尾回到第 1 套;返回新编号。</summary>
        public int Next()
        {
            _preset = (_preset + 1) % _presetCount;
            Version++;
            return _preset;
        }

        /// <summary>指定预设;越界或与当前相同返回 false(不发变更)。</summary>
        public bool SetPreset(int preset)
        {
            if (preset < 0 || preset >= _presetCount || preset == _preset) return false;
            _preset = preset;
            Version++;
            return true;
        }

        /// <summary>新档/读档重建前回到默认外观。</summary>
        public void Reset()
        {
            _preset = 0;
            Version = 0;
        }

        /// <summary>写出:预设编号 + 版本号(旧档缺分节 = 默认外观)。</summary>
        public void WriteSave(SaveWriter w)
        {
            JsonObject s = w.Section(SectionName);
            s["preset"] = _preset;
            s["version"] = Version;
        }

        /// <summary>读回:越界编号回退 0 并告警(坏档不崩溃)。</summary>
        public void LoadSave(SaveReader r)
        {
            JsonObject? s = r.Section(SectionName);
            if (s == null)
            {
                Reset();
                return;
            }
            int preset = s["preset"]?.GetValue<int>() ?? 0;
            if (preset < 0 || preset >= _presetCount)
            {
                SimLog.Warn($"外观:存档预设 {preset} 超出 0–{_presetCount - 1},回退 0");
                preset = 0;
            }
            _preset = preset;
            Version = Math.Max(0, s["version"]?.GetValue<int>() ?? 0);
        }
    }
}
