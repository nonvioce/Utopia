#[compute]
# version 450

// 辐射级联 v3(技术设计 12 §6.2):两级**区间**级联 + 逃逸注入。
// 细级(scale=1,96×54)只追 [0, max_cells] 近场;粗级(scale=2,48×27)
// 追 [max_cells, 2·max_cells] 远场。细级射线逃逸时把粗级结果 merge 进来,
// 因此近场/远场不会重复计能(旧版两级追同一区间,再乘 0.5)。
//
// 射线逃逸不能返回 0:细级逃逸补粗级远场,粗级逃逸返回天空;
// 只有近场/远场都逃逸才看到天空,否则太阳永远不产生软阴影。

layout(local_size_x = 16, local_size_y = 16) in;

layout(set = 0, binding = 0, rgba16f) uniform readonly image2D distance_in;
layout(set = 0, binding = 1, rgba8) uniform readonly image2D emissive_in;
layout(set = 0, binding = 2, rgba8) uniform readonly image2D albedo_in;
layout(set = 0, binding = 3, rgba16f) uniform writeonly image2D light_out;
// 粗级联结果,只给细级这一个 pass 采样;粗级 pass 自己绑 1×1 哑纹理(见 RcHost)。
layout(set = 0, binding = 4) uniform sampler2D coarse_tex;

const int RAY_COUNT = 64;
const int MAX_STEPS = 64;
const float TAU = 6.2831853;
// 距离场存的是"到最近实心格中心"的距离;格半宽 0.5,所以 0.5 是格的
// 内切圆半径。旧值 0.4 会让射线从格角漏过去。
const float HIT_RADIUS = 0.5;
// 太阳按有限角直径采样:5 条阴影射线横跨 ±0.04 rad(约 2.3°),
// 远处半影约 1.6 格、近处接触阴影仍锐利(contact hardening)。
const int SUN_RAYS = 5;
const float SUN_ANGULAR_RADIUS = 0.04;

layout(push_constant, std430) uniform Params {
	vec4 p0;   // size.xy, max_cells(细级射程), sky_energy
	vec4 p1;   // sun_dir.xy, sun_cos, sun_energy
	vec4 p2;   // sun_color.rgb, pad
	vec4 p3;   // sky_color.rgb, pad
	vec4 p4;   // merge(0/1), scale(1/2), fine_size.xy
	vec4 p5;   // interval_start, interval_end, merge_weight, pad
} pc;

ivec2 g_size;     // 本级输出尺寸(粗级 = 一半)
ivec2 g_fine;     // 细级尺寸 = 世界采样坐标的边界
vec2 g_size_f;

// 注意:世界坐标(距离图/自发光/albedo)一律是**细级**格坐标,
// 粗级 pass 的探针位置在 (2p+1),所以边界要用 g_fine 而不是 g_size。
bool inside(ivec2 p) {
	return p.x >= 0 && p.y >= 0 && p.x < g_fine.x && p.y < g_fine.y;
}

// 到最近实心格的距离(格单位)。距离图按**细级**对角线归一化,
// 粗级 pass 的 g_size 只有一半,所以细级尺寸走 push constant。
float sdf_cells(vec2 cell) {
	ivec2 p = ivec2(floor(cell));
	if (!inside(p)) {
		return 1e9;
	}
	float d = imageLoad(distance_in, p).r;
	return d * length(pc.p4.zw);
}

vec3 emissive_at(vec2 cell) {
	ivec2 p = ivec2(floor(cell));
	if (!inside(p)) {
		return vec3(0.0);
	}
	return imageLoad(emissive_in, p).rgb;
}

vec3 albedo_at(vec2 cell) {
	ivec2 p = ivec2(floor(cell));
	if (!inside(p)) {
		return vec3(0.0);
	}
	return imageLoad(albedo_in, p).rgb;
}

// 粗级在远场区间逃逸时看到天空;细级逃逸由粗级补齐,不在这里加。
vec3 escape_radiance() {
	return pc.p3.rgb * pc.p0.w;
}

// 朝太阳方向打一条遮挡测试:被挡住 = 0,到达射程 = 1。
// 步数耗尽按"被挡住"处理(旧版返回 1,密林里会从薄墙漏光)。
float shadow_ray(vec2 origin, vec2 dir) {
	float max_cells = pc.p0.z;
	float t = 0.5;
	for (int i = 0; i < MAX_STEPS; i++) {
		vec2 pos = origin + dir * t;
		float d = sdf_cells(pos);
		if (d < HIT_RADIUS) {
			return 0.0;
		}
		t += max(d, 0.4);
		if (t > max_cells) {
			return 1.0;
		}
	}
	return 0.0;
}

