#[compute]
#version 450

// 种子 → 归一化距离场(r = 到最近实心点的距离 / 对角线长度)。
layout(local_size_x = 16, local_size_y = 16) in;

layout(set = 0, binding = 0, rgba16f) uniform readonly image2D seed_in;
layout(set = 0, binding = 1, rgba16f) uniform writeonly image2D dist_out;

void main() {
	ivec2 p = ivec2(gl_GlobalInvocationID.xy);
	ivec2 sz = imageSize(dist_out);
	if (p.x >= sz.x || p.y >= sz.y) {
		return;
	}
	vec4 s = imageLoad(seed_in, p);
	float d = 1.0;
	if (s.a > 0.5) {
		// 必须从**格中心**量:seed 存的是 (p+0.5)/sz,从格角量会让实心格自己也有 0.707 的距离。
		d = length(s.xy * vec2(sz) - (vec2(p) + 0.5)) / length(vec2(sz));
	}
	imageStore(dist_out, p, vec4(d, d, d, 1.0));
}
