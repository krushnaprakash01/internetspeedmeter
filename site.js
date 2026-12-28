const $=id=>document.getElementById(id);
const toggle=()=> $('menu').setAttribute('aria-expanded',$('links').classList.toggle('open'));
$('menu').onclick=toggle;
$('links').onclick=()=>{if($('links').classList.contains('open'))toggle()};
const shots=['01-live','02-history','03-units','04-diagnosis','05-speed'];
const captions=['Live rates and taskbar widget','Usage history and export controls','Unit conversion and download estimates','Network diagnostics','Speed test settings'];
document.querySelectorAll('.tabs button').forEach((btn,i)=>btn.onclick=()=>{
 document.querySelector('.tabs [aria-pressed=true]').setAttribute('aria-pressed','false');
 btn.setAttribute('aria-pressed','true');
 $('shot').src='images/'+shots[i]+'.png';$('shot').alt=captions[i]+' with sample data';
 $('caption').textContent=captions[i]+' · Sample data';
});
const waves=$('waves');
let mesh='<defs><linearGradient id="wave"><stop stop-color="#298bff" stop-opacity="0"/><stop offset=".45" stop-color="#298bff"/><stop offset=".8" stop-color="#14eddb"/><stop offset="1" stop-color="#49f6ae"/></linearGradient></defs>';
for(let n=0;n<40;n++)mesh+='<path d="M240 '+(640+n*3)+' Q630 '+(650-n*7)+' 860 '+(275+n*7)+' T1550 '+(230+n*5)+'" fill="none" stroke="url(#wave)" opacity=".17"/>';
waves.innerHTML=mesh;
const pt=(r,a)=>[275+r*Math.sin(a*Math.PI/180),265-r*Math.cos(a*Math.PI/180)].join(' ');
const arc=(r,a,b)=>'M'+pt(r,a)+' A'+r+' '+r+' 0 '+(b-a>180?1:0)+' 1 '+pt(r,b);
const label=(x,y,txt,size,color,weight=500)=>'<text text-anchor="middle" x="'+x+'" y="'+y+'" font-size="'+size+'" font-weight="'+weight+'" fill="'+color+'">'+txt+'</text>';
let art=`<defs>
<linearGradient id="sweep" x1="0" y1=".7" x2="1" y2=".3"><stop stop-color="#18caff"/><stop offset=".56" stop-color="#38efcf"/><stop offset="1" stop-color="#abef70"/></linearGradient>
<radialGradient id="face"><stop stop-color="#102636"/><stop offset=".84" stop-color="#091422"/><stop offset="1" stop-color="#0e2031"/></radialGradient>
<filter id="blur" x="-50%" y="-50%" width="200%" height="200%"><feGaussianBlur stdDeviation="8"/></filter></defs>
<circle cx="275" cy="265" r="244" fill="url(#face)" stroke="#233c4c"/>
<circle cx="275" cy="265" r="236" fill="none" stroke="#304757" opacity=".55"/>
<g fill="none" stroke-linecap="round"><path d="${arc(208,-125,125)}" stroke="#203043" stroke-width="14"/>
<path id="glow" stroke="url(#sweep)" stroke-width="20" filter="url(#blur)" opacity=".55"/>
<path id="speed" stroke="url(#sweep)" stroke-width="14"/></g>`;
for(let i=0;i<=100;i++){
 const a=-125+2.5*i;
 art+='<path d="M'+pt(188,a)+'L'+pt(i%10?181:173,a)+'" stroke="'+(i%10?'#526c80':'#b6ccda')+'" stroke-width="'+(i%10?1.3:2.4)+'"/>';
 if(i%10===0){const [x,y]=pt(151,a).split(' ').map(Number);art+=label(x,y+5,i*2,14,'#a9bed0')}
}
art+=`<g id="needle"><circle cx="275" cy="57" r="11" fill="#fff" filter="url(#blur)"/><circle cx="275" cy="57" r="8" fill="#fff"/></g>
<text id="big" x="275" y="277" text-anchor="middle" font-weight="650" letter-spacing="-4" font-size="72" fill="white"></text>
${label(275,311,'Mbps',20,'#a5bdd1')}
<rect x="68" y="370" width="414" height="104" rx="19" fill="#0d1b2b" stroke="#2c4356"/>
<path d="M275 392v60" stroke="#334454"/>
${label(171,406,'↓  Download',16,'#3adff7',600)}
${label(379,406,'↑  Upload',16,'#ffca58',600)}
${label(171,444,'<tspan id="down"></tspan><tspan font-size="14" fill="#a3b8cc"> Mbps</tspan>',26,'white',600)}
${label(379,444,'<tspan id="up"></tspan><tspan font-size="14" fill="#a3b8cc"> Mbps</tspan>',26,'white',600)}`;
$('dial').innerHTML=art;
let t=0,timer;
function draw(){
 const n=148.52+Math.sin(t)*10+Math.sin(t*2.6)*3, a=n*1.25-125;
 $('down').textContent=$('big').textContent=n.toFixed(2);
 $('up').textContent=(32.48+Math.sin(t*.8)*4).toFixed(2);
 for(const id of ['speed','glow'])$(id).setAttribute('d',arc(208,-125,a));
 $('needle').setAttribute('transform','rotate('+a+' 275 265)');
 t+=.055;
}
let playing=!matchMedia('(prefers-reduced-motion: reduce)').matches,visible=false;
function sync(){
 clearInterval(timer);
 $('demo').firstChild.textContent=playing?'Ⅱ':'▶';
 $('demo').setAttribute('aria-label',(playing?'Pause':'Play')+' sample animation');
 if(visible&&playing&&!document.hidden)timer=setInterval(draw,100);
}
$('demo').onclick=()=>{playing=!playing;sync()};
document.addEventListener('visibilitychange',sync);
draw();sync();
new IntersectionObserver(([e])=>{visible=e.isIntersecting;sync()}).observe($('dial'));
