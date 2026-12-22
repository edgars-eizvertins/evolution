import {G,Sprites,drawCreature,hueOf} from './creature.js';
import {PlanetMap} from './map.js';

const $=id=>document.getElementById(id),num=v=>Math.round(v).toLocaleString('en'),deg=v=>`${Math.round(v)} °C`,pct=v=>`${Math.round(v*100)}%`;
const make=(tag,text,props={})=>Object.assign(document.createElement(tag),text===undefined?{}:{textContent:text},props);
const TRAITS=[['Speed','speed'],['Fur','insulation'],['Heat range','tolerance'],['Meat in diet','diet'],['Leaf eating','browse'],['Water life','aquatic'],['Attack','attack'],['Armour','armour'],['Senses','sense'],['Fear','fear'],['Herding','herding'],['Roaming','roaming'],['Litter size','litter'],['Baby size','investment'],['Lifespan','lifespan']];

const sprites=new Sprites(),map=new PlanetMap($('map'),sprites,pick);
let socket,planet,species=[],state={speed:0,paused:false},view=null,creature=null,rate=[],alive=1,resume=null;

function send(type,value){if(socket?.readyState===1)socket.send(JSON.stringify({type,value}))}
function notice(text){$('notice').hidden=!text;$('notice').textContent=text||''}

function connect(){
  socket=new WebSocket(`${location.protocol==='https:'?'wss':'ws'}://${location.host}/live`);socket.binaryType='arraybuffer';
  socket.onopen=()=>notice('');
  socket.onmessage=e=>typeof e.data==='string'?onText(JSON.parse(e.data)):onBinary(e.data);
  socket.onclose=()=>{notice('Lost connection to the planet. Trying again…');setTimeout(connect,1500)};
}

function onBinary(b){
  const h=new DataView(b),kind=h.getUint32(0,true),tick=h.getUint32(4,true),n=h.getUint32(8,true);
  if(kind===2)return map.setGround(new Uint8Array(b,16,n),new Uint8Array(b,16+n,n),new Uint8Array(b,16+2*n,n));
  map.setFrame(n,new Uint32Array(b,16,n),new Uint16Array(b,16+4*n,n),new Uint16Array(b,16+6*n,n),new Uint8Array(b,16+8*n,n));
  $('year').textContent=`Year ${num(Math.floor(tick/planet.yearLength))}, ${season(tick)}`;
  $('generation').textContent=num(h.getFloat32(12,true));$('creatures').textContent=num(n);
  alive=n;if(!n)notice('All life on this planet has died out. Start a new planet to try again.');
  const now=performance.now();rate.push([now,tick]);while(rate.length>2&&now-rate[0][0]>2500)rate.shift();showRate();
}
/** The seasons are named for the northern half, which is the top of the map. */
function season(tick){if(planet.tilt<4)return 'no seasons';return ['autumn','winter','spring','summer'][Math.floor(((tick/planet.yearLength+.125)%1)*4)]}
function showRate(){
  const [a,b]=[rate[0],rate.at(-1)],y=rate.length>1?(b[1]-a[1])/planet.yearLength/((b[0]-a[0])/1000):0;
  $('rate').textContent=state.paused?'Paused':!alive?'Ended':y>0?y<.95?`${num(y*60)} ${Math.round(y*60)===1?'year':'years'}/min`:`${y<10?y.toFixed(1):num(y)} years/s`:'';
}

function onText(m){
  if(m.type==='planet'){planet=m;rate=[];view=creature=resume=null;species=[];alive=1;notice('');map.setPlanet(m);
    $('title').textContent=`Planet ${m.seed}`;$('climate').textContent=`${deg(m.temperature)} average, ${pct(m.water)} water, gravity ${m.gravity.toFixed(1)}`;showDetail()}
  else if(m.type==='state'){state=m;rate=[];map.pace(m.ticksPerSecond);$('pause').classList.toggle('paused',m.paused);$('pause').setAttribute('aria-label',m.paused?'Play':'Pause');
    document.querySelectorAll('[data-speed]').forEach(b=>b.setAttribute('aria-pressed',+b.dataset.speed===m.speed));showRate()}
  else if(m.type==='species'){species=m.list;sprites.update(species);showList();if(view?.kind==='species')showDetail()}
  else if(m.type==='creature'&&view?.kind==='creature'&&m.id===view.id){creature=m.dead?{...creature,dead:true}:m;showDetail()}
}

// ---- Species list ----
const rows=new Map();
function showList(){
  const common=species.filter(s=>s.count>=25);$('speciesCount').textContent=common.length;
  const keep=new Set(common.map(s=>s.id));for(const [id,r] of rows)if(!keep.has(id)){r.li.remove();rows.delete(id)}
  common.forEach((s,i)=>{
    let r=rows.get(s.id);
    if(!r){const li=make('li'),b=make('button'),pic=make('canvas',undefined,{width:88,height:88}),name=make('b'),count=make('i'),niche=make('small');b.append(pic,name,count,niche);b.onclick=()=>view?.kind==='species'&&view.id===s.id?close():open({kind:'species',id:s.id});li.append(b);rows.set(s.id,r={li,b,pic,name,count,niche})}
    r.name.textContent=s.name;r.count.textContent=num(s.count);r.niche.textContent=s.niche;r.b.setAttribute('aria-pressed',map.species===s.id);
    const art=sprites.get(s.id);if(art&&r.key!==art.key){r.key=art.key;const c=r.pic.getContext('2d');c.clearRect(0,0,88,88);c.drawImage(art.right,0,0,88,88)}
    if($('species').children[i]!==r.li)$('species').insertBefore(r.li,$('species').children[i]||null)});
  const rare=species.length-common.length;$('rare').textContent=rare?`Plus ${rare} rare species with fewer than 25 creatures.`:'';
}

