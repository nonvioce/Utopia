class_name EventFeed
## 同一进程帧内只解析一次 C3 事件 JSON;多个表现层消费者共享同一个只读数组。
## 消费者只遍历事件，不得修改数组/字典内容。

static var _frame := -1
static var _bridge_id := 0
static var _events: Array = []


static func events(bridge) -> Array:
	if bridge == null:
		return []
	var frame := Engine.get_process_frames()
	var bid := int(bridge.get_instance_id())
	if frame != _frame or bid != _bridge_id:
		_frame = frame
		_bridge_id = bid
		var parsed = JSON.parse_string(bridge.get_events_json())
		_events = parsed if parsed is Array else []
	return _events
