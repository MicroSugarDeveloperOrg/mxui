import test from 'node:test';
import assert from 'node:assert/strict';
import {createRequire} from 'node:module';
import {createServer} from 'node:http';
import {readFile} from 'node:fs/promises';
import {resolve,sep} from 'node:path';
import {fileURLToPath} from 'node:url';
let playwright;
try{playwright=createRequire(import.meta.url)(process.env.MXUI_PLAYWRIGHT_PATH||'playwright');}catch{}

// 3D phase 4 on the browser compositor: an independent layer projected by the perspective / rotateY / rotateX nodes matches
// the shared homography (Rotate3DTransform: X then Y about the center, w = 1 - z / depth) in Chromium's composited output.
const W=80,H=60,X=40,Y=40,DEPTH=200;
function homography(ax,ay,depth,cx,cy){
 const r=Math.PI/180,cX=Math.cos(ax*r),sX=Math.sin(ax*r),cY=Math.cos(ay*r),sY=Math.sin(ay*r);
 return (x,y)=>{
  // Row vectors as in Rotate3DTransform.Compute: q = (x - c, 0) · Rx · Ry; w = 1 - z / depth; perspective about c.
  const qx=x-cx,qy=y-cy;
  const x1=qx,y1=qy*cX,z1=qy*sX;              // Rx
  const x2=x1*cY+z1*sY,y2=y1,z2=-x1*sY+z1*cY; // Ry
  const w=depth?1-z2/depth:1;
  return [cx+x2/w,cy+y2/w];
 };
}
for(const [ax,ay] of [[0,40],[0,-40],[35,0],[-35,0]])
test(`Projected browser layer AngleX ${ax} AngleY ${ay}`,{skip:!playwright,timeout:90000},()=>run({ax,ay}));
test('Projected browser group holds the final angle and cancel restores the flat layer',{skip:!playwright,timeout:90000},()=>run({group:true}));

