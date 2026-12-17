import { createPipeline } from "./pipeline.js";

const $ = s => document.querySelector(s);
const canvas = $("canvas");
const status = $("#status");
const heat = document.body.classList.contains("exchanger") ? await import("./exchanger.js") : null;
const root=heat ? "geometry/gyroid/" : "geometry/";
const coarse=heat ? "0.4" : "0.32";
const detail=heat ? "0.2" : "0.1";
const grid=new URLSearchParams(location.search).get("grid");
if([...$("#quality").options].some(o=>o.value===grid)) $("#quality").value=grid;
const parts = (heat?.assembly ?? [
  ["spindle", "Central body", "#bd8744", -1.65],
  ["vanes", "Twisted vanes", "#e9541f", -1],
  ["casing", "Outer casing", "#8399b5", 1.65],
  ["liners", "Internal walls", "#329e9e", .95],
  ["tubes", "Tube bank", "#8c61b7", .28],
  ["weave", "Diamond lattice", "#b28c43", .28]
]).map(([id,name,tint,dx,dz],index) => ({id,name,tint,dx,dz,index,visible:true,coarse:[],fine:[]}));
const controlsList=parts.filter(p=>p.name);

let yaw, tilt, zoom, shift, frameId, moving, settle, ticket=0, controller;
let paint=0, clipZ=165, spread=0;
let refresh;
const {gl, model, light, uniform, frame, resize} = createPipeline(canvas, draw);

function message(text,error=false) {
  status.textContent=text;
  status.classList.toggle("error",error);
}

function draw() {
  if(frameId) return;
  frameId=requestAnimationFrame(render);
}

function render() {
  frameId=0;
  const {width:w,height:h}=canvas;
  const px = zoom*(heat ? heat.scale(w,h,spread) : Math.min(w*.8/(142+spread*260), h*.80/166));
  const c=Math.cos(yaw), s=Math.sin(yaw), a=Math.cos(tilt), b=Math.sin(tilt);
  gl.bindFramebuffer(gl.FRAMEBUFFER,frame);
  gl.clear(gl.COLOR_BUFFER_BIT | gl.DEPTH_BUFFER_BIT);
  gl.enable(gl.DEPTH_TEST);
  gl.useProgram(model);
  gl.uniformMatrix3fv(uniform(model,"rotation"),false,[c,s*b,-s*a,-s,c*b,-c*a,0,a,b]);
  gl.uniform2f(uniform(model,"scale"),2*px/w,2*px/h);
  gl.uniform2f(uniform(model,"pan"),...shift);
  gl.uniform1f(uniform(model,"clipZ"),clipZ);
  if(heat) heat.selector(gl,model,uniform,parts);
  let faces=0,bytes=0;
  for(const p of parts) {
    for(const chunk of [...p.coarse,...p.fine]) bytes+=chunk.bytes;
    if(!p.visible) continue;
    if(heat?.focused) gl.uniform3f(uniform(model,"center"),56,0,57.5);
    else if(heat) gl.uniform3f(uniform(model,"center"),-9-p.dx*spread,0,42-p.dz*spread);
    else gl.uniform3f(uniform(model,"center"),-p.dx*spread*77,10,82);
    gl.uniform1f(uniform(model,"layer"),p.index+1);
    const buffers=(!moving && p.ready) ? p.fine : p.coarse;
    for(const chunk of buffers) {
      gl.bindVertexArray(chunk.vao);
      gl.drawElements(gl.TRIANGLES,3*chunk.faces,gl.UNSIGNED_INT,0);
      faces+=chunk.faces;
    }
  }
  gl.bindVertexArray(null);
  gl.bindFramebuffer(gl.FRAMEBUFFER,null);
  gl.disable(gl.DEPTH_TEST);
  gl.useProgram(light);
  gl.uniform1i(uniform(light,"normals"),0);
  gl.uniform1i(uniform(light,"depths"),1);
  gl.uniform1f(uniform(light,"pixelsPerMm"),px);
  gl.uniform1i(uniform(light,"metal"),1);
  gl.uniform1i(uniform(light,"paint"),paint);
  gl.drawArrays(gl.TRIANGLES,0,3);
  $("#tris").textContent=faces.toLocaleString("en-US");
  $("#memory").textContent=(bytes/2**30).toFixed(2)+" GiB";
}

