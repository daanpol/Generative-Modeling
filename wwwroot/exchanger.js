// The layer order is the material index in shaders.js. The moving slot
// fills use both circuit colours, so they share the two circuit controls.
export const assembly=[
  ["body","Coolant manifold","#34404c",-12,-77],
  ["rotor","Valve rotor","#a9b5c3",-36,24],
  ["hardware","Fasteners & collars","#c2a171",-12,-44],
  ["bridges",null,null,-36,24],
  ["covers","Outer skin & drive","#637181",-27,93],
  ["core","Aluminium gyroid","#97a6b0",55,40],
  ["warm","Warm circuit","#ee601e",-10,-19],
  ["cool","Cool circuit","#048dc2",-10,-19]
];
export const angle=[.48,.76];
export let focused=false;
export const scale=(w,h,spread)=>focused
  ? Math.min(w*.86/140,h*.76/124)
  : Math.min(w*.87/(258+spread*90),h*.77/(186+spread*132));

const views={
  cut:id=>id!=="covers",
  gyroid:id=>id==="core",
  closed:()=>true,
  fluid:id=>["warm","cool","bridges"].includes(id)
};
const routes=document.querySelectorAll("[data-route]");
const buttons=document.querySelectorAll("[data-view]");
let phase=0,animation;

export function selector(gl,model,uniform,parts) {
  const a=phase*Math.PI/2;
  gl.uniform2f(uniform(model,"spin"),Math.cos(a),Math.sin(a));
  gl.uniform1i(uniform(model,"arrows"),document.querySelector("#arrows").checked);
  const cut=parts.some(p=>p.id==="core" && p.visible) && !parts.some(p=>p.id==="covers" && p.visible);
  gl.uniform1f(uniform(model,"liquidZ"),cut?32+.52*document.querySelector("#fill").value:91);
  gl.uniform2i(uniform(model,"loops"),parts.find(p=>p.id==="warm").visible,parts.find(p=>p.id==="cool").visible);
}

function route(bypass,move) {
  for(const b of routes)
    b.setAttribute("aria-pressed",(b.dataset.route==="bypass")===bypass);
  document.querySelector("#route-info").textContent=bypass
    ? "The rotor turns 90° and pairs each inlet with its return. Grey passages are isolated from the hoses."
    : "The rotor sends the liquids through two intertwined passages. A continuous aluminium wall separates them.";
  cancelAnimationFrame(animation);
  const target=Number(bypass),start=phase,time=performance.now();
  if(!move || matchMedia("(prefers-reduced-motion: reduce)").matches) {
    phase=target;
    move?.();
    return;
  }
  function step(now) {
    const t=Math.max(0,Math.min(1,(now-time)/600));
    phase=start+(target-start)*t*t*(3-2*t);
    move();
    if(t<1) animation=requestAnimationFrame(step);
  }
  animation=requestAnimationFrame(step);
}

export function sync(parts) {
  parts.find(p=>p.id==="bridges").visible=parts.some(p=>(p.id==="warm"||p.id==="cool") && p.visible);
  focused=parts.every(p=>p.visible===views.gyroid(p.id));
  document.querySelector("#liquid").hidden=!parts.some(p=>p.id==="core"&&p.visible)
    || parts.some(p=>p.id==="covers"&&p.visible) || !parts.some(p=>p.id==="bridges"&&p.visible);
  for(const b of buttons) b.setAttribute("aria-pressed",parts.every(p=>p.visible===views[b.dataset.view](p.id)));
}

export function reset(parts) {
  for(const p of parts) p.visible=views.cut(p.id);
  document.querySelector("#arrows").checked=true;
  document.querySelector("#fill").value=40;
  document.querySelector("#fill").oninput();
  route(false);
}

export function bind(parts,move,layers) {
  document.querySelector("#arrows").onchange=move;
  const fill=document.querySelector("#fill");
  fill.oninput=()=>{
    fill.style.setProperty("--pos",fill.value+"%");
    document.querySelector("#fill-label").textContent=fill.value+"%";
    move();
  };
  for(const b of buttons) b.onclick=()=>{
    for(const p of parts) p.visible=views[b.dataset.view](p.id);
    layers();
  };
  for(const b of routes) b.onclick=()=>route(b.dataset.route==="bypass",move);
  reset(parts);
}
