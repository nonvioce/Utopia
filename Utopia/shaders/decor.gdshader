shader_type canvas_item;
render_mode blend_mix;

// 采集物装饰层(技术设计 12 §7.3):UV 是**图集空间**坐标(draw_primitive 传入),
// 所以能按同一 UV 采样法线图集。顶点色保留 GatherableCatalog 的 tint。
uniform sampler2D normal_atlas : filter_nearest, repeat_disable;
uniform float normal_strength = 1.0;
// 风摆:顶点色 alpha 编码「顶部权重」(0 根部 / 1 冠部),顶点水平/垂直微移。
uniform float wind = 0.0;

void vertex() {
	float sway = COLOR.a * wind;
	VERTEX.x += sin(TIME * 1.8 + VERTEX.y * 0.05 + VERTEX.x * 0.01) * sway * 2.2;
	VERTEX.y += cos(TIME * 1.3 + VERTEX.x * 0.04) * sway * 0.5;
}

void fragment() {
	vec4 tex = texture(TEXTURE, UV);
	vec3 n = texture(normal_atlas, UV).rgb * 2.0 - 1.0;
	n.xy *= normal_strength;
	NORMAL = normalize(vec3(n.xy, max(n.z, 0.05)));
	COLOR = vec4(tex.rgb * COLOR.rgb, tex.a);
}
