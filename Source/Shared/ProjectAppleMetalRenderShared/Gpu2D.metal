#include <metal_stdlib>
using namespace metal;
float3 linearSrgb(float3 value) {
    return select(pow(max((value+.055f)/1.055f,0.0f),float3(2.4f)),value/12.92f,value<=.04045f);
}
float4 linearPremultiplied(float4 color) {
    return color.a>0 ? float4(linearSrgb(color.rgb/color.a)*color.a,color.a) : float4(0);
}
// Packed float arrays keep the ABI identical to C# without float3/struct padding.
struct Out {
    float4 position [[position]];
    float2 local, world, uv;
    float4 shape [[flat]], ink [[flat]], clip [[flat]];
    uint kind [[flat]];
};
vertex Out drawingVertex(uint id [[vertex_id]], const device float* v [[buffer(0)]], constant float* u [[buffer(1)]]) {
    uint i=id*19; Out o;
    o.world=float2(v[i],v[i+1]); o.local=float2(v[i+2],v[i+3]);
    o.shape=float4(v[i+4],v[i+5],v[i+6],v[i+7]); o.ink=float4(v[i+8],v[i+9],v[i+10],v[i+11]);
    o.uv=float2(v[i+12],v[i+13]); o.clip=float4(v[i+14],v[i+15],v[i+16],v[i+17]); o.kind=uint(v[i+18]);
    o.position=float4((o.world-float2(u[2],u[3]))/float2(u[0],u[1])*float2(2,-2)+float2(-1,1),0,1); return o;
}
// Standard GradientSpreadMethod in u[17]: 0 pad, 1 reflect, 2 repeat.
float spreadT(float t, float m) { if (m > 1.5f) return fract(t); if (m > 0.5f) return 1.0f - fabs(fmod(fabs(t), 2.0f) - 1.0f); return clamp(t, 0.0f, 1.0f); }
float4 gradientColor(float t, constant float* u) {
    float4 c=float4(u[20],u[21],u[22],u[23]);
    for(uint i=1;i<64;i++) {
        if(i>=uint(u[10])) break;
        float4 next=float4(u[20+i*4],u[21+i*4],u[22+i*4],u[23+i*4]);
        if(t<u[276+i]) { float span=u[276+i]-u[275+i]; return mix(c,next,span>0?clamp((t-u[275+i])/span,0.0f,1.0f):1.0f); } c=next;
    } return c;
}
inline float4 shadeDrawing(Out o, constant float* u, texture2d<float> image, texture2d<float> mask, sampler sampling, sampler linear) {
    if(o.world.x<o.clip.x||o.world.y<o.clip.y||o.world.x>=o.clip.z||o.world.y>=o.clip.w) discard_fragment();
    float coverage=1; float4 c=float4((u[340]!=0?linearSrgb(o.ink.rgb):o.ink.rgb)*o.ink.a,o.ink.a);
    if(o.kind==0||o.kind==1||o.kind==4) {
        float d;
        if(o.kind==1) { float2 r=max(o.shape.xy*.5f,float2(.00001f)); d=(length((o.local-r)/r)-1)*min(r.x,r.y); }
        else { float2 q=abs(o.local-o.shape.xy*.5f)-(o.shape.xy*.5f-o.shape.z); d=length(max(q,0.0f))+min(max(q.x,q.y),0.0f)-o.shape.z; }
        if(o.kind==4) d=abs(d)-o.shape.w*.5f;
        if (o.kind==0 && o.shape.z==0) {
            // Differentiate the axes separately. At a square corner fwidth(max(x,y))
            // counts both edges and incorrectly attenuates pixel-aligned fills.
            float2 edge=min(o.local,o.shape.xy-o.local);
            float2 amount=saturate(.5f+edge/max(fwidth(o.local),float2(.00001f)));
            coverage=amount.x*amount.y;
        } else coverage=clamp(.5f-d/max(fwidth(d),.00001f),0.0f,1.0f);
    } else if(o.kind==7) {
        coverage=image.sample(sampling,o.uv).a;
    } else if(o.kind==2||o.kind==6) {
        float4 pixel=image.sample(sampling,o.uv);
        c=(u[340]!=0&&u[341]==0?linearPremultiplied(pixel):pixel)*c;
    } else if(o.kind==3) {
        float2 start=float2(u[11],u[12]),end=float2(u[13],u[14]); float t;
        if(u[9]==1) { float2 axis=end-start; t=dot(o.local-start,axis)/max(dot(axis,axis),.00001f); }
        else { float2 r=float2(u[15],u[16]); float2 v=(o.local-start)/r,origin=(end-start)/r,ray=v-origin;
            float a=dot(ray,ray),b=dot(origin,ray),cc=dot(origin,origin)-1;
            t=a<.00000001f?0:1/max((-b+sqrt(max(b*b-a*cc,0.0f)))/a,.00001f); }
        c=gradientColor(spreadT(t,u[17]),u);
        if(u[340]!=0) c=linearPremultiplied(c);
    }
    if(u[4]!=0) { float2 q=(o.world-float2(u[5],u[6]))/float2(u[7],u[8]);
        if(any(q<0.0f)||any(q>=1.0f)) discard_fragment(); coverage*=mask.sample(linear,q).r; }
    return c*coverage;
}
fragment float4 drawingFragment(Out o [[stage_in]], constant float* u [[buffer(1)]], texture2d<float> image [[texture(0)]], texture2d<float> mask [[texture(1)]], sampler sampling [[sampler(0)]], sampler linear [[sampler(1)]]) {
    return shadeDrawing(o,u,image,mask,sampling,linear);
}
fragment float4 coverageFragment(Out o [[stage_in]], constant float* u [[buffer(1)]], texture2d<float> image [[texture(0)]], texture2d<float> mask [[texture(1)]], sampler sampling [[sampler(0)]], sampler linear [[sampler(1)]]) {
    // Keep fragment alpha for source-over blending. Only the red channel is stored.
    return float4(shadeDrawing(o,u,image,mask,sampling,linear).a);
}
struct StencilOut { float4 position [[position]]; };
vertex StencilOut stencilVertex(uint id [[vertex_id]], const device float* v [[buffer(0)]], constant float* u [[buffer(1)]]) {
    StencilOut o; o.position=float4((float2(v[id*2],v[id*2+1])-float2(u[2],u[3]))/float2(u[0],u[1])*float2(2,-2)+float2(-1,1),0,1); return o;
}
fragment float4 stencilFragment() { return float4(1); }
struct FilterOut { float4 position [[position]]; float2 uv; };
vertex FilterOut filterVertex(uint id [[vertex_id]]) {
    const float2 p[6]={float2(-1,-1),float2(1,-1),float2(-1,1),float2(-1,1),float2(1,-1),float2(1,1)};
    FilterOut o; o.position=float4(p[id],0,1); o.uv=p[id]*float2(.5f,-.5f)+.5f; return o;
}
float3 encodeSrgb(float3 c) {
    return select(1.055f*pow(max(c,0.0f),float3(1.0f/2.4f))-.055f,12.92f*c,c<=.0031308f);
}
float4 colorFilter(float4 p, constant float* u) {
    float4 c = p.a>0 ? float4(p.rgb/p.a,p.a) : float4(0);
    bool extended = u[1]!=0;
    bool linear = u[2]!=0;
    float4 result;
    if (u[3]!=0) {
        // The reference tables already include the sRGB decode/encode pair.
        if (extended) c.rgb=encodeSrgb(c.rgb);
        uint4 k=uint4(round(saturate(c)*255.0f));
        constant uchar* t=reinterpret_cast<constant uchar*>(u+4);
        result=float4(t[k.r],t[256+k.g],t[512+k.b],t[768+k.a])/255.0f;
        if (extended) result.rgb=linearSrgb(result.rgb);
    } else {
        if (extended!=linear) c.rgb=linear ? linearSrgb(c.rgb) : encodeSrgb(c.rgb);
        for (int row=0;row<4;row++) {
            constant float* m=u+4+row*5;
            result[row]=saturate(dot(c,float4(m[0],m[1],m[2],m[3]))+m[4]);
        }
        if (extended!=linear) result.rgb=extended ? linearSrgb(result.rgb) : encodeSrgb(result.rgb);
    }
    return float4(result.rgb*result.a,result.a);
}
fragment float4 filterFragment(FilterOut o [[stage_in]], constant float* u [[buffer(1)]], texture2d<float> image [[texture(0)]], sampler sampling [[sampler(0)]]) {
    if (u[0]<0) return colorFilter(image.sample(sampling,o.uv),u);
    float sigma=u[0]; int radius=int(ceil(sigma*3)); float4 result=0; float total=0;
    for(int i=-96;i<=96;i++) { if(abs(i)>radius) continue;
        float weight=sigma==0?1:exp(-float(i*i)/(2*sigma*sigma)); float2 q=o.uv-float2(u[3],u[4])+float2(u[1],u[2])*float(i);
        result+=(any(q<0.0f)||any(q>1.0f)?float4(0):image.sample(sampling,q))*weight; total+=weight; }
    result/=max(total,.00001f); float4 tint=float4(u[6],u[7],u[8],u[9]);
    return u[5]!=0?float4((u[10]!=0?linearSrgb(tint.rgb):tint.rgb)*tint.a,tint.a)*result.a:result;
}
// 3D projection: the destination pixel (target area + uv) maps back through the inverse device homography into the layer.
// u: [0,1] area origin, [2,3] area size, [4..12] inverse rows, [13..15] forward w row, [16..19] source rectangle.
fragment float4 projectionFragment(FilterOut o [[stage_in]], constant float* u [[buffer(1)]], texture2d<float> image [[texture(0)]], sampler sampling [[sampler(0)]]) {
    float3 v=float3(float2(u[0],u[1])+o.uv*float2(u[2],u[3]),1);
    float3 q=float3(dot(float3(u[4],u[5],u[6]),v),dot(float3(u[7],u[8],u[9]),v),dot(float3(u[10],u[11],u[12]),v));
    if(abs(q.z)<1e-12f) discard_fragment();
    float2 sp=q.xy/q.z;
    if(dot(float3(u[13],u[14],u[15]),float3(sp,1))<=1e-7f) discard_fragment();
    float2 uv=(sp-float2(u[16],u[17]))/float2(u[18],u[19]);
    if(any(uv<0.0f)||any(uv>1.0f)) discard_fragment();
    return image.sample(sampling,uv);
}
