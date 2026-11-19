using System.Collections.Generic;

namespace DataEditor.Core.Schema
{
    /// <summary>聚合表里的嵌套行集合（terms / sections / roles）。</summary>
    public sealed class CollectionSchema
    {
        public string Key { get; set; } = string.Empty;
        public string DisplayName { get; set; } = string.Empty;
        public string IdentityField { get; set; } = "id";

        /// <summary>目录中不属于本表的文件（如 knowledge/fusions.json）。</summary>
        public List<string> ExcludeFiles { get; set; } = new List<string>();
        public string? IdPrefix { get; set; }
        public List<FieldSchema> Fields { get; set; } = new List<FieldSchema>();
        public List<string> Groups { get; set; } = new List<string>();
    }

    /// <summary>一张内容表的 Schema。</summary>
    public sealed class TableSchema
    {
        public string Key { get; set; } = string.Empty;
        public string DisplayName { get; set; } = string.Empty;
        public TableKind Kind { get; set; } = TableKind.RowFile;

        /// <summary>相对 data/ 的目录；单文件表可为空。</summary>
        public string? Dir { get; set; }

        /// <summary>相对 data/ 的文件路径；单文件/聚合/数组表使用。</summary>
        public string? FilePath { get; set; }

        public string? IdPrefix { get; set; }
        public HandleKind Handle { get; set; } = HandleKind.None;

        /// <summary>共享句柄池名称；同一池的表共用高水位与唯一性。</summary>
        public string? HandlePool { get; set; }
        public string FileName { get; set; } = "{idSuffix}.json";
        public string IdentityField { get; set; } = "id";

        /// <summary>目录中不属于本表的文件（如 knowledge/fusions.json）。</summary>
        public List<string> ExcludeFiles { get; set; } = new List<string>();

        /// <summary>是否强制“文件名 = ID 后缀”；旧内容文件名不统一的表可关闭。</summary>
        public bool EnforceFileName { get; set; } = true;

        /// <summary>图标路径模板，支持 {id} / {idSuffix}。</summary>
        public string? IconPattern { get; set; }

        /// <summary>ContentDB 是否加载该表；false 的根文件显示“未接线”警告。</summary>
        public bool LoadedBySim { get; set; } = true;

        public string? Description { get; set; }

        /// <summary>是否允许新建/删除行（规则、单例表可关闭）。</summary>
        public bool AllowCreate { get; set; } = true;
        public bool AllowDelete { get; set; } = true;

        public List<FieldSchema> Fields { get; set; } = new List<FieldSchema>();
        public List<string> Groups { get; set; } = new List<string>();

        /// <summary>Aggregate 表的嵌套行集合。</summary>
        public List<CollectionSchema> Collections { get; set; } = new List<CollectionSchema>();

        /// <summary>SingletonVariant：按 id 的变体字段（rules 的 combat/progression/automation）。</summary>
        public Dictionary<string, List<FieldSchema>> Variants { get; set; } =
            new Dictionary<string, List<FieldSchema>>();

        public bool SupportsCreate =>
            AllowCreate && (Kind == TableKind.RowFile || Kind == TableKind.RowFileNoHandle ||
                            Kind == TableKind.ArrayFile || Kind == TableKind.Aggregate);

        public bool SupportsDelete =>
            AllowDelete && (Kind == TableKind.RowFile || Kind == TableKind.RowFileNoHandle ||
                            Kind == TableKind.ArrayFile || Kind == TableKind.Aggregate);

        public FieldSchema? Field(string key)
        {
            foreach (FieldSchema field in Fields)
            {
                if (field.Key == key)
                    return field;
            }
            return null;
        }

        public CollectionSchema? Collection(string key)
        {
            foreach (CollectionSchema collection in Collections)
            {
                if (collection.Key == key)
                    return collection;
            }
            return null;
        }
    }
}
