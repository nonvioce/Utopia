namespace Funfun.Game.UI;

/// <summary>详情浮层的单行只读字段：左侧标签 + 右侧值，由各 XxxDetailText 负责格式化。</summary>
public readonly record struct DetailRow(string Label, string Value);
