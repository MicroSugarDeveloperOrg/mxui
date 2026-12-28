#version 150
in vec4 vColor;
in vec2 vUv;
uniform sampler2D image;
uniform vec4 parameters;
out vec4 result;
void main() {
    vec4 c = texture(image, vUv) * vColor;
    if (c.a < parameters.y) discard;
    float alpha = parameters.z > 0.5 ? clamp(c.a, 0.0, 1.0) : 1.0;
    result = vec4(c.rgb * alpha, alpha);
}
