const video=document.getElementById('video');
const statusText=document.getElementById('status');
const id=new URLSearchParams(location.search).get('id');
let isCapturing=false,isStopped=false,pairingPending=false,starting=false;
const port=chrome.runtime.connect({name:'preview:'+id});
function showError(e){pendingPin=false;pinFeedback.textContent=e.message;updateButtons();}
async function call(action,extra={}){const r=await chrome.runtime.sendMessage({target:'offscreen',id,action,...extra});if(!r?.ok)throw new Error(r?.error||'Capture unavailable');return r;}
async function startEncoder(region){if(pairingPending)return;pairingPending=true;updateButtons();try{const key='screenPinPairingToken';let token=(await chrome.storage.local.get(key))[key];if(!token)token=prompt('Enter ScreenPin pairing token:')?.trim();if(!token)return;if(!/^[0-9a-fA-F]{64}$/.test(token))throw new Error('Invalid pairing key');starting=true;await call('pin',{token,region,quality:document.getElementById('quality').value});}catch(e){starting=false;showError(e);}finally{pairingPending=false;updateButtons();}}
function initialize(){port.onMessage.addListener(m=>{if(m.type==='frame'){video.src=m.url;document.getElementById('resolution').textContent=m.width+' × '+m.height;isCapturing=true;updateButtons();}else if(m.type==='state'){sessionReady=m.ready;starting=false;isStopped=m.stopped;isCapturing=!m.stopped;pinFeedback.textContent=m.message||'';statusText.textContent=m.stopped?'Stopped':'Capturing';updateButtons();}else if(m.type==='pinResult'){pendingPin=false;pinFeedback.textContent=m.ok?'Pin added':'Cannot add pin';updateButtons();}else if(m.type==='statistics'){document.getElementById('fps').textContent=m.encodedFps.toFixed(1)+' FPS';}});port.onDisconnect.addListener(()=>{isStopped=true;updateButtons();});document.getElementById('sourceTitle').textContent=new URLSearchParams(location.search).get('title')||'Browser tab';document.getElementById('doneButton').onclick=()=>window.close();document.getElementById('stopButton').onclick=()=>call('stop').catch(showError);updateButtons();}
const overlay = document.getElementById("selectionOverlay");
const rectangle = document.getElementById("selectionRect");
const pinAll = document.getElementById("pinAll");
const pinRegion = document.getElementById("pinRegion");
let selection = null, anchor = null, pointer = null;
let sessionReady = false, pendingPin = false;
const pinFeedback = document.getElementById("pinFeedback");
function requestPin(region = null) {
    if (!sessionReady) { startEncoder(region); return; }
    if (!sessionReady || pendingPin) return;
    pendingPin = true;
    pinFeedback.textContent = "Adding pin...";
    updateButtons();
    call("addPin", {region:region ?? [0,0,10000,10000]}).catch(showError);
}
function updateButtons() {
    pinAll.disabled = !isCapturing || isStopped || pairingPending || pendingPin || starting;
    document.getElementById("doneButton").disabled = !sessionReady;
    pinAll.textContent = sessionReady ? "Add entire tab" : "Pin entire tab";
    pinRegion.textContent = sessionReady ? "Add region" : "Pin region";
    document.getElementById("quality").disabled = sessionReady;
    pinRegion.disabled = pinAll.disabled || !selection;
}
function videoBounds() {
    const r = overlay.getBoundingClientRect();
    if (!video.naturalWidth || !video.naturalHeight || !r.width || !r.height) return null;
    const scale = Math.min(r.width / video.naturalWidth, r.height / video.naturalHeight);
    const w = video.naturalWidth * scale, h = video.naturalHeight * scale;
    return { x: (r.width-w)/2, y: (r.height-h)/2, w, h, r };
}
function point(e, inside = false) {
    const b = videoBounds(); if (!b) return null;
    const x = (e.clientX-b.r.left-b.x)/b.w, y = (e.clientY-b.r.top-b.y)/b.h;
    if (inside && (x<0 || x>1 || y<0 || y>1)) return null;
    return [Math.round(Math.max(0,Math.min(1,x))*10000), Math.round(Math.max(0,Math.min(1,y))*10000)];
}
function drawSelection() {
    const b = videoBounds();
    rectangle.hidden = !selection || !b;
    if (rectangle.hidden) return;
    const [l,t,r,d] = selection;
    Object.assign(rectangle.style, {left:`${b.x+l*b.w/10000}px`, top:`${b.y+t*b.h/10000}px`, width:`${(r-l)*b.w/10000}px`, height:`${(d-t)*b.h/10000}px`});
}
overlay.addEventListener("pointerdown", e => {
    if (!isCapturing || e.button !== 0 || pointer !== null) return;
    anchor = point(e,true); if (!anchor) return;
    pointer = e.pointerId; overlay.setPointerCapture(pointer); selection = null; drawSelection(); updateButtons();
});
function move(e) {
    if (pointer !== e.pointerId || !anchor) return;
    const p = point(e); if (!p) return;
    selection = [Math.min(anchor[0],p[0]),Math.min(anchor[1],p[1]),Math.max(anchor[0],p[0]),Math.max(anchor[1],p[1])];
    drawSelection();
}
overlay.addEventListener("pointermove", move);
overlay.addEventListener("pointerup", e => {
    if (pointer !== e.pointerId) return;
    move(e); pointer = null; anchor = null;
    if (selection && (selection[2]-selection[0]<50 || selection[3]-selection[1]<50)) selection = null;
    drawSelection(); updateButtons();
});
overlay.addEventListener("lostpointercapture", () => { if(pointer !== null){pointer=null;anchor=null;selection=null;drawSelection();updateButtons();} });
new ResizeObserver(drawSelection).observe(overlay);
video.addEventListener("load", drawSelection);
pinAll.addEventListener("click", () => requestPin());
pinRegion.addEventListener("click", () => { if(selection) requestPin(selection); });
initialize();