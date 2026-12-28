#if MXUI_GLES
namespace MicroSugar.Mxui.Rendering.OpenGLES;
#else
namespace MicroSugar.Mxui.Rendering.OpenGL;
#endif

// Desktop GLSL 330 and ES 300 profiles of the validated drawing programs.
// Embedded static source; the current native GL context compiles/links it once.
internal static class GlShaders
{
#if MXUI_GLES
    private const string Header = "#version 300 es\nprecision highp float;precision highp int;\n";
#else
    private const string Header = "#version 330 core\n";
#endif
    internal const string StencilVertex = Header + """

layout(location=0) in vec2 p;uniform vec2 resolution,origin;void main(){gl_Position=vec4((p-origin)/resolution*vec2(2.,-2.)+vec2(-1.,1.),0.,1.);}
""";

    internal const string FilterVertex = Header + """

layout(location=0) in vec2 p;out vec2 uv;void main(){gl_Position=vec4(p,0.,1.);uv=p*.5+.5;}
""";

    internal const string Vertex = Header + """


layout(location=0) in vec2 position; layout(location=1) in vec2 local;
layout(location=2) in vec4 shape; layout(location=3) in vec4 color;
layout(location=4) in vec2 uv; layout(location=5) in vec4 clip; layout(location=6) in float mode;
uniform vec2 resolution, origin; out vec2 p,world,tex; flat out vec4 size,ink,clipping; flat out int kind;
void main(){gl_Position=vec4((position-origin)/resolution*vec2(2.,-2.)+vec2(-1.,1.),0.,1.);
p=local;world=position;size=shape;ink=color;tex=uv;clipping=clip;kind=int(mode);}
""";

    // Shapes, images and text use one program, gradients another. A Maleoon 910 needs 60 times as long for every pixel
    // of a program that contains the stop arrays and the old search loop, even where the loop does not run.
    private const string FragmentStart = Header + """

in vec2 p,world,tex; flat in vec4 size,ink,clipping; flat in int kind; out vec4 outputColor;
uniform bool linearOutput;
vec3 linearRgb(vec3 c){return mix(c/12.92,pow((c+.055)/1.055,vec3(2.4)),step(vec3(.04045),c));}
vec4 linearPremult(vec4 c){return c.a>0.?vec4(linearRgb(c.rgb/c.a)*c.a,c.a):vec4(0.);}
uniform sampler2D mask; uniform bool hasMask; uniform vec4 maskBounds;

""";
    private const string FragmentClip = """
void main(){
if(world.x<clipping.x||world.y<clipping.y||world.x>=clipping.z||world.y>=clipping.w)discard;

""";
    private const string FragmentEnd = """

if(hasMask){vec2 q=(world-maskBounds.xy)/maskBounds.zw;
if(any(lessThan(q,vec2(0.)))||any(greaterThanEqual(q,vec2(1.))))discard;coverage*=texture(mask,vec2(q.x,1.-q.y)).a;}
outputColor=c*coverage;}
""";

    internal const string Fragment = FragmentStart + """
uniform sampler2D image;

""" + FragmentClip + """
float coverage=1.;vec4 c=vec4((linearOutput?linearRgb(ink.rgb):ink.rgb)*ink.a,ink.a);
if(kind==0||kind==1||kind==4){float d;
 if(kind==1){vec2 radii=max(size.xy*.5,vec2(.00001));d=(length((p-radii)/radii)-1.)*min(radii.x,radii.y);}
 else{vec2 q=abs(p-size.xy*.5)-(size.xy*.5-size.z);d=length(max(q,0.))+min(max(q.x,q.y),0.)-size.z;}
 if(kind==4)d=abs(d)-size.w*.5;
 coverage=clamp(.5-d/max(fwidth(d),.00001),0.,1.);
}else if(kind==2||kind==6||kind==7){vec4 sampleColor=texture(image,tex);
if(kind==2)sampleColor=vec4((linearOutput?linearRgb(sampleColor.rgb):sampleColor.rgb)*sampleColor.a,sampleColor.a);
else if(kind==7&&linearOutput)sampleColor=linearPremult(sampleColor);c=sampleColor*c;}
""" + FragmentEnd;

    // The segment ends at the first stop whose offset is greater than t. The loop visits every stop and neither leaves
    // early nor carries a color: the same GPU drew more than two stops differently when it did.
    internal const string GradientFragment = FragmentStart + """
uniform int gradientKind,stopCount; uniform vec4 axis; uniform vec4 radial;
uniform vec4 stops[64]; uniform float offsets[64];
float spreadT(float t,float m){if(m>1.5)return fract(t);if(m>.5)return 1.-abs(mod(t,2.)-1.);return clamp(t,0.,1.);}
vec4 gradient(float t){int end=stopCount;for(int i=stopCount-1;i>0;i--)if(t<offsets[i])end=i;
if(end==stopCount)return stops[stopCount-1];float start=offsets[end-1],span=offsets[end]-start;
return mix(stops[end-1],stops[end],span>0.?clamp((t-start)/span,0.,1.):1.);}

""" + FragmentClip + """
float coverage=1.,t;
if(gradientKind==1){vec2 v=axis.zw-axis.xy;t=dot(p-axis.xy,v)/max(dot(v,v),.00001);}
else{vec2 v=(p-axis.xy)/radial.xy;vec2 o=(axis.zw-axis.xy)/radial.xy;vec2 ray=v-o;
 float a=dot(ray,ray),b=dot(o,ray),cc=dot(o,o)-1.;
 if(a<.00000001)t=0.;else{float k=(-b+sqrt(max(b*b-a*cc,0.)))/a;t=1./max(k,.00001);}}
vec4 c=gradient(spreadT(t,radial.z));if(linearOutput)c=linearPremult(c);
""" + FragmentEnd;

