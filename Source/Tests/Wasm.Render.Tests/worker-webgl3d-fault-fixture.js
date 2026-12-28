// Test-only real context-loss injection; never shipped with framework assets.
import '/Mxui.Wasm.Render3D/webgl3d-worker.js';
const dispatch=self.onmessage;let canvas,extension,holding=false;const delayed=[];
self.onmessage=e=>{
    if(e.data.type==='testHold'){holding=true;return;}
    if(e.data.type==='testRelease'){holding=false;for(const item of delayed.splice(0))dispatch(item);return;}
    if(holding){delayed.push(e);return;}
    if(e.data.type==='testLose'){extension=canvas.getContext('webgl2').getExtension('WEBGL_lose_context');extension.loseContext();return;}
    if(e.data.type==='testRestore'){extension.restoreContext();return;}
    if(e.data.type==='init')canvas=e.data.canvas;
    dispatch(e);
};
