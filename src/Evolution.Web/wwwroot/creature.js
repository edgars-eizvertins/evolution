// Draws a creature from its genes, so evolution can be seen. Same order as the Gene enum in Evolution.Core.
export const G={size:0,speed:1,insulation:2,tolerance:3,diet:4,browse:5,aquatic:6,attack:7,armour:8,sense:9,litter:10,investment:11,lifespan:12,fear:13,herding:14,roaming:15,mutability:16};

export const hueOf=id=>(id*137.508+28)%360;
export const colorOf=id=>`hsl(${hueOf(id)} 68% 60%)`;

/** Facing right, inside a square of `s` pixels. */
export function drawCreature(c,g,hue,s){
  const col=(l,sat=60,a=1)=>`hsl(${hue} ${sat}% ${l}% / ${a})`,out=col(17,45);
  const water=g[G.aquatic],land=1-water,meat=g[G.diet],fur=g[G.insulation];
  c.save();c.scale(s/100,s/100);c.lineCap=c.lineJoin='round';c.lineWidth=2.4;c.strokeStyle=out;
  const len=25+g[G.speed]*8,tall=18-g[G.speed]*5+fur*4,cx=44,cy=55;                  // fast bodies are long and slim
  const legs=Math.max(0,land-.3)/.7;
  const shape=(path,fill)=>{c.beginPath();path();c.fillStyle=fill;c.fill();c.stroke()};

  // Tail: a fin in water, a thin tail on land.
  if(water>.4){const f=9+water*11;shape(()=>{c.moveTo(cx-len+4,cy);c.quadraticCurveTo(cx-len-8,cy-4,cx-len-13,cy-f);c.quadraticCurveTo(cx-len-9,cy,cx-len-13,cy+f);c.quadraticCurveTo(cx-len-8,cy+4,cx-len+4,cy)},col(46))}
  else{c.beginPath();c.moveTo(cx-len+3,cy-2);c.quadraticCurveTo(cx-len-10,cy-3,cx-len-13,cy-15);c.lineWidth=6;c.stroke();c.strokeStyle=col(46);c.lineWidth=2.6;c.stroke();c.strokeStyle=out;c.lineWidth=2.4}

  // Legs grow with life on land, longer for runners.
  if(legs>.05){const l=(9+g[G.speed]*17)*legs+tall*.6;
    for(const [x,shade] of [[-.52,34],[.36,34],[-.74,46],[.56,46]]){const lx=cx+x*len;c.beginPath();c.moveTo(lx,cy+tall*.45);c.lineTo(lx+1,cy+tall*.45+l);c.lineWidth=8;c.strokeStyle=out;c.stroke();c.lineWidth=4.4;c.strokeStyle=col(shade);c.stroke()}
    c.strokeStyle=out;c.lineWidth=2.4}

  // Fur: a fringe that gets longer with insulation.
  if(fur>.3){const h=(fur-.3)*15;c.beginPath();for(let a=0;a<Math.PI*2;a+=.21){const x=Math.cos(a),y=Math.sin(a);c.moveTo(cx+x*len*.95,cy+y*tall*.95);c.lineTo(cx+x*(len+h)-h*.45,cy+y*(tall+h)+h*.2)}c.lineWidth=3.2;c.strokeStyle=col(33,38);c.stroke();c.strokeStyle=out;c.lineWidth=2.4}

  // Back fin for swimmers.
  if(water>.5)shape(()=>{c.moveTo(cx-10,cy-tall+3);c.quadraticCurveTo(cx-7,cy-tall-13*water,cx-15,cy-tall-15*water);c.quadraticCurveTo(cx+9,cy-tall-11*water,cx+12,cy-tall+4)},col(46));

  // Leaf eaters on land have long necks.
  const reach=land>.5?g[G.browse]:0,hx=cx+len+4+reach*3,hy=cy-7-reach*30,r=11+g[G.sense]*2;
  if(reach>.1){c.beginPath();c.moveTo(cx+len*.62,cy-3);c.quadraticCurveTo(cx+len*.95,cy-8,hx-2,hy+3);c.lineWidth=14;c.stroke();c.lineWidth=9.6;c.strokeStyle=col(56);c.stroke();c.strokeStyle=out;c.lineWidth=2.4}

  shape(()=>c.ellipse(cx,cy,len,tall,0,0,7),col(57));
  c.save();c.beginPath();c.ellipse(cx,cy,len-1.2,tall-1.2,0,0,7);c.clip();c.beginPath();c.ellipse(cx+2,cy+tall*.8,len*.95,tall*.72,0,0,7);c.fillStyle=col(76,48,.75);c.fill();c.restore();

  // Armour: plates along the back.
  if(g[G.armour]>.15){const n=3+Math.round(g[G.armour]*4),h=4+g[G.armour]*13;for(let i=0;i<n;i++){const a=Math.PI*(1.22+.56*i/(n-1)),x=cx+Math.cos(a)*len,y=cy+Math.sin(a)*tall;shape(()=>{c.moveTo(x-5,y+2);c.lineTo(x-1,y-h);c.lineTo(x+5,y+2);c.closePath()},col(36,28))}}

  // Side fin.
  if(water>.4)shape(()=>{c.moveTo(cx+8,cy+3);c.quadraticCurveTo(cx+3,cy+9+12*water,cx-9,cy+8+11*water);c.quadraticCurveTo(cx-6,cy+5,cx-1,cy+2)},col(46));

  // Head, with a longer jaw and teeth for meat eaters.
  const jaw=4+meat*11;
  shape(()=>{c.moveTo(hx-r*.6,hy-r*.8);c.quadraticCurveTo(hx+r*.5,hy-r*1.15,hx+r*.7+jaw,hy+1);c.quadraticCurveTo(hx+r*.6+jaw,hy+r*.75,hx+2,hy+r*.85);c.quadraticCurveTo(hx-r*1.15,hy+r*.7,hx-r*.6,hy-r*.8)},col(60));
  if(meat>.35){c.fillStyle='#fff';for(let i=0;i<3;i++){const x=hx+r*.3+i*(jaw+r*.2)/3.4;c.beginPath();c.moveTo(x,hy+4);c.lineTo(x+2.1,hy+8+meat*2.5);c.lineTo(x+4.2,hy+4);c.fill()}}
  c.beginPath();c.moveTo(hx+r*.7+jaw-1,hy+3.6);c.lineTo(hx+r*.25,hy+4.4);c.lineWidth=1.8;c.stroke();c.lineWidth=2.4;

  // Horns for strong attackers.
  if(g[G.attack]>.25){const h=g[G.attack]*17;shape(()=>{c.moveTo(hx-3,hy-r*.75);c.quadraticCurveTo(hx+1,hy-r-h*.7,hx+6+h*.35,hy-r-h);c.quadraticCurveTo(hx+7,hy-r-1,hx+4,hy-r*.8)},'#efe6d0')}

  // Eye: bigger with better senses.
  const e=2.8+g[G.sense]*4;c.beginPath();c.arc(hx+1.5,hy-2.2,e,0,7);c.fillStyle='#fff';c.fill();c.lineWidth=1.4;c.stroke();
  c.beginPath();c.arc(hx+2.6,hy-2.2,e*.52,0,7);c.fillStyle='#101418';c.fill();
  c.restore();
}

/** Ready-made pictures per species, redrawn only when the average body has visibly changed. */
export class Sprites{
  constructor(){this.all=new Map()}
  update(list){
    const seen=new Set();
    for(const s of list){seen.add(s.id);const key=s.genes.slice(0,10).map(v=>Math.round(v*40)).join();if(this.all.get(s.id)?.key===key)continue;
      const right=document.createElement('canvas');right.width=right.height=96;drawCreature(right.getContext('2d'),s.genes,hueOf(s.id),96);
      const left=document.createElement('canvas');left.width=left.height=96;const c=left.getContext('2d');c.translate(96,0);c.scale(-1,1);c.drawImage(right,0,0);
      this.all.set(s.id,{key,right,left,color:colorOf(s.id)})}
    for(const id of this.all.keys())if(!seen.has(id))this.all.delete(id);
  }
  get(id){return this.all.get(id)}
}
