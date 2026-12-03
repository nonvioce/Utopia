using System;
using System.Collections.Generic;
using System.Text.Json;

namespace SimCore.Content
{
    /// <summary>
    /// 装饰物注册表(N-012a):data/decor/decor.json,根可为单对象或对象数组。
    /// 加载期校验 id 唯一、size、art 参数齐全、rotatable 与 art.directional 一致;
    /// 句柄显式固定,后续新增只能追加到末尾。
    /// </summary>
    public sealed partial class ContentDB
    {
        /// <summary>装饰物句柄数组(0 = 无效;长度 = 最大句柄)。</summary>
        private DecorDto[] _decor = Array.Empty<DecorDto>();

        /// <summary>装饰物字符串 ID → 句柄。</summary>
        private readonly Dictionary<string, ushort> _decorIdByName =
            new Dictionary<string, ushort>(StringComparer.Ordinal);

        /// <summary>原始记录(加载中间态)。</summary>
        private sealed class RawDecor : RawRow
        {
            public string Name = string.Empty;
            public byte Category;
            public string Theme = string.Empty;
            public byte SizeW = 1;
            public byte SizeH = 1;
            public bool Rotatable;
            public byte Pattern;
            public uint ArtBase;
            public uint ArtAccent;
            public uint ArtDetail;
            public bool ArtDirectional;
            public bool HasLight;
            public uint LightColor;
            public int LightRadius;
            public int LightEnergy;
            public int Sort;
        }

        /// <summary>解析 data/decor 下全部文件(支持单对象或对象数组根)。</summary>
        private static Dictionary<string, RawDecor> ParseDecorFiles(
            Dictionary<string, List<string>> files, List<string> errors)
        {
            var result = new Dictionary<string, RawDecor>(StringComparer.Ordinal);
            foreach (string file in files["decor"])
            {
                try
                {
                    using JsonDocument doc = JsonDocument.Parse(System.IO.File.ReadAllBytes(file));
                    JsonElement root = doc.RootElement;
                    if (root.ValueKind == JsonValueKind.Array)
                    {
                        foreach (JsonElement row in root.EnumerateArray())
                        {
                            // 非对象行直接跳过:ParseDecorRow 的 TryGetProperty 会抛
                            // InvalidOperationException(不是 JsonException),不能被外层捕获。
                            if (row.ValueKind != JsonValueKind.Object)
                            {
                                errors.Add($"{file}:装饰行必须为对象(实为 {row.ValueKind})");
                                continue;
                            }
                            AddRawDecor(result, ParseDecorRow(row, file, errors), file, errors);
                        }
                    }
                    else if (root.ValueKind == JsonValueKind.Object)
                    {
                        AddRawDecor(result, ParseDecorRow(root, file, errors), file, errors);
                    }
                    else
                    {
                        errors.Add($"{file}:装饰根必须为对象或对象数组(实为 {root.ValueKind})");
                    }
                }
                catch (JsonException ex)
                {
                    errors.Add($"JSON 语法错误:{file}:{ex.Message}");
                }
            }
            return result;
        }

        private static void AddRawDecor(Dictionary<string, RawDecor> result, RawDecor? row,
            string file, List<string> errors)
        {
            if (row == null) return;
            if (result.ContainsKey(row.Id))
            {
                errors.Add($"ID 重复:{row.Id}({file})");
                return;
            }
            result.Add(row.Id, row);
        }

