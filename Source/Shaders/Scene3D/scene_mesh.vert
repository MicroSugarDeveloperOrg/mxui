#version 450
layout(location = 0) in vec3 position;
layout(location = 1) in vec3 normal;
layout(location = 2) in vec4 color;
layout(location = 3) in vec2 uv;

struct LightData {
    vec4 posDir;
    vec4 colorInt;
    vec4 spotRange;
    vec4 coneFlags;
};

layout(set = 0, binding = 0, std140) uniform SceneFrame {
    mat4 viewProjection;
    vec4 cameraPos;
    vec4 ambientSky;
    vec4 ambientGround;
    vec4 counts;
    vec4 clipPlanes[6];
    LightData lights[4];
} frame;

layout(set = 0, binding = 1, std140) uniform SceneDraw {
    mat4 world;
    mat4 normalTransform;
    vec4 tint;
    vec4 pbrParams;
    vec4 emissiveBlend;
} draw;

layout(location = 0) out vec3 vWorldPos;
layout(location = 1) out vec3 vNormal;
layout(location = 2) out vec4 vColor;
layout(location = 3) out vec2 vUv;

void main() {
    vec4 wp = draw.world * vec4(position, 1.0);
    vWorldPos = wp.xyz;
    vec4 p = frame.viewProjection * wp;
    p.y = -p.y; // Framework camera: Y up, Z in [0,1]. Vulkan viewport: Y down.
    gl_Position = p;
    vNormal = (draw.normalTransform * vec4(normal, 0.0)).xyz;
    vColor = color * draw.tint;
    vUv = uv;
}