// ---- One species or one creature up close ----
function pick(hit){hit?open({kind:'creature',id:hit.id,species:hit.species}):close()}
/** A life lasts only seconds at high speed, so following one creature slows time down until you let go. */
function slow(on){
  const set=speed=>{const paused=state.paused;send('speed',speed);if(paused)send('pause',1)};   // choosing a speed also starts time, so stop it again
  if(on&&state.speed>0){resume??=state.speed;set(0)}
  else if(!on&&resume!==null){if(state.speed===0)set(resume);resume=null}
}
function open(v){view=v;creature=null;slow(v.kind==='creature');map.selected=v.kind==='creature'?v.id:-1;map.species=v.kind==='species'?v.id:-1;send('watch',map.selected);showDetail();showList();document.querySelector('aside').scrollTop=0}
function close(){view=creature=null;slow(false);map.selected=map.species=-1;send('watch',-1);showDetail();showList()}

let shown='';
function showDetail(){
  const box=$('detail'),one=view?.kind==='creature';box.hidden=!view;if(!view){shown='';return}
  const s=species.find(s=>s.id===(one?creature?.species??view.species:view.id)),genes=one?creature?.genes??s?.genes:s?.genes;
  // Build the panel once per selection, then only change the numbers, so buttons stay clickable.
  const key=view.kind+view.id;
  if(shown!==key){shown=key;box.replaceChildren();
    const top=make('div',undefined,{className:'top'}),head=make('div'),x=make('button','Close');head.append(make('h2','',{id:'dName'}),make('p','',{id:'dKind'}));x.onclick=close;top.append(head,x);
    const pic=make('canvas',undefined,{id:'dPic',width:340,height:340}),facts=make('dl',undefined,{className:'facts',id:'dFacts'}),bars=make('div',undefined,{id:'dBars'}),row=make('div',undefined,{className:'row'});
    if(one){const b=make('button','Show its species');b.onclick=()=>open({kind:'species',id:creature?.species??view.species});row.append(b)}
    else{const b=make('button','Pick one to follow');b.onclick=()=>{const mine=[];for(let i=0;i<map.n;i++)if(map.sp[i]===view.id)mine.push(i);if(mine.length){const i=mine[Math.random()*mine.length|0];map.cam.x=map.X[i];map.cam.y=map.Y[i];map.cam.z=Math.max(map.cam.z,34);map.hold();open({kind:'creature',id:map.ids[i],species:view.id})}};row.append(b)}
    box.append(top,pic,facts,row,bars)}
  $('dName').textContent=s?.name??(one?'Unknown species':'Extinct');
  $('dKind').textContent=one?creature?.dead?'This creature has died.':'One creature':s?s.niche:'This species has died out.';
  if(!genes)return;
  const c=$('dPic').getContext('2d');c.clearRect(0,0,340,340);c.globalAlpha=creature?.dead?.35:1;drawCreature(c,genes,hueOf(s?.id??view.species??view.id),340);
  const facts=one&&!creature?.genes?[]:one?[['Age',`${(creature.age/planet.yearLength).toFixed(1)} years`],['Generation',num(creature.generation)],['Weight',creature.mass<creature.adultMass*.97?`${creature.mass.toFixed(1)}, growing to ${creature.adultMass.toFixed(1)}`:creature.mass.toFixed(1)],['Food stored',pct(creature.energy)],['Temperature here',deg(creature.temperature)],['Comfortable at',`${Math.round(creature.comfort-creature.comfortWidth)} to ${Math.round(creature.comfort+creature.comfortWidth)} °C`]]
    :[['Creatures',num(s.count)],['Appeared',`year ${num(s.bornYear)}`],['Evolved from',s.parent??'the first life'],['Adult weight',s.mass.toFixed(1)],['Lives at',`${deg(s.home)} on average`],['Body suits',deg(s.comfort)]];
  $('dFacts').replaceChildren(...facts.flatMap(([a,b])=>[make('dt',a),make('dd',b)]));
  $('dBars').replaceChildren(...TRAITS.map(([label,g])=>{const r=make('div',undefined,{className:'bar'}),t=make('div'),f=make('i');f.style.width=pct(genes[G[g]]);t.append(f);r.append(make('span',label),t,make('span',pct(genes[G[g]])));return r}));
}

// ---- Controls ----
$('pause').onclick=()=>send('pause',state.paused?0:1);
document.querySelectorAll('[data-speed]').forEach(b=>b.onclick=()=>{resume=null;send('speed',+b.dataset.speed)});
document.querySelectorAll('[data-zoom]').forEach(b=>b.onclick=()=>map.zoomBy(+b.dataset.zoom));
addEventListener('keydown',e=>{if($('planetDialog').open||e.target.closest('input,button'))return;if(e.key===' '){e.preventDefault();$('pause').click()}else if('12345'.includes(e.key))document.querySelector(`[data-speed="${e.key-1}"]`).click();else if(e.key==='Escape')close()});
const lucky=()=>$('seed').value=1+Math.floor(Math.random()*999999);
$('newPlanet').onclick=()=>{lucky();$('planetDialog').returnValue='';$('planetDialog').showModal()};
$('random').onclick=lucky;
$('planetDialog').onclose=()=>{if($('planetDialog').returnValue==='start')send('planet',+$('seed').value)};
connect();