        /// <summary>解析单条装饰物;字段错误累积到 errors,返回值仍用于后续校验。</summary>
        private static RawDecor? ParseDecorRow(JsonElement e, string file, List<string> errors)
        {
            if (!TryString(e, "id", out string id, errors, file)) return null;
            // handle 是稳定句柄(旧存档按它读回),必须显式写 1..65535;
            // 缺失时落 0 只会被 AssignHandles 当隐式行占用空洞,旧档会读成另一件。
            int handle = OptInt(e, "handle", 0);
            if (handle < 1 || handle > ushort.MaxValue)
            {
                errors.Add($"{file}:装饰 {id} handle 缺失或越界 {handle}"
                    + $"(必须显式写 1..{ushort.MaxValue})");
                handle = 0;
            }
            var d = new RawDecor { Id = id, Handle = handle };
            if (!TryString(e, "name", out string name, errors, file)) name = string.Empty;
            d.Name = name;

            string category = OptString(e, "category");
            if (!DecorCategories.TryParse(category, out d.Category))
                errors.Add($"{file}:装饰 {id} category 非法 \"{category}\""
                    + "(应为 functional/decorative/theme/theme_town)");

            d.Theme = OptString(e, "theme");
            if (d.Theme.Length == 0)
                errors.Add($"{file}:装饰 {id} theme 缺失(N-011 主题套件筛选用)");

            string size = OptString(e, "size");
            if (size == "1x1") { d.SizeW = 1; d.SizeH = 1; }
            else if (size == "1x2") { d.SizeW = 1; d.SizeH = 2; }
            else errors.Add($"{file}:装饰 {id} size 非法 \"{size}\"(应为 1x1/1x2)");

            if (!TryReqBool(e, "rotatable", file, id, errors, out d.Rotatable))
                d.Rotatable = false;

            ParseDecorArt(e, file, id, d, errors);
            ParseDecorLight(e, file, id, d, errors);

            if (d.Rotatable != d.ArtDirectional)
                errors.Add($"{file}:装饰 {id} rotatable({d.Rotatable}) 与 art.directional({d.ArtDirectional}) 不一致");
            d.Sort = OptInt(e, "sort", 0);
            return d;
        }

        /// <summary>art 参数必须齐全:pattern/base/accent/detail/directional。</summary>
        private static void ParseDecorArt(JsonElement e, string file, string id, RawDecor d,
            List<string> errors)
        {
            if (!e.TryGetProperty("art", out JsonElement art) || art.ValueKind != JsonValueKind.Object)
            {
                errors.Add($"{file}:装饰 {id} art 缺失或非对象");
                return;
            }
            string pattern = OptString(art, "pattern");
            if (!DecorArtPatterns.TryParse(pattern, out d.Pattern))
                errors.Add($"{file}:装饰 {id} art.pattern 非法 \"{pattern}\"");
            if (!TryParseColor(art, "base", file, id, errors, out d.ArtBase)) d.ArtBase = 0;
            if (!TryParseColor(art, "accent", file, id, errors, out d.ArtAccent)) d.ArtAccent = 0;
            if (!TryParseColor(art, "detail", file, id, errors, out d.ArtDetail)) d.ArtDetail = 0;
            if (!TryReqBool(art, "directional", file, id, errors, out d.ArtDirectional))
                d.ArtDirectional = false;
        }

        /// <summary>light 可选;存在时 color/radius/energy 必须齐全且合法。</summary>
        private static void ParseDecorLight(JsonElement e, string file, string id, RawDecor d,
            List<string> errors)
        {
            if (!e.TryGetProperty("light", out JsonElement light)) return;
            if (light.ValueKind != JsonValueKind.Object)
            {
                errors.Add($"{file}:装饰 {id} light 非对象");
                return;
            }
            d.HasLight = true;
            if (!TryParseColor(light, "color", file, id, errors, out d.LightColor)) d.LightColor = 0;
            d.LightRadius = OptInt(light, "radius", 0);
            d.LightEnergy = OptInt(light, "energy", 0);
            if (d.LightRadius < 1 || d.LightRadius > 8)
                errors.Add($"{file}:装饰 {id} light.radius 越界 {d.LightRadius}(应为 1..8)");
            if (d.LightEnergy < 1 || d.LightEnergy > 100)
                errors.Add($"{file}:装饰 {id} light.energy 越界 {d.LightEnergy}(应为 1..100)");
        }

