#version 150
in vec3 position;
in vec3 normal;
in vec4 color;
in vec2 uv;
uniform mat4 transform;
uniform mat4 normalTransform;
uniform vec4 tint;
uniform vec4 light;
uniform vec4 parameters;
out vec4 vColor;
out vec2 vUv;
void main() {
    vec4 p = transform * vec4(position, 1.0);
    p.z = 2.0 * p.z - p.w;
    gl_Position = p;
    vec3 n = mat3(normalTransform) * normal;
    float diffuse = length(n) > 0.0 ? max(dot(normalize(n), light.xyz), 0.0) : 0.0;
    float lighting = parameters.x + (1.0 - parameters.x) * diffuse * light.w;
    vColor = color * tint * vec4(vec3(lighting), 1.0);
    vUv = uv;
}
