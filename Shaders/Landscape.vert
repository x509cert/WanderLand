#version 330
in vec3 vertexPosition;
in vec2 vertexTexCoord;
in vec3 vertexNormal;
in vec4 vertexColor;
uniform mat4 mvp;
#ifdef INSTANCED
in mat4 instanceTransform;
uniform vec4 tentFootprint;
uniform vec2 tentAxis;
uniform vec3 fire;
uniform float fireRadius;
#else
uniform mat4 matModel;
#endif
uniform float clock;
uniform float snow;
uniform int surface;
out vec3 world;
out vec3 normal;
out vec3 local;
out vec2 uv;
out vec4 tint;

void main() {
    uv = vertexTexCoord;
    tint = vertexColor;
    local = vertexPosition;
#ifdef INSTANCED
    vec4 p = instanceTransform * vec4(local, 1);
    normal = mat3(instanceTransform) * vertexNormal;
    if (uv.y < .25 || surface == 5) {
        float wind = sin(clock * 1.7 + dot(p.xz, vec2(.7, .46))) + .45 * sin(clock * 3.2 + p.z);
        p.x += wind * min(.09, max(0., local.y) * .12);
        if (surface == 5) {
            vec2 d = p.xz - tentFootprint.xy;
            vec2 groundsheet = abs(vec2(dot(d,tentAxis),dot(d,vec2(-tentAxis.y,tentAxis.x))));
            if (all(lessThan(groundsheet,tentFootprint.zw)) || distance(p.xz,fire.xz) < fireRadius)
                p.y -= 1.;
            p.y -= snow * .55;
        }
    }
    world = p.xyz;
    gl_Position = mvp * p;
#else
    world = (matModel * vec4(local, 1)).xyz;
    normal = mat3(matModel) * vertexNormal;
    gl_Position = mvp * vec4(local, 1);
#endif
}
