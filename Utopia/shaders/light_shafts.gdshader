shader_type canvas_item;
render_mode blend_add, unshaded;

// 体积光束:太阳方向的放射束 + RC 遮挡缓冲(树/墙)的屏幕空间步进。
// 强度由 SunRig 高度角/天气驱动;没有 RC 时退化为无遮挡程序化光束。
uniform vec2 sun_screen = vec2(0.5, -0.25);
uniform vec3 beam_color = vec3(1.0, 0.95, 0.82);
uniform float intensity = 0.0;
uniform float ray_count = 18.0;
uniform float softness = 0.35;
uniform sampler2D occluder_tex : filter_linear, repeat_disable;
uniform vec2 light_size = vec2(96.0, 54.0);
uniform vec2 light_origin = vec2(0.0);
uniform vec2 cells_on_screen = vec2(32.0, 18.0);
uniform float use_occluder = 0.0;
const int MARCH_STEPS = 8;

float occluder_at(vec2 screen_uv) {
	vec2 cell = light_size * 0.5 + light_origin + (screen_uv - 0.5) * cells_on_screen;
	vec2 uv = clamp(cell / light_size, vec2(0.0), vec2(1.0));
	return texture(occluder_tex, uv).r;
}

float hash(vec2 p) {
	return fract(sin(dot(p, vec2(127.1, 311.7))) * 43758.5453);
}

float noise(vec2 p) {
	vec2 i = floor(p);
	vec2 f = fract(p);
	f = f * f * (3.0 - 2.0 * f);
	float a = hash(i);
	float b = hash(i + vec2(1.0, 0.0));
	float c = hash(i + vec2(0.0, 1.0));
	float d = hash(i + vec2(1.0, 1.0));
	return mix(mix(a, b, f.x), mix(c, d, f.x), f.y);
}

void fragment() {
	vec2 d = SCREEN_UV - sun_screen;
	float dist = length(d);
	float angle = atan(d.y, d.x);
	float wobble = noise(vec2(angle * 4.0, TIME * 0.035)) * 2.0;
	float b1 = pow(max(0.0, sin(angle * ray_count + wobble)), 7.0);
	float b2 = pow(max(0.0, sin(angle * ray_count * 1.73 + 1.9 + wobble * 0.6)), 12.0);
	float beams = b1 + 0.55 * b2;
	float falloff = smoothstep(1.25, 0.08, dist);
	// 屏幕上下边缘柔化,避免光束硬切。
	float edge = smoothstep(0.0, softness, SCREEN_UV.y) * smoothstep(1.0, 1.0 - softness, SCREEN_UV.y);
	// RC 遮挡:从当前像素向太阳步进,遇到树/墙就减弱光束。
	float vis = 1.0;
	if (use_occluder > 0.5) {
		vec2 march = (sun_screen - SCREEN_UV) / float(MARCH_STEPS);
		float acc = 0.0;
		float wsum = 0.0;
		for (int i = 1; i <= MARCH_STEPS; i++) {
			float o = occluder_at(SCREEN_UV + march * float(i));
			float w = 1.0 - float(i - 1) / float(MARCH_STEPS);
			acc += (1.0 - o) * w;
			wsum += w;
		}
		vis = acc / max(wsum, 0.001);
	}
	float a = beams * falloff * edge * intensity * mix(0.30, 1.0, vis);
	COLOR = vec4(beam_color * a, a);
}
