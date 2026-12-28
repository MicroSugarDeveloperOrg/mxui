import test from 'node:test';
import assert from 'node:assert/strict';
import { readFile } from 'node:fs/promises';
const source=await readFile(new URL('../../Bridges/Mxui.Wasm.Render.WebGL2/wwwroot/gpu2d-geometry.js',import.meta.url),'utf8');
const g=await import('data:text/javascript;base64,'+Buffer.from(source).toString('base64'));
test('affine composition and transformed bounds',()=>{
 const m=g.multiply([2,0,0,3,4,5],[1,0,0,1,10,20]);assert.deepEqual(g.point(m,1,2),[26,71]);
 assert.deepEqual(g.bounds([0,1,-1,0,10,20],0,0,5,8),[2,20,10,25]);
});
test('cubic flattening retains collinear reversals',()=>{
 const f=g.flatten([0,0,0,0,0,0,0,2,100,0,-100,0,0,0]);
 assert.ok(f[0].length>4);assert.ok(f[0].some(p=>p[0]>20));assert.ok(f[0].some(p=>p[0]<-20));
});
test('signed fan preserves concave polygon area',()=>{
 const f=[[[0,0],[10,0],[10,10],[5,5],[0,10],[0,0]]];const t=g.fanTriangles(f,[1,0,0,1,0,0]);
 let area=0;for(let i=0;i<t.length;i+=6)area+=((t[i+2]-t[i])*(t[i+5]-t[i+1])-(t[i+4]-t[i])*(t[i+3]-t[i+1]))/2;
 assert.equal(area,75);
});
test('reject malformed and nonfinite paths',()=>{
 assert.throws(()=>g.flatten([0]));assert.throws(()=>g.flatten([1,0,0,0,0,0,0]));assert.throws(()=>g.flatten([0,NaN,0,0,0,0,0]));
});
