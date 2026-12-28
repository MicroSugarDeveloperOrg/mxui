#version 450
layout(location = 0) in vec3 vWorldPos;
layout(location = 1) in vec4 vColor;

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

layout(location = 0) out vec4 outputColor;

void main() {
    int clipCount = int(frame.counts.x + 0.5);
    for (int i = 0; i < 6; i++) {
        if (i < clipCount && dot(frame.clipPlanes[i].xyz, vWorldPos) + frame.clipPlanes[i].w < 0.0)
            discard;
    }
    float a = clamp(vColor.a, 0.0, 1.0);
    outputColor = vec4(vColor.rgb * a, a);
}
