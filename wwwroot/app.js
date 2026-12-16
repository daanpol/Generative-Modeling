import { createViewer } from "./viewer.js";

const $ = selector => document.querySelector(selector);
const fields = [
  ["outlets", "Outlets", 2, 8, 1, ""],
  ["inlet", "Inlet bore", 26, 44, 1, "mm"],
  ["spread", "Outlet circle radius", 36, 56, 1, "mm"],
  ["height", "Height", 84, 128, 1, "mm"],
  ["twist", "Twist", -100, 100, 1, "°"],
  ["wall", "Wall thickness", 1.8, 3.2, 0.1, "mm"]
];
let presets, viewer, design, preset = "swirl", view = "Body";
let busy = false, pending = false, timer;
const status = $("#status");
const download = $("#export");

function message(text, error = false) {
  status.textContent = text;
  status.classList.toggle("error", error);
}

// Show the centre lines in plan view on each preset button.
function symbol({ outlets, twist }) {
  let paths = "";
  for (let i = 0; i < outlets; i++) {
    const a = i * 2 * Math.PI / outlets;
    const b = a - twist * Math.PI / 180;
    const x = 22 + 17 * Math.cos(a), y = 22 - 17 * Math.sin(a);
    paths += `<path d="M22 22 Q${22 + 14 * Math.cos(b)} ${22 - 14 * Math.sin(b)} ${x} ${y}"/>
              <circle cx="${x}" cy="${y}" r="3" fill="white"/>`;
  }
  return `<svg viewBox="0 0 44 44" aria-hidden="true">${paths}<circle cx="22" cy="22" r="4.5" fill="white"/></svg>`;
}

function select(name) {
  preset = name;
  design = { ...presets[name] };
  for (const [key] of fields) {
    const range = $("#" + key);
    range.value = design[key];
    update(range);
  }
  viewer.reset(view);
  requestPreview();
}

function update(range) {
  const n = range.valueAsNumber;
  design[range.id] = n;
  $("#" + range.id + "-value").value = n;
  range.style.setProperty("--pos", 100 * (n - range.min) / (range.max - range.min) + "%");
  const matches = fields.every(([key]) => design[key] === presets[preset][key]);
  for (const button of $("#presets").children)
    button.setAttribute("aria-pressed", matches && button.dataset.name === preset);
  download.disabled = true;
}

function controls() {
  for (const [name, defaults] of Object.entries(presets)) {
    const button = document.createElement("button");
    button.dataset.name = name;
    button.innerHTML = symbol(defaults) + name;
    button.onclick = () => select(name);
    $("#presets").append(button);
  }

  for (const [key, title, min, max, step, unit] of fields) {
    const field = document.createElement("div");
    const attrs = `min="${min}" max="${max}" step="${step}"`;
    field.innerHTML = `
      <div class="row"><label for="${key}">${title}</label>
      <div class="value"><input id="${key}-value" type="number" aria-label="${title} ${unit}" ${attrs}><span>${unit}</span></div></div>
      <input id="${key}" type="range" ${attrs}>`;
    $("#fields").append(field);
    const range = $("#" + key);
    const number = $("#" + key + "-value");
    range.oninput = () => update(range);
    range.onchange = requestPreview;
    number.onchange = () => {
      range.value = number.value || design[key];
      update(range);
      requestPreview();
    };
  }
  for (const button of document.querySelectorAll("[data-view]")) {
    button.onclick = () => {
      if (view === button.dataset.view) return;
      view = button.dataset.view;
      for (const item of document.querySelectorAll("[data-view]"))
        item.setAttribute("aria-pressed", item === button);
      viewer.reset(view);
      requestPreview();
    };
  }
  $("#home").onclick = () => viewer.reset(view);
  $("#plus").onclick = () => viewer.zoom(1.2);
  $("#minus").onclick = () => viewer.zoom(1 / 1.2);
  $("#reset").onclick = () => select(preset);
  download.onclick = () => generate(true);
}

// At most one PicoGK operation runs at a time. Coalesce edits made during a build.
function requestPreview() {
  pending = true;
  download.disabled = true;
  clearTimeout(timer);
  timer = setTimeout(() => generate(false), 120);
}

async function generate(exporting) {
  if (busy || (!exporting && !pending)) return;
  busy = true;
  pending = false;
  download.disabled = true;
  const job = { design: { ...design }, view, pitch: exporting ? 0.3 : 0.6 };
  message(exporting ? "Building fine STL…" : "Generating " + view.toLowerCase() + "…");
  try {
    const response = await fetch("/model", {
      method: "POST",
      headers: { "Content-Type": "application/json" },
      body: JSON.stringify(job)
    });
    if (!response.ok) throw new Error(await response.text() || "Generation failed. Reset to retry.");
    if (exporting) {
      const link = document.createElement("a");
      link.href = URL.createObjectURL(await response.blob());
      const name = "manifold-" + job.design.outlets;
      link.download = `${name}-${job.view.toLowerCase()}.stl`;
      link.click();
      setTimeout(() => URL.revokeObjectURL(link.href), 60000);
    } else {
      const stl = await response.arrayBuffer();
      if (pending) return;
      viewer.display(stl, job);
      $("#diameter").textContent = (job.design.inlet / Math.sqrt(job.design.outlets)).toFixed(2) + " mm";
      $("#volume-label").textContent = job.view + " volume";
      $("#volume").textContent = Number(response.headers.get("X-Volume-Cm3")).toFixed(1) + " cm³";
    }
    message("");
    download.disabled = pending;
  } catch (e) {
    message(e.message, true);
    download.disabled = !exporting || pending;
  } finally {
    busy = false;
    if (pending) generate(false);
  }
}

try {
  viewer = createViewer($("canvas"));
  presets = await (await fetch("/presets")).json();
  controls();
  select(preset);
} catch (e) {
  message(e.message, true);
}
