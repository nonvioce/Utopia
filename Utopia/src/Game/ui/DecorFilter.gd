extends RefCounted
## N-012b 装饰分类筛选(纯函数,无节点/状态)。
## DecorBar 用它生成可见列表;headless 自测直接加载本脚本调用,不依赖 UI。
## 分类标签固定 4 个:全部 / 功能 / 观赏 / 主题。
## "主题"标签同时匹配 category=theme(通用)与 theme_town(镇子主题),
## 因为数据层把它们拆成两个分类值,而栏位只留一个"主题"入口。

const TABS: Array = [
	{"key": "all", "label": "全部"},
	{"key": "functional", "label": "功能"},
	{"key": "decorative", "label": "观赏"},
	{"key": "theme", "label": "主题"},
]


## 单条装饰是否属于给定分类键("" / "all" = 全部)。
static func matches(entry: Dictionary, category: String) -> bool:
	if category == "" or category == "all":
		return true
	var c := str(entry.get("category", ""))
	if category == "theme":
		return c == "theme" or c == "theme_town"
	return c == category


## 过滤出符合条件的条目(保持输入顺序)。
static func filter_entries(entries: Array, category: String) -> Array:
	var out: Array = []
	for entry in entries:
		if entry is Dictionary and matches(entry, category):
			out.append(entry)
	return out


## 过滤后只返回字符串 id 列表(自测/调试用)。
static func filter_by_category(entries: Array, category: String) -> Array:
	var ids: Array = []
	for entry in filter_entries(entries, category):
		ids.append(str(entry.get("id", "")))
	return ids