function upload(data) {
  const [vertices,faces]=new Uint32Array(data,0,2);
  if(data.byteLength!==8+vertices*16+faces*12) throw Error("Incomplete geometry file.");
  const vao=gl.createVertexArray(), v=gl.createBuffer(), f=gl.createBuffer();
  gl.bindVertexArray(vao);
  gl.bindBuffer(gl.ARRAY_BUFFER,v);
  gl.bufferData(gl.ARRAY_BUFFER,new Uint8Array(data,8,vertices*16),gl.STATIC_DRAW);
  gl.enableVertexAttribArray(0);
  gl.vertexAttribPointer(0,3,gl.FLOAT,false,16,0);
  gl.enableVertexAttribArray(1);
  gl.vertexAttribPointer(1,3,gl.BYTE,true,16,12);
  gl.bindBuffer(gl.ELEMENT_ARRAY_BUFFER,f);
  gl.bufferData(gl.ELEMENT_ARRAY_BUFFER,new Uint32Array(data,8+vertices*16),gl.STATIC_DRAW);
  gl.bindVertexArray(null);
  if(gl.getError()!==gl.NO_ERROR) throw Error("GPU memory unavailable. Select a coarser spacing.");
  return {vao,v,f,faces,bytes:data.byteLength-8};
}

function release(part) {
  for(const chunk of part.fine) {
    gl.deleteBuffer(chunk.v);
    gl.deleteBuffer(chunk.f);
    gl.deleteVertexArray(chunk.vao);
  }
  part.ready=false;
  part.fine=[];
}

async function get(path, signal) {
  const response=await fetch(root+path,{signal,cache:"no-store"});
  if(!response.ok) throw Error("Missing geometry. Run dotnet run -c Release -- "+(heat?"exchanger ":"cutaway ")+path.split("/")[0]);
  return response;
}

async function load() {
  clearTimeout(refresh);
  const request=++ticket;
  controller?.abort();
  controller=new AbortController();
  const signal=controller.signal;
  const pitch=$("#quality").value;
  try {
    for(const p of parts) {
      if(p.spacing!==pitch || (!p.visible && pitch==="0.036")) release(p);
      p.spacing=pitch;
    }
    draw();
    for(const p of parts) {
      if(p.coarse.length) continue;
      message("Opening "+(p.name||p.id).toLowerCase()+"…");
      const data=await (await get(coarse+"/"+p.id+".bin",signal)).arrayBuffer();
      if(request!==ticket) return;
      p.coarse.push(upload(data));
      draw();
    }
    if(pitch!==coarse) {
      const manifest=await (await get(detail+"/manifest.json",signal)).json();
      const ultra=pitch==="0.036";
      let completed=0;
      if(ultra) {
        await Promise.all(parts.map(async p=>{
          const response=await fetch(root+pitch+"/"+p.id+".json",{signal,cache:"no-store"});
          if(!response.ok) return;
          manifest.layers[p.index]={...await response.json(),ultra:true};
          completed++;
        }));
      }
      if(request!==ticket) return;
      const allocated=manifest.layers.reduce((n,l)=>n+l.bytes,0);
      if(allocated>15*2**30) throw Error("Mesh exceeds the viewer memory budget.");
      for(const p of parts) {
        const layer=manifest.layers.find(l=>l.id===p.id);
        const grid=layer.ultra?pitch:detail;
        if(!p.visible) continue;
        if(p.loaded!==grid) release(p);
        p.loaded=grid;
        if(p.ready) continue;
        const count=layer.chunks||1;
        for(let i=p.fine.length;i<count;i++) {
          message(`Loading ${grid} mm · ${(p.name||p.id).toLowerCase()}`+(count>1?` · ${i+1}/${count}`:"…"));
          const path=grid+"/"+p.id+(layer.ultra?"-"+i:"")+".bin";
          const data=await (await get(path,signal)).arrayBuffer();
          if(request!==ticket) return;
          p.fine.push(upload(data));
        }
        p.ready=true;
        draw();
      }
      if(ultra && completed<parts.length) {
        message(`${completed} of 6 layers at 0.036 mm · remaining layers at 0.10 mm`);
        refresh=setTimeout(load,15000);
        return;
      }
    }
    message("");
  } catch(e) {
    if(request===ticket) message(e.message,true);
  }
}

