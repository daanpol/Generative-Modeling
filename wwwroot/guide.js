const $ = s => document.querySelector(s);
function buttons(selector, select) {
  const group = [...document.querySelectorAll(selector)];
  for (const button of group) {
    button.addEventListener("click", () => {
      for (const other of group) other.setAttribute("aria-pressed", other === button);
      select(button);
    });
  }
}

const captions = {
  "5": ["The finished shell, with collars and a mounting flange.", "Five curved outlets rising from a single inlet."],
  section: ["The cut face reveals a continuous hollow junction.", "Open section showing how the five tubes join above the inlet."],
  passages: ["The blue shape is the space available for air.", "Curved blue volumes representing the air passages without walls."]
};
buttons("[data-part]",button => {
  const key = button.dataset.part;
  const [caption, alt] = captions[key];
  $("#part").src = "images/" + key + ".webp";
  $("#part").alt = alt;
  $("#caption").textContent = caption;
});

// A 2D teaching example of a union of disks. The actual model uses PicoGK
// lattice beams in three dimensions. Draw the analytic boundary for comparison.
let step = 0;
const grid = $("#grid");
const ctx = grid.getContext("2d");
const notes = [
  "Blue cells mark the combined air passages. Pick step 2 to grow the outside.",
  "Orange marks the enlarged solid. The light outline shows the original air space.",
  "Only the wall remains. Move the spacing slider to see how thin details are sampled."
];
function slice() {
  const d = [2.4,1.2,.6,.3][+$("#pitch").value];
  const scale = 23;
  const gap = 1.5 / scale;
  const radius = 8.5, centre = 7.5;
  ctx.clearRect(0,0,grid.width,grid.height);
  ctx.setTransform(scale,0,0,scale,grid.width/2,grid.height/2);
  for (let x = -24; x <= 24.01; x += d)
    for (let y = -14.4; y <= 14.41; y += d) {
      const distance = Math.hypot(Math.abs(x)-centre, y)-radius;
      let colour = "#333a40";
      if (step === 0 && distance < 0) colour = "#62cbd0";
      if (step === 1 && distance < 2.4) colour = "#ff864c";
      if (step === 2 && distance >= 0 && distance < 2.4) colour = "#ff864c";
      ctx.fillStyle = colour;
      ctx.fillRect(x-d/2,y-d/2,d-gap,d-gap);
    }
  const theta = Math.acos(centre/radius);
  ctx.beginPath();
  ctx.arc(-centre,0,radius,theta,2*Math.PI-theta);
  ctx.arc(centre,0,radius,Math.PI+theta,3*Math.PI-theta);
  ctx.closePath();
  ctx.strokeStyle = "#ffffffc0";
  ctx.lineWidth = .075;
  ctx.stroke();
  ctx.resetTransform();
  $("#step-name").textContent = ["01 / Air volume","02 / Offset","03 / Shell"][step];
  $("#pitch-value").textContent = d + " mm";
  $("#pitch").setAttribute("aria-valuetext", d + " millimetres");
  $("#slice-note").textContent = notes[step];
  grid.setAttribute("aria-label",notes[step]+" Spacing "+d+" mm.");
}
buttons("[data-step]",b => { step = Number(b.dataset.step); slice(); });
$("#pitch").oninput = slice;
slice();

// Reproduce these readings with dotnet run -c Release -- sweep swirl.
const volumes = [63.39,72.63,80.48,87.14,92.75,97.45,101.27];
buttons(".counts button", b => {
  const n = Number(b.textContent);
  const diam = (38/Math.sqrt(n)).toFixed(2);
  const volume = volumes[n-2];
  $("#variant").src = "images/"+n+".webp";
  $("#variant").alt = n+"-outlet manifold";
  $("#diameter").innerHTML = diam+" <small>mm</small>";
  $("#volume").innerHTML = volume.toFixed(2)+" <small>cm³</small>";
  $("#formula").textContent = "38 mm ÷ √"+n+" = "+diam+" mm per outlet";
  $("#insight").textContent = n===2
    ? "Two outlets use the least material in this set. Choose eight to see how the smaller branches add up."
    : "This design needs "+(volume-volumes[0]).toFixed(2)+" cm³ more material than the two-outlet version. The total opening area stays the same.";
});

$("#copy").onclick = async () => {
  const code = $("#commands");
  try {
    await navigator.clipboard.writeText(code.textContent);
    $("#copy").textContent = "Copied";
  } catch {
    const range = document.createRange();
    range.selectNodeContents(code);
    const selection = getSelection();
    selection.removeAllRanges();
    selection.addRange(range);
    $("#copy").textContent = "Selected";
  }
  setTimeout(()=>$("#copy").textContent="Copy",2000);
};

if (location.protocol !== "file:") {
  fetch("presets").then(r => r.json()).then(data => {
    if(data.swirl) $("#open-studio").hidden = false;
  }).catch(()=>{});
  fetch("geometry/0.32/manifest.json").then(r=>r.json()).then(data=>{
    if(data.layers) $("#inspect").hidden = false;
  }).catch(()=>{});
  fetch("geometry/exchanger/0.4/manifest.json").then(r=>r.json()).then(data=>{
    if(data.layers) $("#exchanger").hidden = false;
  }).catch(()=>{});
}
