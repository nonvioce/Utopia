shader_type canvas_item;
render_mode blend_mix;

// 自然地形窄带软融合(ADR-0011 修订 / 技术设计 07 §7.5)。
// 同质区块不计算 SDF:mixed=0 时用 uniform_type 平铺;mixed=1 时采样 sdf_tex。
uniform sampler2D sdf_tex : filter_linear, repeat_disable;
uniform sampler2D edit_tex : filter_nearest, repeat_disable; // 32×32:0 自然 / 1 木地板 / 2 石 / 3 清除 / 5 耕地
uniform sampler2D atlas_tex : filter_nearest, repeat_disable; // 768×16:温带草/点缀、鹅卵石、木、岩壁、群系地面、道具、耕地五态
uniform sampler2D farm_tex : filter_nearest, repeat_disable; // 32×32:0=非耕地/旧存档;41/42/45/46/47=耕地状态瓦片
uniform vec4 tile_rect[48];
uniform float blend_px = 6.0;
uniform float cells_per_chunk = 32.0;
uniform vec2 chunk_cell_origin = vec2(0.0); // 区块左上角世界格坐标(点缀哈希用,避免区块间重复)
uniform float clump_density = 0.15;
// 群系地面:biome_tex 每格一个群系句柄(内容表 1..N;0 = 回退温带)。
uniform sampler2D biome_tex : filter_nearest, repeat_disable;
uniform int style_tile[16];
uniform int style_clump[16];
uniform int style_count[16];
// M4 水体/天气
uniform sampler2D water_tex : filter_nearest, repeat_disable; // 1 = 水
uniform sampler2D sand_tex : filter_nearest, repeat_disable;  // 1 = 沙滩
// M12 光照 P0-P2:运行时法线图集(与 atlas_tex 同尺寸)+ 每 tile 预烘焙光。
uniform sampler2D normal_atlas : filter_nearest, repeat_disable;
uniform vec4 painted_tile[48];
uniform float normal_strength = 1.0;
uniform float delight_strength = 0.6;
// M12 水面(P7):太阳碎金 + 天光,全解析,不采样屏幕纹理。
uniform vec2 sun_dir = vec2(0.0, 1.0);
uniform vec3 sun_color = vec3(1.0, 0.95, 0.85);
uniform vec3 sky_color = vec3(0.55, 0.62, 0.78);
uniform float sun_glint = 0.0;
uniform float weather = 0.0;     // 0 晴 / 1 雨 / 2 雪 / 3 风暴
uniform float rain = 0.0;        // 降雨强度 0..1(0 = 无雨;雪天为 0)
uniform float wetness = 0.0;     // 地面湿度 0..1(雨停渐干)
uniform float snow_cover = 0.0;  // 地面积雪 0..1
uniform float wind = 0.0;        // 风力 0..1(草丛微摆)
uniform float storm = 0.0;       // 风暴强度 0..1(水面大浪)
uniform float mixed = 1.0;       // 1 = 草石混合(用 SDF);0 = 同质区块
uniform float uniform_type = 0.0; // mixed=0 时:1 草 / 2 石

const int STONE_TILE = 16;
const int WOOD_TILE = 18;
const int ROCK_TILE = 20;  // 圆石岩壁:不可通行的天然石区
const int SAND_TILE = 22;  // 沙漠地面瓦片(沙滩过渡)
// 玩家放置道具(单格,透明底叠在地面上):38 火把 / 39 床 / 40 木栅栏。
const int TORCH_TILE = 38;
const int BED_TILE = 39;
const int FENCE_TILE = 40;
const int FARMLAND_TILE = 41;
const int FARMLAND_WET_TILE = 42;
const int WORKBENCH_TILE = 43;
const int QUEST_BOARD_TILE = 44;

vec4 sample_tile(int idx, vec2 sub) {
	vec4 r = tile_rect[idx];
	return texture(atlas_tex, r.xy + sub * r.zw);
}

// 道具叠加:地面底色 + 透明底道具瓦片(火把/床/栅栏)。
vec4 overlay_prop(int ground_tile, int prop_tile, vec2 sub) {
	vec4 base = sample_tile(ground_tile, sub);
	vec4 prop = sample_tile(prop_tile, sub);
	return mix(base, prop, prop.a);
}

// 世界格 → [0,1) 确定性散列:点缀只落在约 clump_density 的格子上。
float cell_hash(vec2 cell) {
	return fract(sin(dot(cell, vec2(127.1, 311.7))) * 43758.5453);
}

// 连续值噪声:积水/湿度用,避免逐格哈希产生方块状水洼。
float vnoise(vec2 p) {
	vec2 i = floor(p);
	vec2 f = fract(p);
	f = f * f * (3.0 - 2.0 * f);
	float a = cell_hash(i);
	float b = cell_hash(i + vec2(1.0, 0.0));
	float c = cell_hash(i + vec2(0.0, 1.0));
	float d = cell_hash(i + vec2(1.0, 1.0));
	return mix(mix(a, b, f.x), mix(c, d, f.x), f.y);
}

