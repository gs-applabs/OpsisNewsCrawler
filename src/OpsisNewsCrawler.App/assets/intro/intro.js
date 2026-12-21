'use strict';
// The captions are baked into the per-app video (in Greek); only the Skip and sound labels are translated here.
const strings={greek:'Παράλειψη',english:'Skip',german:'Überspringen',french:'Passer',spanish:'Omitir',korean:'건너뛰기',chinese:'跳过',italian:'Salta',russian:'Пропустить',japanese:'スキップ',portuguese:'Ignorar',turkish:'Atla',arabic:'تخطٍّ',hindi:'छोड़ें'};
const requested=new URLSearchParams(location.search).get('lang');const lang=Object.hasOwn(strings,requested)?requested:'english';
const video=document.getElementById('intro'),button=document.getElementById('skip'),sound=document.getElementById('sound');
const stage=document.getElementById('stage'),volume=document.getElementById('volume');
const r7=new URLSearchParams(location.search).get('rev')==='r7';
if(r7){video.src='intro-r7.mp4';video.poster='poster-r7.png';stage.classList.add('r7');}
const tags={greek:'el',english:'en',german:'de',french:'fr',spanish:'es',korean:'ko',chinese:'zh',italian:'it',russian:'ru',japanese:'ja',portuguese:'pt',turkish:'tr',arabic:'ar',hindi:'hi'};
document.documentElement.lang=tags[lang];
const volumeLabels={greek:'Ένταση ήχου',english:'Volume',german:'Lautstärke',french:'Volume',spanish:'Volumen',korean:'볼륨',chinese:'音量',italian:'Volume',russian:'Громкость',japanese:'音量',portuguese:'Volume',turkish:'Ses düzeyi',arabic:'مستوى الصوت',hindi:'ध्वनि स्तर'};
volume.setAttribute('aria-label',volumeLabels[lang]);volume.title=volumeLabels[lang];
const soundLabels={greek:['Σίγαση','Ενεργοποίηση ήχου'],english:['Mute','Unmute'],german:['Stummschalten','Ton einschalten'],french:['Couper le son','Activer le son'],spanish:['Silenciar','Activar sonido'],korean:['음소거','음소거 해제'],chinese:['静音','取消静音'],italian:['Disattiva audio','Attiva audio'],russian:['Выключить звук','Включить звук'],japanese:['ミュート','ミュート解除'],portuguese:['Silenciar','Ativar som'],turkish:['Sesi kapat','Sesi aç'],arabic:['كتم الصوت','تشغيل الصوت'],hindi:['ध्वनि बंद करें','ध्वनि चालू करें']};
function updateSound(){const label=soundLabels[lang][video.muted?1:0];sound.textContent=video.muted?'🔇':'🔊';sound.title=label;sound.setAttribute('aria-label',label);sound.setAttribute('aria-pressed',String(video.muted));}
video.volume=.72;updateSound();sound.addEventListener('click',()=>{video.muted=!video.muted;updateSound();});
volume.addEventListener('input',()=>{video.volume=Math.max(0,Math.min(1,Number(volume.value)/100));if(video.volume>0)video.muted=false;updateSound();});
button.textContent=strings[lang]+' ⏵';button.dir=lang==='arabic'?'rtl':'ltr';
let finished=false;
function done(reason){if(finished)return;finished=true;video.pause();window.chrome?.webview?.postMessage(reason);}
button.addEventListener('click',()=>done('skip'));document.addEventListener('keydown',e=>{if(e.key==='Escape'||(e.code==='Space'&&!e.target.closest('button,input'))){e.preventDefault();done('skip');}});video.addEventListener('ended',()=>done('ended'));video.addEventListener('error',()=>done('error'));
if(matchMedia('(prefers-reduced-motion: reduce)').matches){video.muted=true;document.getElementById('audio-controls').hidden=true;video.pause();document.getElementById('stage').classList.add('still');setTimeout(()=>done('ended'),3000);}else{video.play().catch(()=>{if(finished)return;video.muted=true;updateSound();video.play().catch(()=>done('error'));});}
