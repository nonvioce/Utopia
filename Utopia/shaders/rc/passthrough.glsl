#[compute]
#version 450

// 链路自检用:把 albeod 原样输出,并乘一个极小的扰动避免绑定被优化掉。
layout(local_size_x = 16, local_size_y = 16) in;

layout(set = 0, binding = 0, rgba8) uniform readonly image2D albedo_in;
layout(set = 0, binding = 1, rgba16f) uniform writeonly image2D out_image;

void main() {
	ivec2 p = ivec2(gl_GlobalInvocationID.xy);
	if (p.x >= imageSize(out_image).x || p.y >= imageSize(out_image).y) {
		return;
	}
	vec4 a = imageLoad(albedo_in, p);
	imageStore(out_image, p, mix(vec4(1.0), a, 0.001));
}
