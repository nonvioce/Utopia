#[compute]
#version 450

// 16F 拷贝:调试可视化/最终输出用。
layout(local_size_x = 16, local_size_y = 16) in;

layout(set = 0, binding = 0, rgba16f) uniform readonly image2D src;
layout(set = 0, binding = 1, rgba16f) uniform writeonly image2D dst;

void main() {
	ivec2 p = ivec2(gl_GlobalInvocationID.xy);
	ivec2 sz = imageSize(dst);
	if (p.x >= sz.x || p.y >= sz.y) {
		return;
	}
	imageStore(dst, p, imageLoad(src, p));
}
