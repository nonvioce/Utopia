using System.Collections.Generic;

namespace DataEditor.Core.Schema
{
    /// <summary>一个可编辑字段的 Schema。</summary>
    public sealed class FieldSchema
    {
        public string Key { get; set; } = string.Empty;
        public string Label { get; set; } = string.Empty;
        public FieldType Type { get; set; } = FieldType.String;
        public bool Required { get; set; }
        public string? Group { get; set; }
        public string? Description { get; set; }

        /// <summary>Enum/EnumArray 的枚举名（指向 SchemaDocument.Enums）。</summary>
        public string? EnumRef { get; set; }

        /// <summary>Ref/RefArray 的目标表 key。</summary>
        public string? RefTable { get; set; }

        /// <summary>数值范围（含）。</summary>
        public double? Min { get; set; }
        public double? Max { get; set; }

        /// <summary>默认值（JSON 文本；null = 按类型零值）。</summary>
        public string? Default { get; set; }

        /// <summary>Object 子字段。</summary>
        public List<FieldSchema>? Fields { get; set; }

        /// <summary>ObjectArray 元素子字段。</summary>
        public List<FieldSchema>? ItemFields { get; set; }

        /// <summary>只有这些值才显示/可编辑（用于 rules 变体等）。</summary>
        public List<string>? VisibleWhen { get; set; }

        /// <summary>由 SchemaLoader 在加载后填充的枚举值（不参与序列化）。</summary>
        [System.Text.Json.Serialization.JsonIgnore]
        public System.Collections.Generic.List<string>? ResolvedEnumValues { get; set; }

        public System.Collections.Generic.IReadOnlyList<string> EnumValues()
        {
            return ResolvedEnumValues ?? (System.Collections.Generic.IReadOnlyList<string>)System.Array.Empty<string>();
        }

        public FieldSchema Clone()
        {
            return new FieldSchema
            {
                Key = Key,
                Label = Label,
                Type = Type,
                Required = Required,
                Group = Group,
                Description = Description,
                EnumRef = EnumRef,
                RefTable = RefTable,
                Min = Min,
                Max = Max,
                Default = Default,
                Fields = Fields,
                ItemFields = ItemFields,
                VisibleWhen = VisibleWhen,
                ResolvedEnumValues = ResolvedEnumValues,
            };
        }
    }
}
