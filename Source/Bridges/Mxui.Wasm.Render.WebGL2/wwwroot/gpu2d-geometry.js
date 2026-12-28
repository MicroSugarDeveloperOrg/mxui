// Backend-neutral geometry preparation. Rasterization remains on the GPU.
export function multiply(a, b) {
    return [a[0]*b[0]+a[2]*b[1], a[1]*b[0]+a[3]*b[1],
        a[0]*b[2]+a[2]*b[3], a[1]*b[2]+a[3]*b[3],
        a[0]*b[4]+a[2]*b[5]+a[4], a[1]*b[4]+a[3]*b[5]+a[5]];
}
export function point(m, x, y) { return [m[0]*x+m[2]*y+m[4], m[1]*x+m[3]*y+m[5]]; }
export function bounds(m, x, y, w, h) {
    const p = [point(m,x,y),point(m,x+w,y),point(m,x,y+h),point(m,x+w,y+h)];
    const xs = p.map(v=>v[0]), ys=p.map(v=>v[1]);
    return [Math.min(...xs),Math.min(...ys),Math.max(...xs),Math.max(...ys)];
}
export function intersect(a,b) { return [Math.max(a[0],b[0]),Math.max(a[1],b[1]),Math.min(a[2],b[2]),Math.min(a[3],b[3])]; }
export function flatten(data, tolerance = 0.125) {
    if (data.length % 7 || !(tolerance>0) || !Number.isFinite(tolerance)) throw new RangeError('Invalid path/tolerance.');
    const figures=[]; let current=null, start=null, position=null, segments=0;
    const add = p => { if (++segments>65536) throw new Error('GPU path segment budget exceeded.'); current.push(p); position=p; };
    const cubic=(a,b,c,d,depth)=>{
        // Distance to the infinite chord also works for coincident endpoints.
        const dx=d[0]-a[0],dy=d[1]-a[1],len=Math.hypot(dx,dy);
        const distance=p=>len ? Math.abs(dy*(p[0]-a[0])-dx*(p[1]-a[1]))/len : Math.hypot(p[0]-a[0],p[1]-a[1]);
        const polygon=Math.hypot(b[0]-a[0],b[1]-a[1])+Math.hypot(c[0]-b[0],c[1]-b[1])+Math.hypot(d[0]-c[0],d[1]-c[1]);
        if (Math.max(distance(b),distance(c))<=tolerance && polygon-len<=tolerance) { add(d); return; }
        if (depth===20) throw new Error('GPU curve subdivision budget exceeded.');
        const mid=(p,q)=>[(p[0]+q[0])/2,(p[1]+q[1])/2];
        const ab=mid(a,b),bc=mid(b,c),cd=mid(c,d),abc=mid(ab,bc),bcd=mid(bc,cd),center=mid(abc,bcd);
        cubic(a,ab,abc,center,depth+1); cubic(center,bcd,cd,d,depth+1);
    };
    for(let i=0;i<data.length;i+=7) {
        for(let j=0;j<7;j++) if(!Number.isFinite(data[i+j])) throw new RangeError('Non-finite path coordinate.');
        const p=[data[i+1],data[i+2]];
        switch(data[i]) {
            case 0: current=[]; figures.push(current); start=p; add(p); break;
            case 1: if(!current) throw new Error('Line outside a figure.'); add(p); break;
            case 2: if(!current) throw new Error('Curve outside a figure.'); cubic(position,p,[data[i+3],data[i+4]],[data[i+5],data[i+6]],0); break;
            case 3: if(!current) throw new Error('Close outside a figure.'); add(start); current=null; break;
            default: throw new Error('Unknown path command.');
        }
    }
    return figures;
}
export function fanTriangles(figures, matrix) {
    let count=0;
    for(const f of figures) count+=Math.max(0,f.length-2)*6;
    const result=new Float32Array(count); let offset=0;
    for(const f of figures) for(let i=1;i<f.length-1;i++) for(const v of [f[0],f[i],f[i+1]]) {
        const p=point(matrix,...v); result[offset++]=p[0]; result[offset++]=p[1];
    }
    return result;
}