function move() {
  moving=true;
  clearTimeout(settle);
  settle=setTimeout(()=>{moving=false;draw()},260);
  draw();
}
function camera(name) {
  [yaw,tilt]=({angle:heat?.angle??[-.46,.135],front:[0,0],back:[Math.PI,.1],top:[0,Math.PI/2]})[name];
  shift=[0,0];zoom=1;
  for(const b of document.querySelectorAll("[data-camera]"))
    b.setAttribute("aria-pressed",b.dataset.camera===name);
  move();
}
function orbit(x,y) {
  yaw+=x;
  tilt=Math.min(Math.PI/2,Math.max(-Math.PI/2,tilt+y));
  for(const b of document.querySelectorAll("[data-camera]")) b.setAttribute("aria-pressed","false");
  move();
}
function magnify(factor,x=.5,y=.5) {
  const next=Math.max(.35,Math.min(25,zoom*factor));
  shift[0]+=(2*x-1-shift[0])*(1-next/zoom);
  shift[1]+=(1-2*y-shift[1])*(1-next/zoom);
  zoom=next;
  move();
}
const pointers=new Map();
canvas.oncontextmenu=e=>e.preventDefault();
canvas.onpointerdown=e=>{
  canvas.setPointerCapture(e.pointerId);
  pointers.set(e.pointerId,e);
};
canvas.onlostpointercapture=e=>pointers.delete(e.pointerId);
canvas.onpointermove=e=>{
  const last=pointers.get(e.pointerId);
  if(!last)return;
  pointers.set(e.pointerId,e);
  const dx=e.clientX-last.clientX, dy=e.clientY-last.clientY;
  if(pointers.size===2) {
    const other=[...pointers.values()].find(p=>p!==e);
    const distance=p=>Math.max(1,Math.hypot(p.clientX-other.clientX,p.clientY-other.clientY));
    magnify(distance(e)/distance(last));
  } else if(e.buttons===2 || e.buttons===4 || e.shiftKey) {
    shift[0]+=2*dx/canvas.clientWidth;
    shift[1]-=2*dy/canvas.clientHeight;
    move();
  } else orbit(dx*.007,dy*.007);
};
canvas.addEventListener("wheel",e=>{
  e.preventDefault();
  magnify(Math.exp(-e.deltaY*.00125),e.offsetX/canvas.clientWidth,e.offsetY/canvas.clientHeight);
},{passive:false});
canvas.ondblclick=()=>camera("angle");
canvas.onkeydown=e=>{
  const keys={ArrowLeft:()=>orbit(-.1,0),ArrowRight:()=>orbit(.1,0),ArrowUp:()=>orbit(0,-.1),
    ArrowDown:()=>orbit(0,.1),"+":()=>magnify(1.25),"-":()=>magnify(.8),Home:()=>camera("angle")};
  if(keys[e.key]){e.preventDefault();keys[e.key]()}
};
canvas.onwebglcontextlost=e=>message("GPU context lost. Reload to return to the standard grid.",true);

function layers() {
  if(heat) heat.sync(parts);
  for(const p of controlsList) {
    p.check.checked=p.visible;
    const solo=p.visible && controlsList.filter(q=>q.visible).length===1;
    p.button.setAttribute("aria-pressed",solo);
    p.button.textContent=solo?"All":"Solo";
  }
  draw();
  load();
}
for(const p of controlsList) {
  const div=document.createElement("div");
  div.className="layer";
  div.innerHTML=`<label><input type="checkbox" checked><b style="background:${p.tint}"></b>${p.name}</label><button aria-label="Isolate ${p.name}">Solo</button>`;
  p.check=div.querySelector("input");
  p.button=div.querySelector("button");
  p.check.onchange=()=>{
    p.visible=p.check.checked;
    if(!controlsList.some(q=>q.visible)) p.visible=true;
    layers();
  };
  p.button.onclick=()=>{
    const all=p.button.getAttribute("aria-pressed")==="true";
    for(const q of controlsList) q.visible=all || q===p;
    layers();
  };
  $("#layers").append(div);
}
function controls() {
  clipZ=+$("#cut").value;
  spread=+$("#spread").value/100;
  paint=heat?3:+$("#finish").value;
  $("#cutlabel").textContent=clipZ===+$("#cut").max?"Off":clipZ+" mm";
  $("#explabel").textContent=$("#spread").value+"%";
  for(const el of [$("#spread"),$("#cut")])
    el.style.setProperty("--pos",100*el.value/el.max+"%");
  $("#layers").classList.toggle("colours",paint===1||paint===3);
  move();
}
for(const b of document.querySelectorAll("[data-camera]")) b.onclick=()=>camera(b.dataset.camera);
$("#quality").onchange=load;
if($("#finish")) $("#finish").onchange=controls;
$("#cut").oninput=$("#spread").oninput=controls;
$("#home").onclick=()=>camera("angle");
$("#plus").onclick=()=>magnify(1.25);
$("#minus").onclick=()=>magnify(.8);
$("#export").onclick=()=>{
  moving=false;
  render();
  canvas.toBlob(blob=>{
    const a=document.createElement("a");
    a.href=URL.createObjectURL(blob);
    a.download=heat?"heat-exchanger.png":"turbine-cutaway.png";
    a.click();
    setTimeout(()=>URL.revokeObjectURL(a.href),60000);
  });
};
$("#reset").onclick=()=>{
  for(const p of parts)p.visible=true;
  $("#cut").value=$("#cut").max;$("#spread").value=0;
  if(heat) heat.reset(parts);
  else $("#finish").value=0;
  camera("angle");controls();layers();
};
if(heat) heat.bind(parts,move,layers);
camera("angle");
new ResizeObserver(resize).observe(canvas);
resize();
controls();
layers();
