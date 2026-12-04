'use strict';
// The captions are baked into the per-app video (in Greek); only the Skip and sound labels are translated here.
const strings={greek:'Παράλειψη',english:'Skip',german:'Überspringen',french:'Passer',spanish:'Omitir',korean:'건너뛰기',chinese:'跳过',italian:'Salta',russian:'Пропустить',japanese:'スキップ',portuguese:'Ignorar',turkish:'Atla',arabic:'تخطٍّ',hindi:'छोड़ें'};
const requested=new URLSearchParams(location.search).get('lang');const lang=Object.hasOwn(strings,requested)?requested:'english';
const video=document.getElementById('intro'),button=document.getElementById('skip'),sound=document.getElementById('sound');
const soundLabels={greek:['Σίγαση','Ενεργοποίηση ήχου'],english:['Mute','Unmute'],german:['Stummschalten','Ton einschalten'],french:['Couper le son','Activer le son'],spanish:['Silenciar','Activar sonido'],korean:['음소거','음소거 해제'],chinese:['静音','取消静音'],italian:['Disattiva audio','Attiva audio'],russian:['Выключить звук','Включить звук'],japanese:['ミュート','ミュート解除'],portuguese:['Silenciar','Ativar som'],turkish:['Sesi kapat','Sesi aç'],arabic:['كتم الصوت','تشغيل الصوت'],hindi:['ध्वनि बंद करें','ध्वनि चालू करें']};
function updateSound(){const label=soundLabels[lang][video.muted?1:0];sound.textContent=video.muted?'🔇':'🔊';sound.title=label;sound.setAttribute('aria-label',label);sound.setAttribute('aria-pressed',String(video.muted));}
video.volume=.72;updateSound();sound.addEventListener('click',()=>{video.muted=!video.muted;updateSound();});
button.textContent=strings[lang]+' ⏵';button.dir=lang==='arabic'?'rtl':'ltr';
let finished=false;
function done(reason){if(finished)return;finished=true;video.pause();window.chrome?.webview?.postMessage(reason);}
button.addEventListener('click',()=>done('skip'));document.addEventListener('keydown',e=>{if(e.key==='Escape')done('skip');});video.addEventListener('ended',()=>done('ended'));video.addEventListener('error',()=>done('error'));
if(matchMedia('(prefers-reduced-motion: reduce)').matches){video.muted=true;sound.hidden=true;video.pause();document.getElementById('stage').classList.add('still');setTimeout(()=>done('ended'),3000);}else{video.play().catch(()=>{if(finished)return;video.muted=true;updateSound();video.play().catch(()=>done('error'));});}
