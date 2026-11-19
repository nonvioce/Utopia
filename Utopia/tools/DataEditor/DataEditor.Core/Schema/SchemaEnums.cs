using System.Text.Json.Serialization;

namespace DataEditor.Core.Schema
{
    /// <summary>表形态：决定新建/删除/保存方式。</summary>
    [JsonConverter(typeof(JsonStringEnumConverter))]
    public enum TableKind
    {
        /// <summary>一文件一行，有显式句柄。</summary>
        RowFile,
        /// <summary>一文件一行，无句柄字段。</summary>
        RowFileNoHandle,
        /// <summary>单文件对象，只编辑字段。</summary>
        Singleton,
        /// <summary>单文件对象，按 id 选择不同字段集（rules）。</summary>
        SingletonVariant,
        /// <summary>单文件对象 + 嵌套行数组（calendar / market / newspaper / npc_info）。</summary>
        Aggregate,
        /// <summary>数组根文件，数组元素可增删（knowledge/fusions.json）。</summary>
        ArrayFile,
        /// <summary>根文件，当前 ContentDB 不加载（constants.json），仅作参考编辑。</summary>
        RootReference,
    }

    /// <summary>句柄类型。</summary>
    [JsonConverter(typeof(JsonStringEnumConverter))]
    public enum HandleKind
    {
        None,
        UShort,
        UInt,
    }

    /// <summary>字段编辑类型。</summary>
    [JsonConverter(typeof(JsonStringEnumConverter))]
    public enum FieldType
    {
        String,
        Int,
        Fp32,
        Bool,
        Enum,
        EnumArray,
        Ref,
        RefArray,
        StringArray,
        IntArray,
        Object,
        ObjectArray,
        Json,
    }
}