        /// <summary>必填布尔字段(缺失/非布尔 = 报错)。</summary>
        private static bool TryReqBool(JsonElement e, string prop, string file, string owner,
            List<string> errors, out bool value)
        {
            value = false;
            if (!e.TryGetProperty(prop, out JsonElement el)
                || (el.ValueKind != JsonValueKind.True && el.ValueKind != JsonValueKind.False))
            {
                errors.Add($"{file}:装饰 {owner} 字段 {prop} 缺失或非布尔");
                return false;
            }
            value = el.ValueKind == JsonValueKind.True;
            return true;
        }

        /// <summary>#RRGGBB → 0xRRGGBB(仅整数解析,无浮点)。</summary>
        private static bool TryParseColor(JsonElement e, string prop, string file, string owner,
            List<string> errors, out uint color)
        {
            color = 0;
            string text = OptString(e, prop);
            if (text.Length != 7 || text[0] != '#')
            {
                errors.Add($"{file}:装饰 {owner} 颜色 {prop} 非法 \"{text}\"(应为 #RRGGBB)");
                return false;
            }
            for (int i = 1; i < 7; i++)
            {
                int digit = HexDigit(text[i]);
                if (digit < 0)
                {
                    errors.Add($"{file}:装饰 {owner} 颜色 {prop} 含非十六进制字符");
                    return false;
                }
                color = (color << 4) | (uint)digit;
            }
            return true;
        }

        private static int HexDigit(char c)
        {
            if (c >= '0' && c <= '9') return c - '0';
            if (c >= 'a' && c <= 'f') return c - 'a' + 10;
            if (c >= 'A' && c <= 'F') return c - 'A' + 10;
            return -1;
        }

        /// <summary>句柄化 DTO 构建(按 ID 序数遍历,显式句柄落位)。</summary>
        private void BuildDecor(Dictionary<string, RawDecor> raw,
            Dictionary<string, ushort> decorByName, List<string> errors)
        {
            var list = new List<DecorDto>();
            foreach (KeyValuePair<string, RawDecor> kv in OrderById(raw))
            {
                RawDecor r = kv.Value;
                ushort id = decorByName[kv.Key];
                if (r.SizeW == 0 || r.SizeH == 0)
                {
                    errors.Add($"装饰 {kv.Key} 尺寸无效");
                    continue;
                }
                list.Add(new DecorDto(id, kv.Key, r.Name, r.Category, r.Theme,
                    r.SizeW, r.SizeH, r.Rotatable, r.Pattern, r.ArtBase, r.ArtAccent,
                    r.ArtDetail, r.ArtDirectional, r.HasLight, r.LightColor, r.LightRadius,
                    r.LightEnergy, r.Sort));
            }
            _decor = ToHandleArray(list, x => x.Id);
            // 句柄 1..N 必须连续:空洞会让 DecorCount 大于实际条目数,
            // 桥按 1..DecorCount 遍历时静默跳过,旧档按句柄读回也会错位。
            for (int h = 0; h < _decor.Length; h++)
            {
                if (_decor[h].Id == 0)
                    errors.Add($"装饰句柄不连续:缺少 handle {h + 1}");
            }
        }

        // ==================== IContent ====================

        /// <summary>按句柄取装饰物定义。</summary>
        public bool TryGetDecor(ushort refId, out DecorDto dto) => TryGet(_decor, refId, out dto);

        /// <summary>按字符串 ID 查装饰物句柄(0 = 不存在)。</summary>
        public ushort DecorIdOf(string id) =>
            _decorIdByName.TryGetValue(id, out ushort h) ? h : (ushort)0;

        /// <summary>
        /// 按主题标签收集装饰(N-012b):句柄升序追加到 rows,返回条数。
        /// 精确匹配 theme 字符串;空集合也返回 0,不报错。
        /// </summary>
        public int CopyDecorByTheme(string theme, List<DecorDto> rows)
        {
            rows.Clear();
            for (int h = 1; h < _decor.Length; h++)
            {
                if (_decor[h].Id != 0 && _decor[h].Theme == theme)
                    rows.Add(_decor[h]);
            }
            return rows.Count;
        }

        /// <summary>装饰物表长度(句柄 1..N 连续;0 = 无数据)。</summary>
        public int DecorCount => _decor.Length;
    }
}