async function run({ax=0,ay=0,group=false}){
 const bridge=fileURLToPath(new URL('../../Bridges/Mxui.Wasm.Render/wwwroot/',import.meta.url));
 const server=createServer(async(req,res)=>{
  try{
   const path=new URL(req.url,'http://localhost').pathname;
   if(path==='/'){res.end('<!doctype html><body style="margin:0;background:#000">');return;}
   const file=resolve(bridge,path.slice(1)); if(!file.startsWith(bridge.replace(/[\\/]$/,'')+sep))throw new Error();
   res.setHeader('Content-Type','text/javascript');res.end(await readFile(file));
  }catch{res.statusCode=404;res.end();}
 });
 await new Promise(r=>server.listen(0,'127.0.0.1',r));let browser;
 try{
  browser=await playwright.chromium.launch({headless:true,executablePath:process.env.MXUI_CHROMIUM_PATH||undefined});
  const page=await browser.newPage({viewport:{width:200,height:160},deviceScaleFactor:1});const errors=[];page.on('pageerror',e=>errors.push(String(e)));
  await page.goto(`http://127.0.0.1:${server.address().port}/`);
  await page.evaluate(async({W,H,X,Y,DEPTH,ax,ay,group})=>{
   const api=await import('/render.js');
   const root=document.createElement('div');Object.assign(root.style,{position:'absolute',left:'0',top:'0',width:'200px',height:'160px'});document.body.append(root);
   const canvas=document.createElement('canvas');Object.assign(canvas.style,{position:'absolute',left:'0px',top:'0px'});root.append(canvas);
   const s={canvas,disposed:false,generation:1,width:200,height:160,available:true,visible:true};
   const layer=api.createIndependentLayer(s);globalThis.projectionLayer=layer;globalThis.projectionApi=api;
   const pixels=api.createIndependentPixels(layer,W,H);const ctx=pixels.getContext('2d');
   ctx.fillStyle='#ff0000';ctx.fillRect(0,0,W,H/2);ctx.fillStyle='#0000ff';ctx.fillRect(0,H/2,W,H/2);
   api.publishIndependentPixels(layer,pixels,X,Y,W,H);
   if(!group){
    api.setIndependentValue(layer,'CenterPoint.X',W/2);api.setIndependentValue(layer,'CenterPoint.Y',H/2);
    api.setIndependentValue(layer,'PerspectiveDepth',DEPTH);
    api.setIndependentValue(layer,'RotationAngleX',ax);api.setIndependentValue(layer,'RotationAngleY',ay);
   }else{
    const row=(name,from,to,baseline)=>({name,from,to,baseline,duration:120,delay:0,count:1,reverse:false,hold:true,easing:'linear'});
    globalThis.projectionGroup=api.startIndependentAnimationGroup(layer,JSON.stringify([row('RotationAngleY',0,45,0),row('RotationAngleX',0,0,0),
     row('PerspectiveDepth',DEPTH,DEPTH,DEPTH),row('CenterPoint.X',W/2,W/2,W/2),row('CenterPoint.Y',H/2,H/2,H/2)]),false,()=>{});
    globalThis.projectionApi=api;
   }
  },{W,H,X,Y,DEPTH,ax,ay,group});
  const measure=async()=>{
   await page.waitForTimeout(group?400:150);
   const png=(await page.screenshot({type:'png'})).toString('base64');
   return page.evaluate(async png=>{
    const image=new Image();image.src='data:image/png;base64,'+png;await image.decode();
    const c=document.createElement('canvas');c.width=image.width;c.height=image.height;const g=c.getContext('2d');g.drawImage(image,0,0);
    const d=g.getImageData(0,0,c.width,c.height).data,ink=(x,y)=>{const i=(y*c.width+x)*4;return d[i]>128||d[i+2]>128;};
    let l=1e9,r=-1,t=1e9,b=-1;
    for(let y=0;y<c.height;y++)for(let x=0;x<c.width;x++)if(ink(x,y)){l=Math.min(l,x);r=Math.max(r,x);t=Math.min(t,y);b=Math.max(b,y);}
    const column=x=>{let n=0;for(let y=0;y<c.height;y++)if(ink(x,y))n++;return n;},row=y=>{let n=0;for(let x=0;x<c.width;x++)if(ink(x,y))n++;return n;};
    const mid=Math.round((l+r)/2);let first=0;while(first<c.height&&!ink(mid,first))first++;
    return {l,r:r+1,t,b:b+1,column:[column(l+2),column(r-3)],row:[row(t+2),row(b-3)],redOnTop:d[((first+2)*c.width+mid)*4]>128};
   },png);
  };
  const expect=(m,ax,ay,label)=>{
   const map=homography(ax,ay,DEPTH,W/2,H/2),p=[map(0,0),map(W,0),map(0,H),map(W,H)].map(([x,y])=>[X+x,Y+y]);
   const near=(e,a,what)=>assert.ok(Math.abs(e-a)<=2.5,`${label}: ${what} expected ${e.toFixed(1)}, measured ${a}`);
   near(Math.min(...p.map(q=>q[0])),m.l,'left');near(Math.max(...p.map(q=>q[0])),m.r,'right');
   near(Math.min(...p.map(q=>q[1])),m.t,'top');near(Math.max(...p.map(q=>q[1])),m.b,'bottom');
   if(Math.abs(p[0][0]-p[2][0])<.5){near(p[2][1]-p[0][1],m.column[0],'left edge height');near(p[3][1]-p[1][1],m.column[1],'right edge height');}
   if(Math.abs(p[0][1]-p[1][1])<.5){near(p[1][0]-p[0][0],m.row[0],'top edge width');near(p[3][0]-p[2][0],m.row[1],'bottom edge width');}
   assert.ok(m.redOnTop,label+': red stays on top');
  };
  if(!group){
   expect(await measure(),ax,ay,`AngleX ${ax} AngleY ${ay}`);
   // Input follows the presented plane: [frame, generation, a, b, c, d, e, f, version, angleX, angleY, depth, centerX, centerY].
   await page.evaluate(()=>projectionApi.getIndependentPresentation(projectionLayer));await page.waitForTimeout(100);
   const shown=await page.evaluate(()=>projectionApi.getIndependentPresentation(projectionLayer));
   assert.equal(shown.length,14,`projected presentation: ${shown}`);
   assert.ok(Math.abs(shown[9]-ax)<1e-3&&Math.abs(shown[10]-ay)<1e-3,`presented angles ${shown[9]}, ${shown[10]}`);
   assert.deepEqual(shown.slice(11),[DEPTH,W/2,H/2]);assert.deepEqual(shown.slice(6,8),[X,Y]);
  }
  else{
   expect(await measure(),0,45,'held 45');
   await page.evaluate(()=>projectionApi.disposeIndependentAnimationGroup(projectionGroup,true));
   expect(await measure(),0,0,'restored flat');
  }
  assert.deepEqual(errors,[]);
 }finally{await browser?.close();server.close();}
}
