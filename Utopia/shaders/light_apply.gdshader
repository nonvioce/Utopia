shader_type canvas_item;
render_mode blend_mul, unshaded;

// 把格空间光图乘到世界之上(技术设计 12 §7)。
// 光图是"间接光能量",直接相乘会把世界压黑,所以先过一条曲线:
//   shade = floor + (1-floor) * clamp(lum*gain)
// 再乘一点色温(篝火的暖色)保留颜色倾向。
uniform sampler2D light_tex : filter_linear, repeat_disable;
uniform vec2 light_size = vec2(96.0, 54.0);
uniform vec2 origin_cell = vec2(0.0);
uniform vec2 cells_on_screen = vec2(32.0, 18.0);
uniform float strength = 1.0;
uniform float gain = 1.3;
uniform float floor_lum = 0.40;
uniform float tint_amount = 0.35;

void fragment() {
	// 注意:Godot 的 fragment() 不允许 return,必须用分支包裹。
	if (strength <= 0.0) {
		// 未就绪/NaN 风险期:不乘,直接输出白色。
		COLOR = vec4(1.0);
	} else {
		// 光图是以**相机中心**为中心的窗口,不是屏幕左上角对齐的。
		// origin_cell 是相机中心在原点格内的小数偏移:不加它,整片光会在格与格之间跳。
		vec2 cell = light_size * 0.5 + origin_cell + (SCREEN_UV - 0.5) * cells_on_screen;
		vec3 gi = texture(light_tex, cell / light_size).rgb * gain;
		float lum = dot(clamp(gi, 0.0, 1.0), vec3(0.299, 0.587, 0.114));
		float shade = floor_lum + (1.0 - floor_lum) * clamp(lum, 0.0, 1.0);
		vec3 tint = mix(vec3(1.0), gi / max(lum, 0.001), tint_amount);
		vec3 factor = mix(vec3(1.0), vec3(shade) * tint, strength);
		COLOR = vec4(clamp(factor, 0.0, 1.0), 1.0);
	}
}
