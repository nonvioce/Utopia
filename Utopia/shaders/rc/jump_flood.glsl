#[compute]
#version 450

// 跳洪:9 邻域内找最近的实心点,step 逐次折半。ping-pong 由宿主负责。
layout(local_size_x = 16, local_size_y = 16) in;

layout(set = 0, binding = 0, rgba16f) uniform readonly image2D seed_in;
layout(set = 0, binding = 1, rgba16f) uniform writeonly image2D seed_out;

layout(push_constant, std430) uniform Params {
	int step;
} pc;

void main() {
	ivec2 p = ivec2(gl_GlobalInvocationID.xy);
	ivec2 sz = imageSize(seed_out);
	if (p.x >= sz.x || p.y >= sz.y) {
		return;
	}

	vec4 best = imageLoad(seed_in, p);
	float best_d = best.a > 0.5 ? length(best.xy * vec2(sz) - (vec2(p) + 0.5)) : 1e20;

	for (int dy = -1; dy <= 1; dy++) {
		for (int dx = -1; dx <= 1; dx++) {
			ivec2 q = p + ivec2(dx, dy) * pc.step;
			if (q.x < 0 || q.y < 0 || q.x >= sz.x || q.y >= sz.y) {
				continue;
			}
			vec4 s = imageLoad(seed_in, q);
			if (s.a < 0.5) {
				continue;
			}
			// 与 distance.glsl 同口径:从格中心量,否则传播与归一化不一致。
			float d = length(s.xy * vec2(sz) - (vec2(p) + 0.5));
			if (d < best_d) {
				best_d = d;
				best = s;
			}
		}
	}
	imageStore(seed_out, p, best);
}