// 太阳是有限角直径的面光源:多打几条射线取平均,得到随距离变宽的半影。
// 只用一个方向会让影子边缘永远是一格宽的硬阶梯。
float sun_visibility(vec2 origin) {
	vec2 dir = normalize(pc.p1.xy + vec2(1e-6, 0.0));
	float vis = 0.0;
	for (int i = 0; i < SUN_RAYS; i++) {
		// 5 条射线覆盖 ±SUN_ANGULAR_RADIUS(0、±1/4、±1/2 的对称偏移)。
		float a = (float(i) / float(SUN_RAYS - 1) - 0.5) * (2.0 * SUN_ANGULAR_RADIUS);
		vec2 rdir = vec2(dir.x * cos(a) - dir.y * sin(a),
			dir.x * sin(a) + dir.y * cos(a));
		vis += shadow_ray(origin, rdir);
	}
	return vis / float(SUN_RAYS);
}

// 从 origin 沿 dir 追区间 [t_start, t_end]。
// 返回 (radiance, transmittance):transmittance=1 表示射线逃逸,0 表示命中。
// 粗级只追远场 [max_cells, 2·max_cells];近场的透射率由细级射线的 a 通道提供,
// 细级逃逸(=近场无遮挡)时才有资格 merge 粗级——这正是 RC 的
// L[0,b] = L[0,a] + β[0,a]·L[a,b],所以粗级不必重追近场。
vec4 trace_interval(vec2 origin, vec2 dir, float t_start, float t_end) {
	// 粗级探针可能落在树/墙里;此时远场被自身挡住,返回 0 而不是树皮颜色。
	if (t_start > 0.0 && sdf_cells(origin) < HIT_RADIUS) {
		return vec4(0.0, 0.0, 0.0, 0.0);
	}
	float t = max(t_start, 0.0) + 0.5;
	for (int i = 0; i < MAX_STEPS; i++) {
		vec2 pos = origin + dir * t;
		float d = sdf_cells(pos);
		if (d < HIT_RADIUS) {
			// 命中表面:自发光 + 极弱的环境反射(albedo 由合成层再乘,不在这里重复)
			vec3 e = emissive_at(pos);
			vec3 a = albedo_at(pos);
			return vec4(e + a * pc.p3.rgb * pc.p0.w * 0.25, 0.0);
		}
		t += max(d, 0.4);
		if (t > t_end) {
			return vec4(0.0, 0.0, 0.0, 1.0);
		}
	}
	// 步数耗尽 = 没走到区间末尾,不能当成"看到天空"。
	return vec4(0.0, 0.0, 0.0, 0.0);
}

void main() {
	ivec2 p = ivec2(gl_GlobalInvocationID.xy);
	g_size = imageSize(light_out);
	g_size_f = vec2(g_size);
	g_fine = ivec2(pc.p4.zw);
	if (p.x >= g_size.x || p.y >= g_size.y) {
		return;
	}

	// scale=2 时探针落在细级格坐标 (2p+1, 2q+1),和距离图共用一套坐标。
	vec2 origin = (vec2(p) + 0.5) * pc.p4.y;
	// 每探针旋转一个固定相位,减轻 64 条射线的规则条纹。
	float phase = fract(sin(dot(origin, vec2(12.9898, 78.233))) * 43758.5453) * TAU;

	vec3 sum = vec3(0.0);
	for (int i = 0; i < RAY_COUNT; i++) {
		float a = phase + TAU * (float(i) + 0.5) / float(RAY_COUNT);
		vec2 dir = vec2(cos(a), sin(a));
		vec4 hit = trace_interval(origin, dir, pc.p5.x, pc.p5.y);
		sum += hit.rgb;
		if (hit.a > 0.5) {
			if (pc.p4.x > 0.5) {
				// 细级逃逸:补上远场区间(粗级)的辐射。
				vec2 uv = (vec2(p) + 0.5) / g_size_f;
				sum += texture(coarse_tex, uv).rgb * pc.p5.z;
			} else {
				// 粗级在远场区间逃逸:看到天空。
				sum += escape_radiance();
			}
		}
	}
	vec3 total = sum / float(RAY_COUNT);
	if (pc.p4.x > 0.5) {
		// 直射太阳单独用阴影射线判可见性(rgba8 自发光缓冲里不放太阳)。
		total += pc.p2.rgb * pc.p1.w * sun_visibility(origin);
	}
	imageStore(light_out, p, vec4(total, 1.0));
}