vec3 srgb_to_lin(vec3 c) {
	return mix(c / 12.92, pow((c + 0.055) / 1.055, vec3(2.4)), step(vec3(0.04045), c));
}

vec3 lin_to_srgb(vec3 c) {
	return mix(c * 12.92, 1.055 * pow(c, vec3(1.0 / 2.4)) - 0.055, step(vec3(0.0031308), c));
}

vec4 water_color(vec2 cell, vec2 sub, float h) {
	vec3 deep = vec3(0.07, 0.28, 0.48);
	vec3 shallow = vec3(0.16, 0.52, 0.70);
	float wave = 0.5 + 0.5 * sin((cell.x + cell.y) * 0.9 + TIME * (1.8 + 1.6 * wind) + h * 6.283);
	wave += 0.18 * storm * sin(cell.x * 2.1 - TIME * 3.2 + cell.y * 0.7);
	float chop = 0.5 + 0.5 * sin(cell.x * 1.7 - cell.y * 1.3 + TIME * (2.0 + 2.5 * storm));
	vec3 wc = mix(deep, shallow, clamp(wave * 0.55 + 0.10 + chop * 0.10 * storm, 0.0, 1.0));

	// 晴天只有水波流动,不画扩散圆环;雨滴落水环仅在降雨时出现。
	// 雨越小,只有越少的水面格出现雨环。
	if (rain > 0.01) {
		// 参与格比例 = rain²:小雨(0.35)约 12% 水面格,大雨/风暴才铺满。
		float active = step(fract(h * 7.31 + 0.17), rain * rain);
		if (active > 0.5) {
			vec2 rc = vec2(fract(h * 31.0), fract(h * 17.0));
			float rp = fract(TIME * (1.0 + rain * 0.8) + h * 5.0);
			float rd = length(sub - rc);
			float strength = 0.35 + 0.65 * rain;
			wc += vec3(0.32, 0.38, 0.42) * smoothstep(0.035, 0.0, abs(rd - rp * 0.28)) * (1.0 - rp) * strength;
		}
	}
	// 太阳碎金 + 天光(技术设计 12 §11):纯解析,不采样屏幕纹理。
	vec2 sd = normalize(sun_dir + vec2(0.0001));
	vec2 ripple = vec2(cos(TIME * 1.1 + cell.x * 0.9 + cell.y * 0.3),
	                   sin(TIME * 1.7 + cell.y * 1.1 + cell.x * 0.5));
	float glint = pow(max(0.0, dot(ripple, sd) * 0.5 + 0.5), 32.0);
	wc += sun_color * glint * sun_glint;
	wc = mix(wc, sky_color, 0.10);
	return vec4(wc, 1.0);
}
void fragment() {
	vec2 cell_uv = UV * cells_per_chunk;
	vec2 cell = floor(cell_uv);
	vec2 sub = fract(cell_uv);
	// 草丛/花朵的轻微风摆:只在采样点缀瓦片时偏移 UV,地面底色保持稳定。
	vec2 sway_sub = sub;
	sway_sub.x += sin(TIME * 2.2 + cell.x * 1.7 + cell.y * 0.9) * wind * 0.035 * (1.0 - sub.y);

	// 群系(每格):选当前格的地面底色与点缀集。
	float biome_f = texture(biome_tex, (cell + 0.5) / cells_per_chunk).r * 255.0;
	int biome = clamp(int(biome_f + 0.5), 0, 15);
	int ground = style_tile[biome];
	int clump_start = style_clump[biome];
	int clump_count = style_count[biome];

	// 编辑掩码按格采样(硬边,不参与融合;ADR-0011)。
	float edit = texture(edit_tex, (cell + 0.5) / cells_per_chunk).r * 255.0;
	float variant = mod(cell.x * 7.0 + cell.y * 13.0, 2.0);
	int v = int(variant);
	float h = cell_hash(cell + chunk_cell_origin);

	float water = texture(water_tex, (cell + 0.5) / cells_per_chunk).r * 255.0;
	bool is_water = water > 0.5 && edit < 0.5;
	float sand = texture(sand_tex, (cell + 0.5) / cells_per_chunk).r * 255.0;
	bool is_sand = sand > 0.5 && !is_water && edit < 0.5;

	if (is_water) {
		COLOR = water_color(cell, sub, h);
	} else if (is_sand) {
		// 沙滩过渡:底色固定用沙漠地面瓦片(23/24 是透明底草丛,不能当底色);
		// 稀疏叠一层矮草,避免整片沙子过于单调。
		vec4 sand_color = sample_tile(SAND_TILE, sub);
		if (h < 0.08) {
			int sand_clump = SAND_TILE + 1 + clamp(int(floor(h / 0.08 * 2.0)), 0, 1);
			vec4 c = sample_tile(sand_clump, sway_sub);
			sand_color = mix(sand_color, c, c.a);
		}
		COLOR = sand_color;
	} else if (edit > 9.5) {
		// 村庄任务板(透明底叠在地面之上)。
		COLOR = overlay_prop(ground, QUEST_BOARD_TILE, sub);
	} else if (edit > 8.5) {
		// 工作台(透明底叠在地面之上)。
		COLOR = overlay_prop(ground, WORKBENCH_TILE, sub);
	} else if (edit > 7.5) {
		// 木栅栏(可通行阴影留在地面之上):透明底叠在地面。
		COLOR = overlay_prop(ground, FENCE_TILE, sub);
	} else if (edit > 6.5) {
		// 床:透明底叠在地面。
		COLOR = overlay_prop(ground, BED_TILE, sub);
	} else if (edit > 5.5) {
		// 火把:透明底叠在地面。
		COLOR = overlay_prop(ground, TORCH_TILE, sub);
	} else if (edit > 4.5) {
		// 耕地(N-015b):状态瓦片由 FarmTileLogic 预计算(干/湿/播种/幼苗/成熟)。
		// 0 = 状态纹理尚未就绪(旧存档/首帧),回退到雨天干湿二态。
		int farm_tile = int(texture(farm_tex, (cell + 0.5) / cells_per_chunk).r * 255.0 + 0.5);
		if (farm_tile >= 41 && farm_tile <= 47) {
			COLOR = sample_tile(farm_tile, sub);
		} else {
			COLOR = sample_tile(rain > 0.25 ? FARMLAND_WET_TILE : FARMLAND_TILE, sub);
		}
	} else if (edit > 3.5) {
		// 清除格(自然基底为石地:山地矿脉/巨岩被采空):按石地硬边绘制。
		COLOR = v < 1 ? sample_tile(STONE_TILE, sub) : sample_tile(STONE_TILE + 1, sub);
	} else if (edit > 2.5) {
		// 清除格(自然基底为草地):按当前群系的地面硬边绘制。
		COLOR = sample_tile(ground, sub);
	} else if (edit > 1.5) {
		// 玩家放置的石块(石砖):硬边。
		COLOR = v < 1 ? sample_tile(STONE_TILE, sub) : sample_tile(STONE_TILE + 1, sub);
	} else if (edit > 0.5) {
		// 玩家铺设的木地板:硬边。
		COLOR = sample_tile(WOOD_TILE, sub);
	} else if (mixed < 0.5) {
		// 同质区块:不做 SDF,直接平铺(性能优化)。
		if (uniform_type > 1.5) {
			COLOR = v < 1 ? sample_tile(ROCK_TILE, sub) : sample_tile(ROCK_TILE + 1, sub);
		} else {
			vec4 ground_color = sample_tile(ground, sub);
			if (clump_count > 0 && h < clump_density) {
				int variant_idx = clamp(int(floor(h / clump_density * float(clump_count))), 0, clump_count - 1);
				vec4 c = sample_tile(clump_start + variant_idx, sway_sub);
				ground_color = mix(ground_color, c, c.a);
			}
			COLOR = ground_color;
		}
	} else {
		// 自然地形:R-128 为有符号距离,正=草侧,负=石侧。
		vec4 sdf = texture(sdf_tex, UV);
		float signed_px = sdf.r * 255.0 - 128.0;
		float w = smoothstep(-blend_px, blend_px, signed_px);
		vec4 ground_color = sample_tile(ground, sub);
		// 群系点缀:按世界格哈希稀疏叠加,只出现在草侧(乘 w 随边界淡出)。
		if (clump_count > 0 && h < clump_density) {
			int variant_idx = clamp(int(floor(h / clump_density * float(clump_count))), 0, clump_count - 1);
			vec4 c = sample_tile(clump_start + variant_idx, sway_sub);
			ground_color = mix(ground_color, c, c.a * w);
		}
		// 天然石区不可通行,用岩壁块(而非鹅卵石地板),避免看起来像可走的地面。
		vec4 stone = v < 1 ? sample_tile(ROCK_TILE, sub) : sample_tile(ROCK_TILE + 1, sub);
		COLOR = mix(stone, ground_color, w);
	}

	// 雨天湿地/积水:湿度由 WeatherStage 累积,雨停后渐渐晾干。
	if (!is_water && wetness > 0.01) {
		float wet_k = clamp(wetness, 0.0, 1.0);
		// 整体湿地面:压暗、轻微提高对比,再叠天空/太阳解析反光。
		float luma = dot(COLOR.rgb, vec3(0.299, 0.587, 0.114));
		COLOR.rgb = mix(COLOR.rgb, COLOR.rgb * (0.72 + 0.28 * luma), wet_k * 0.30);
		COLOR.rgb *= 1.0 - 0.10 * wet_k;
		vec2 vd = normalize(sub - vec2(0.5) + vec2(0.001));
		float sheen = pow(max(0.0, dot(vd, normalize(vec2(0.45, 0.89)))), 10.0);
		COLOR.rgb += (sky_color * 0.30 + sun_color * 0.20) * sheen * wet_k * 0.55;

		// 低洼积水格:反射天空与太阳,雨滴涟漪叠加。
		vec2 wp = cell + sub;
		float pn = vnoise(wp * 0.22 + vec2(17.0, 9.0)) + h * 0.05;
		float p = smoothstep(0.56, 0.76, pn);
		p *= smoothstep(0.18, 0.62, wet_k);
		if (p > 0.0) {
			float rp = fract(TIME * (0.6 + rain) + h * 3.0);
			float rd = length(sub - vec2(0.5));
			float ring = smoothstep(0.045, 0.0, abs(rd - rp * 0.36)) * (0.35 + 0.65 * rain);
			vec3 refl = sky_color * (0.55 + 0.10 * sin(TIME * 1.3 + h * 6.283))
				+ sun_color * (0.12 + 0.18 * ring * rain);
			COLOR.rgb = mix(COLOR.rgb, refl, p * (0.30 + 0.40 * wet_k));
			COLOR.rgb += vec3(0.10) * ring * p * rain;
		}
	}

	// 积雪:地面逐渐变白,边缘/草隙较薄,偶有雪面闪光。
	if (!is_water && snow_cover > 0.01) {
		float s = clamp(snow_cover * (0.72 + 0.28 * h), 0.0, 1.0);
		COLOR.rgb = mix(COLOR.rgb, vec3(0.93, 0.95, 1.0), s * 0.78);
		float sparkle = step(0.992, h);
		COLOR.rgb += vec3(0.18) * sparkle * s;
	}

	// 选法线/预烘焙光所用的瓦片:与上面的绘制分支一一对应(顺序与条件不可换)。
	int light_tile = ground;
	if (is_sand) {
		light_tile = SAND_TILE;
	} else if (edit > 5.5) {
		light_tile = ground;                        // 火把/床/栅栏:地面底色
	} else if (edit > 4.5) {
		int farm_lit = int(texture(farm_tex, (cell + 0.5) / cells_per_chunk).r * 255.0 + 0.5);
		if (farm_lit >= 41 && farm_lit <= 47) {
			light_tile = farm_lit;
		} else {
			light_tile = rain > 0.25 ? FARMLAND_WET_TILE : FARMLAND_TILE;
		}
	} else if (edit > 3.5) {
		light_tile = STONE_TILE;
	} else if (edit > 2.5) {
		light_tile = ground;
	} else if (edit > 1.5) {
		light_tile = STONE_TILE;
	} else if (edit > 0.5) {
		light_tile = WOOD_TILE;
	} else if (mixed < 0.5) {
		if (uniform_type > 1.5) {
			light_tile = ROCK_TILE;
		} else if (clump_count > 0 && h < clump_density) {
			int clump_idx = clamp(int(floor(h / clump_density * float(clump_count))), 0, clump_count - 1);
			light_tile = clump_start + clump_idx;
		}
	} else {
		vec4 sdf_l = texture(sdf_tex, UV);
		light_tile = (sdf_l.r * 255.0 - 128.0) > 0.0 ? ground : ROCK_TILE;
	}

	// 法线 + 预烘焙光(技术设计 12 §7.2):只对未编辑的地面生效,
	// 水面/玩家放置物保持平坦,避免把方块 UI 也打上光照。
	if (!is_water && edit < 0.5) {
		vec4 nr = tile_rect[light_tile];
		vec3 raw = texture(normal_atlas, nr.xy + sub * nr.zw).rgb * 2.0 - 1.0;
		raw.xy *= normal_strength;
		vec3 nrm = normalize(vec3(raw.xy, max(raw.z, 0.05)));
		NORMAL = nrm;

		vec4 pl = painted_tile[light_tile];
		vec2 dir = pl.rg * 2.0 - 1.0;
		float atten = clamp(0.25 + dot(dir, nrm.xy) * pl.b, 0.05, 1.0);
		vec3 lin = srgb_to_lin(COLOR.rgb);
		lin = mix(lin, lin / atten, delight_strength * pl.a);
		COLOR.rgb = lin_to_srgb(clamp(lin, vec3(0.0), vec3(1.0)));
	} else {
		NORMAL = vec3(0.0, 0.0, 1.0);
	}
}
