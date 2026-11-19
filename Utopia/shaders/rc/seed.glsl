#[compute]
#version 450

// JFA 种子:实心格写自身 UV,空格写 0(alpha=0 表示未使用)。
layout(local_size_x = 16, local_size_y = 16) in;

layout(set = 0, binding = 0, rgba8) uniform readonly image2D occluder_in;
layout(set = 0, binding = 1, rgba16f) uniform writeonly image2D seed_out;

void main() {
	ivec2 p = ivec2(gl_GlobalInvocationID.xy);
	ivec2 sz = imageSize(seed_out);
	if (p.x >= sz.x || p.y >= sz.y) {
		return;
	}
	float solid = imageLoad(occluder_in, p).r;
	vec2 uv = (vec2(p) + 0.5) / vec2(sz);
	imageStore(seed_out, p, solid > 0.5 ? vec4(uv, 0.0, 1.0) : vec4(0.0));
}
