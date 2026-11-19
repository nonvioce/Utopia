shader_type canvas_item;
render_mode blend_mix, unshaded;

// 分层全屏雾(伪体积):3 层程序化 fbm 噪声沿风向缓慢流动,
// 贴地更浓、高处更淡。只画在世界层(CanvasLayer 3),不覆盖 HUD(4)。
uniform float density = 0.12;
uniform vec3 fog_color = vec3(0.62, 0.70, 0.80);
uniform vec2 wind = vec2(0.01, 0.0);
// 世界空间采样:origin/size 由 FogLayer 按相机变换传入,雾不再钉在屏幕上。
uniform vec2 world_origin = vec2(0.0);
uniform vec2 world_size = vec2(1280.0, 720.0);
uniform float scale = 0.14;
uniform float time_speed = 0.018;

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

float fbm(vec2 p) {
	float v = 0.0;
	float a = 0.5;
	for (int i = 0; i < 4; i++) {
		v += a * noise(p);
		p *= 2.03;
		a *= 0.5;
	}
	return v;
}

void fragment() {
	vec2 uv = SCREEN_UV;
	vec2 world_px = world_origin + uv * world_size;
	vec2 p = world_px / 16.0 * scale;
	float t = TIME * time_speed;
	vec2 drift = wind * TIME * 5.0;
	float n1 = fbm(p + drift + vec2(t, -t * 0.6));
	float n2 = fbm(p * 1.9 - drift * 1.4 + vec2(-t * 0.8, t));
	float n = n1 * 0.65 + n2 * 0.35;
	// 贴地雾:屏幕下方更浓,上方更淡。
	float vertical = mix(0.35, 1.0, smoothstep(0.0, 0.75, uv.y));
	float a = smoothstep(0.24, 0.80, n) * density * vertical;
	COLOR = vec4(fog_color, clamp(a, 0.0, 0.72));
}
