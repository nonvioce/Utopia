shader_type canvas_item;

// N-014a: PhaseMap 环境演化 surface shader（单图层最小验证，未接入任何场景）。
//
// 移植自 rhinoc/xprite-phase 的 shaders/godot/phase_surface.gdshader
// (commit 62b3927b11d116ebf3db7c1cfb7458b2dd6cf308, MIT)。
// 协议保持一致：
//   phase_map.R = continuous arrival rank (0..255)
//   phase_map.G = 2.5D normal-lit tone index (0..4)
//   phase_map.B = bitflags
//                 bit0-2 = 离散阶段 1..4
//                 bit4   = lifted outline（暗描边外抬）
//                 bit5   = extruded cap（轮廓外抬雪帽）
//                 bit6   = overhang filament（悬挑下方垂挂物）
//   phase_map.A = 有效掩码（本 shader 不读取；合法性由 CPU 侧保证）
//
// 与上游的唯一差异：不跨图层耦合，phase_map 与基色纹理同一 UV（按单个物件/一块地面烘焙）。
// 调色板由调用方经 uniform 传入，shader 本身不内置任何素材。

uniform sampler2D phase_map : filter_nearest;

// 离散阶段 0..4；accum_progress < 0 时回退到 stage / 4.0。
uniform int stage = 0;
// 连续进度 [0,1]；< 0 时使用 stage。
uniform float accum_progress = -1.0;
// 季节色调偏移（0..1）。
uniform float cool_amount = 0.0;

// 5 档雪/苔/焦痕色带，由调用方给。
uniform vec3 tones[5];
uniform vec3 outline_color : source_color = vec3(0.13, 0.14, 0.20);
uniform vec3 overhang_color : source_color = vec3(0.75, 0.87, 0.96);

void fragment() {
	vec4 base = texture(TEXTURE, UV);
	vec4 pm = texture(phase_map, UV);
	float accumulation = accum_progress >= 0.0 ? accum_progress : float(stage) * 0.25;

	int rank_i = int(round(pm.r * 255.0));
	int flags = int(round(pm.b * 255.0));
	int st = flags & 7;
	int tone = clamp(int(round(pm.g * 255.0)), 0, 4);
	bool active_by_rank = rank_i > 0
		? (accumulation >= float(rank_i) / 254.0 && accumulation > 0.001)
		: (st > 0 && st <= stage);

	if (base.a == 0.0) {
		// 精灵外：只有被 bit4/5/6 标记的外延像素在到达后才绘制。
		if ((flags & (16 | 32 | 64)) != 0 && active_by_rank) {
			vec3 ext_col = (flags & 16) != 0
				? outline_color
				: ((flags & 64) != 0 ? overhang_color : tones[tone]);
			COLOR = vec4(ext_col, 1.0);
		} else {
			COLOR = vec4(0.0);
		}
	} else {
		vec3 grey = vec3(dot(base.rgb, vec3(0.3, 0.59, 0.11)));
		vec3 col = mix(base.rgb, grey, 0.32 * cool_amount)
			* (1.0 + cool_amount * vec3(-0.11, -0.04, 0.11));
		if (st > 0 && rank_i < 255 && active_by_rank) {
			col = tones[tone];
		}
		COLOR = vec4(clamp(col, 0.0, 1.0), base.a);
	}
}
