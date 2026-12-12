// Mods come from mods.json, built by tools/build-mods.mjs from the folders in mods/ (details in hub.json).
let MODS = [], BUNDLE = null, SITE = "CCStudios Mod Hub";
const LANGS = {"C#":"#178600","Other":"#8b949e"};
const DAY = 864e5;
const toMod = m => ({ id:m.slug, folder:m.folder, name:m.title, type:m.type, lang:m.lang, version:m.version, game:m.gameVersion,
  author:m.author, status:m.status, file:m.download, size:m.downloadSize||0, images:m.images||[], short:m.description, topics:m.tags||[],
  files:m.files||[], about:m.about||m.description, features:m.features||[], usage:m.usage, readme:m.readme||"",
  added:m.added||0, updated:m.updated||0 });
// -----------------------------------------------------------------------

const $ = s => document.querySelector(s);
const ic = n => `<svg class="i"><use href="#${n}"/></svg>`;
const esc = s => String(s).replace(/[&<>"']/g,c=>({"&":"&amp;","<":"&lt;",">":"&gt;",'"':"&quot;","'":"&#39;"}[c]));
const fmtDate = t => t ? new Date(t).toLocaleDateString(undefined,{month:"short",day:"numeric",year:"numeric"}) : "";
const fmtSize = b => b >= 1048576 ? (b/1048576).toFixed(1)+" MB" : Math.max(1,Math.round(b/1024))+" KB";
const st = {q:"", type:"All", sort:"default"};
const SORTS = { default:["Default",()=>0], updated:["Recently updated",(a,b)=>b.updated-a.updated],
  name:["Name",(a,b)=>a.name.localeCompare(b.name)], type:["Type",(a,b)=>a.type.localeCompare(b.type)||a.name.localeCompare(b.name)] };

const pill = m => `<span class="pill">${m.status==="Released"?"Public":"Draft"}</span>`;
const badge = m => { const n = Date.now();
  return m.added && n-m.added < 14*DAY ? '<span class="badge new">New</span>' : m.updated && n-m.updated < 14*DAY ? '<span class="badge upd">Updated</span>' : ""; };
const tags = m => `<div class="topics">${m.topics.map(t=>`<button class="topic" data-tag="${esc(t)}">${esc(t)}</button>`).join("")}</div>`;
const dlBtn = (m, green) => m.file
  ? `<a class="btn${green?" g":""}" href="${esc(m.file)}" download>${ic("i-dl")}Download v${esc(m.version)}</a>`
  : `<span class="btn off">${ic("i-dl")}Not released</span>`;
const thumb = m => { const im = m.images[0]; return im ? `<a class="thumb" data-go="${m.id}" href="#${m.id}"><img src="${esc(im.src)}" alt=""></a>` : ""; };

function renderList(){
  document.title = SITE;
  if($("#gq").value !== st.q) $("#gq").value = st.q;
  const q = st.q.trim().toLowerCase();
  const list = MODS.filter(m => (st.type==="All"||m.type===st.type) &&
    (!q || (m.name+" "+m.short+" "+m.topics.join(" ")).toLowerCase().includes(q))).sort(SORTS[st.sort][1]);
  const types = ["All", ...new Set(MODS.map(m=>m.type))];
  $("#view").innerHTML = `
    <div class="bar">
      <input id="fq" placeholder="Find a mod..." value="${esc(st.q)}" aria-label="Find a mod">
      <select id="ft" aria-label="Type">${types.map(t=>`<option${t===st.type?" selected":""}>${esc(t)}</option>`).join("")}</select>
      <select id="fs" aria-label="Sort">${Object.entries(SORTS).map(([k,v])=>`<option value="${k}"${k===st.sort?" selected":""}>Sort: ${v[0]}</option>`).join("")}</select>
      ${BUNDLE ? `<a class="btn" href="${esc(BUNDLE.file)}" download>${ic("i-dl")}Download all (${BUNDLE.count})</a>` : ""}
    </div>
    <div class="list">${list.length ? list.map(m=>`
      <div class="item">
        <div class="l">${thumb(m)}<div>
          <h3><a href="#${m.id}">${esc(m.name)}</a></h3>${pill(m)}${badge(m)}
          <p>${esc(m.short)}</p>
          ${tags(m)}
          <div class="meta"><span><i class="dot" style="background:${LANGS[m.lang]||"#888"}"></i>${esc(m.lang)}</span><span>${ic("i-tag")}v${esc(m.version)}</span><span>${esc(m.type)}</span>${m.size?`<span>${fmtSize(m.size)}</span>`:""}${m.updated?`<span>Updated ${fmtDate(m.updated)}</span>`:""}</div>
        </div></div>
        ${dlBtn(m,false)}
      </div>`).join("") : `<div class="empty">${MODS.length ? "No mods match your search." : "No mods yet. Drop a mod folder into <code>mods/</code> and run <code>publish.bat</code>."}</div>`}
    </div>`;
  $("#fq").oninput = e => { st.q = e.target.value; const p = e.target.selectionStart; renderList(); const n = $("#fq"); n.focus(); n.setSelectionRange(p,p); };
  $("#ft").onchange = e => { st.type = e.target.value; renderList(); };
  $("#fs").onchange = e => { st.sort = e.target.value; renderList(); };
}

function fileRow(m, f){
  const link = f[0]==="f" && !f[1].includes(" ... ") ? `mods/${encodeURIComponent(m.folder)}/${encodeURIComponent(f[1])}` : null;
  return `<div class="file${f[0]==="d"?" dir":""}">${ic(f[0]==="d"?"i-dir":"i-file")}${link?`<a href="${link}" target="_blank" rel="noopener">${esc(f[1])}</a>`:esc(f[1])}</div>`;
}

function renderRepo(m){
  document.title = m.name + " - " + SITE;
  const imgs = m.images;
  $("#view").innerHTML = `
    <div class="repohead">${ic("i-repo")}<a class="back" href="#">Cousin Crew Studios</a><span style="color:var(--mute)">/</span><b>${esc(m.name)}</b>${pill(m)}${badge(m)}</div>
    <div class="cols">
      <div>
        ${imgs.length?`<div class="box"><div class="hd">${ic("i-img")}Preview${imgs.length>1?`<div class="seg">${imgs.map((x,i)=>`<button data-k="${i}"${i?"":' class="on"'}>${esc(x.label)}</button>`).join("")}</div>`:""}</div><div class="shot" id="shot"></div></div>`:""}
        <div class="box"><div class="hd">${ic("i-dir")}${esc(m.folder)}</div>${m.files.map(f=>fileRow(m,f)).join("")}</div>
        <div class="box"><div class="hd">${ic("i-book")}README</div>
          <div class="readme"><h1>${esc(m.name)}</h1><p>${esc(m.about)}</p>
            ${m.features.length?`<h2>Features</h2><ul>${m.features.map(f=>`<li>${esc(f)}</li>`).join("")}</ul>`:""}
            ${m.usage?`<h2>How to use</h2><ol>${m.usage.map(u=>`<li>${esc(u)}</li>`).join("")}</ol>`:""}
            <h2>Install</h2><p>Download the zip and put the folder in <code>People Playground/Mods/</code> (so you have <code>Mods/${esc(m.folder)}/mod.json</code>). Approve the mod in-game when asked.</p>
          </div></div>
        ${m.readme?`<details class="box"><summary class="hd">${ic("i-file")}README.txt</summary><pre class="raw">${esc(m.readme)}</pre></details>`:""}
      </div>
      <div class="side">
        <div class="blk"><h4>About</h4><p>${esc(m.short)}</p>${tags(m)}</div>
        <div class="blk"><h4>Releases</h4>${m.file?`<div class="rel">${ic("i-tag")}<b>v${esc(m.version)}</b><span class="lat">Latest</span>${m.size?`<span class="sz">${fmtSize(m.size)}</span>`:""}</div><div style="margin-top:10px">${dlBtn(m,true)}</div>`:`<p style="color:var(--mute)">No releases published</p>`}</div>
        <div class="blk"><h4>Details</h4><div class="meta det"><span>Author: <b>${esc(m.author||"Cousin Crew Studios")}</b></span><span>Game version: <b>${esc(m.game)}</b></span><span>Mod version: <b>${esc(m.version)}</b></span>${m.updated?`<span>Updated: <b>${fmtDate(m.updated)}</b></span>`:""}</div></div>
        <div class="blk"><h4>Languages</h4><div class="langbar"><i style="width:100%;background:${LANGS[m.lang]||"#888"}"></i></div><div class="meta"><span><i class="dot" style="background:${LANGS[m.lang]||"#888"}"></i><b style="color:var(--text)">${esc(m.lang)}</b> 100%</span></div></div>
      </div>
    </div>`;
  if(imgs.length){
    const show = k => { $("#shot").innerHTML = `<img src="${esc(imgs[k].src)}" alt="${esc(m.name)}">`;
      document.querySelectorAll(".seg button").forEach(b=>b.classList.toggle("on",b.dataset.k==k)); };
    document.querySelectorAll(".seg button").forEach(b=>b.onclick=()=>show(b.dataset.k));
    show(0);
  }
  window.scrollTo(0,0);
}

function go(id){ try{ history.replaceState(null,"",id?"#"+id:location.pathname+location.search); }catch(e){} route(id); }
function route(id){
  if(id===undefined) id = location.hash.slice(1);
  const m = MODS.find(x=>x.id===id);
  m ? renderRepo(m) : renderList();
}

document.addEventListener("click",e=>{
  const t = e.target.closest("button.topic[data-tag]");
  if(t){ st.q = t.dataset.tag; st.type = "All"; go(""); window.scrollTo(0,0); return; }
  const a = e.target.closest("a[data-go],a.back,h3 a"); if(!a) return;
  e.preventDefault(); go(a.dataset.go || (a.getAttribute("href")||"").slice(1));
});
document.addEventListener("keydown",e=>{
  const g = $("#gq");
  if(e.key==="/" && !/INPUT|SELECT|TEXTAREA/.test(document.activeElement.tagName)){ e.preventDefault(); g.focus(); }
  else if(e.key==="Escape" && document.activeElement===g){ g.value = ""; st.q = ""; g.blur(); if(!location.hash) renderList(); }
});
$("#home").onclick = () => go("");
$("#gq").addEventListener("input",e=>{ st.q = e.target.value; if(location.hash) go(""); else renderList(); });
window.addEventListener("hashchange",()=>route());

const local = location.protocol === "file:";
fetch("mods.json",{cache:"no-cache"}).then(r=>{ if(!r.ok) throw new Error(r.status); return r.json(); })
  .then(d=>{ MODS = (d.mods||[]).map(toMod); BUNDLE = d.bundle||null; if(d.site&&d.site.title) SITE = d.site.title;
    $("#cnt").textContent = MODS.length; route(); })
  .catch(()=>{ $("#view").innerHTML = `<div class="empty">${local ? "Browsers block reading <code>mods.json</code> from a double-clicked file. Double-click <code>preview.bat</code> instead." : "<code>mods.json</code> is missing. Run <code>publish.bat</code> to rebuild and upload it."}</div>`; });