    internal const string StencilFragment = Header + """

out vec4 c;void main(){c=vec4(1.);}
""";

    // 3D projection: each destination pixel maps back through the inverse device homography (rows) into the layer.
    internal const string ProjectionVertex = Header + """

layout(location=0) in vec2 p;uniform vec2 resolution,origin;out vec2 world;void main(){world=p;gl_Position=vec4((p-origin)/resolution*vec2(2.,-2.)+vec2(-1.,1.),0.,1.);}
""";

    internal const string ProjectionFragment = Header + """

in vec2 world;out vec4 color;uniform sampler2D image;uniform vec4 row0,row1,row2,forwardW,source;
void main(){vec3 v=vec3(world,1.);vec3 q=vec3(dot(row0.xyz,v),dot(row1.xyz,v),dot(row2.xyz,v));if(abs(q.z)<1e-12)discard;vec2 sp=q.xy/q.z;
if(dot(forwardW.xyz,vec3(sp,1.))<=1e-7)discard;vec2 uv=vec2((sp.x-source.x)/source.z,1.-(sp.y-source.y)/source.w);
if(any(lessThan(uv,vec2(0.)))||any(greaterThan(uv,vec2(1.))))discard;color=texture(image,uv);}
""";

    // Blur, color matrix and color table are separate programs for the same reason.
    internal const string BlurFragment = Header + """

in vec2 uv;out vec4 color;uniform sampler2D image;uniform vec2 stepSize,offset;uniform float sigma;uniform vec4 tint;uniform bool shadow;
vec4 sampleZero(vec2 q){return any(lessThan(q,vec2(0.)))||any(greaterThan(q,vec2(1.)))?vec4(0.):texture(image,q);}
void main(){vec2 baseUv=uv-offset;vec4 result;
if(sigma<=0.){result=sampleZero(baseUv);}
else{int radius=min(int(ceil(sigma*3.)),96);float inv2s2=-0.5/(sigma*sigma);result=sampleZero(baseUv);float total=1.;
for(int i=1;i<=radius;i+=2){float w1=exp(float(i*i)*inv2s2);float w2=i+1<=radius?exp(float((i+1)*(i+1))*inv2s2):0.;
float w=w1+w2;vec2 d=stepSize*(float(i)+(w>0.?w2/w:0.));
result+=(sampleZero(baseUv+d)+sampleZero(baseUv-d))*w;total+=2.*w;}
result/=max(total,.00001);}
color=shadow?vec4(tint.rgb*tint.a,tint.a)*result.a:result;}
""";

    private const string ColorFilterStart = Header + """

in vec2 uv;out vec4 color;uniform sampler2D image;uniform int conversion;
vec3 decodeFilter(vec3 c){return mix(c/12.92,pow((c+.055)/1.055,vec3(2.4)),greaterThan(c,vec3(.04045)));}
vec3 encodeFilter(vec3 c){return mix(12.92*c,1.055*pow(c,vec3(1./2.4))-.055,greaterThan(c,vec3(.0031308)));}

""";
    private const string ColorFilterMain = """

void main(){vec4 p=texture(image,uv);
    vec4 c=vec4(p.a>0.?clamp(p.rgb/p.a,0.,1.):vec3(0.),p.a);
    if(conversion==1)c.rgb=decodeFilter(c.rgb);
    if(conversion==-1)c.rgb=encodeFilter(c.rgb);
    c=apply(c);
    if(conversion==1)c.rgb=encodeFilter(c.rgb);
    if(conversion==-1)c.rgb=decodeFilter(c.rgb);
    color=vec4(c.rgb*c.a,c.a);
}
""";
    internal const string ColorMatrixFragment = ColorFilterStart + """
uniform vec4 rows[5];
vec4 apply(vec4 c){return clamp(vec4(dot(rows[0],c),dot(rows[1],c),dot(rows[2],c),dot(rows[3],c))+rows[4],0.,1.);}
""" + ColorFilterMain;
    internal const string ColorTableFragment = ColorFilterStart + """
uniform vec4 lut[128];
float channel(float c,int index){
    int i=int(floor(c*255.+.5));
    float pair=lut[i/2][index];
    return (i%2==0?mod(pair,256.):floor(pair/256.))/255.;
}
vec4 apply(vec4 c){return vec4(channel(c.r,0),channel(c.g,1),channel(c.b,2),channel(c.a,3));}
""" + ColorFilterMain;
}
