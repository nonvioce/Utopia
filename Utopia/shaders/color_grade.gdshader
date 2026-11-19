shader_type canvas_item;
render_mode blend_mix;

// 世界色彩分级:亮度 / 对比度 / 饱和度 + 时段/天气色调 + 暗角。
// 采样屏幕纹理:本层位于光照合成(CanvasLayer 1)与天气/HUD(3/4)之间,
// 只影响游戏世界,UI 保持原色。场景里由 ColorGrade.gd 挂全屏 ColorRect。
uniform sampler2D screen_tex : hint_screen_texture, repeat_disable, filter_nearest;
uniform float brightness = 1.15;
uniform float contrast = 1.06;
uniform float saturation = 1.45;
uniform vec3 tint = vec3(1.0, 1.0, 1.0);
uniform vec3 lift = vec3(0.0, 0.0, 0.0);
uniform float vignette_strength = 0.16;

void fragment() {
	vec3 c = texture(screen_tex, SCREEN_UV).rgb;
	float luma = dot(c, vec3(0.299, 0.587, 0.114));
	c = mix(vec3(luma), c, saturation);
	c = (c - 0.5) * contrast + 0.5;
	c *= brightness;
	c *= tint;
	c += lift;
	vec2 q = SCREEN_UV - vec2(0.5);
	c *= clamp(1.0 - dot(q, q) * 2.0 * vignette_strength, 0.0, 1.0);
	COLOR = vec4(clamp(c, 0.0, 1.0), 1.0);
}
