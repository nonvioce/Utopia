extends RefCounted
## B5-b 变异可见性:把 Bridge 的 JSON 转成显示行/获得提示。
## 名称只来自 JSON(data/mutations 的 name),这里不维护任何中文名表。

## 解析为数组;坏 JSON / null / 对象一律视为空列表。
static func rows(raw: String) -> Array:
	if raw.strip_edges() == "":
		return []
	var parsed = JSON.parse_string(raw)
	return parsed if parsed is Array else []


## 显示行:每条「名称 ×1」;空列表返回明确的「无变异」而非空串。
static func display_lines(raw: String) -> Array:
	var lines: Array = []
	for row in rows(raw):
		if not (row is Dictionary):
			continue
		var name := str(row.get("name", "")).strip_edges()
		if name == "":
			continue
		lines.append("%s ×1" % name)
	return ["无变异"] if lines.is_empty() else lines


## 获得变异提示(走现有 toast);未知句柄返回空串,由调用方跳过。
static func gained_toast(raw: String, mutation_id: int) -> String:
	for row in rows(raw):
		if not (row is Dictionary) or int(row.get("id", 0)) != mutation_id:
			continue
		var name := str(row.get("name", "")).strip_edges()
		return "你长出了：%s" % name if name != "" else ""
	return ""
