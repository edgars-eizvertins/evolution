import {colorOf} from './creature.js';
const S=6;                                        // terrain pixels per tile
const REACH=30;                                   // how far from a creature a click still counts, in screen pixels
const clamp=(v,a,b)=>v<a?a:v>b?b:v,mix=(a,b,t)=>a+(b-a)*t;

export class PlanetMap{
  constructor(canvas,sprites,onPick){
    this.canvas=canvas;this.c=canvas.getContext('2d');this.sprites=sprites;this.cam={x:0,y:0,z:0};
    this.n=0;this.selected=-1;this.species=-1;this.longest=400;this.mouse=null;
    new ResizeObserver(()=>this.resize()).observe(canvas);
    this.controls(onPick);
    const loop=()=>{this.draw();requestAnimationFrame(loop)};requestAnimationFrame(loop);
  }

  setPlanet(p){
    this.w=p.width;this.h=p.height;this.n=0;this.fresh=true;this.selected=this.species=-1;this.frameTime=100;
    // Work out once how each terrain pixel blends its four nearest tiles.
    const {w,h}=this,W=w*S,H=h*S,size=W*H;
    this.land=document.createElement('canvas');this.land.width=W;this.land.height=H;this.lc=this.land.getContext('2d');this.image=this.lc.createImageData(W,H);
    this.t=[0,0,0,0].map(()=>new Uint16Array(size));this.fx=new Float32Array(size);this.fy=new Float32Array(size);this.elev=new Float32Array(size);this.shade=new Float32Array(size);
    for(let py=0,i=0;py<H;py++)for(let px=0;px<W;px++,i++){
      const u=(px+.5)/S-.5,v=clamp((py+.5)/S-.5,0,h-1),x=Math.floor(u),y=Math.floor(v),x0=(x+w)%w,x1=(x+1)%w,y1=Math.min(y+1,h-1);
      this.t[0][i]=y*w+x0;this.t[1][i]=y*w+x1;this.t[2][i]=y1*w+x0;this.t[3][i]=y1*w+x1;this.fx[i]=u-x;this.fy[i]=v-y;this.elev[i]=this.blend(p.elevation,i)/1000}
    for(let y=0,i=0;y<H;y++)for(let x=0;x<W;x++,i++){const e=this.elev[i],l=this.elev[y*W+(x+W-2)%W],u=this.elev[Math.max(0,y-2)*W+x];this.shade[i]=e<0?0:clamp((e-l+e-u)*2.2,-.22,.22)}
    this.resize();this.cam={x:w/2,y:h/2,z:this.minZoom()};
  }
  blend(a,i){const [t0,t1,t2,t3]=this.t,x=this.fx[i],y=this.fy[i];return (a[t0[i]]*(1-x)+a[t1[i]]*x)*(1-y)+(a[t2[i]]*(1-x)+a[t3[i]]*x)*y}

  /** Colours the land by what grows there right now, and lets snow and ice come and go with the seasons. */
  setGround(low,leaves,temp){
    if(!this.w||low.length!==this.w*this.h)return;
    const d=this.image.data;
    for(let i=0,o=0;i<this.elev.length;i++,o+=4){
      const e=this.elev[i],a=this.blend(low,i)/255,b=this.blend(leaves,i)/255,t=this.blend(temp,i)-100;let r,g,bl,cold;
      if(e<0){const k=clamp(1+e*1.5,0,1);r=mix(24,72,k)+a*8;g=mix(58,132,k)+a*34;bl=mix(94,158,k)-a*12;cold=clamp((-t-3)/6,0,.9)}
      else{const k=clamp(a*1.5,0,1),f=clamp(b*1.5,0,1);r=mix(mix(196,142,k),62,f);g=mix(mix(174,166,k),112,f);bl=mix(mix(128,86,k),62,f);const rock=clamp((e-.55)*2,0,.7);r=mix(r,134,rock);g=mix(g,126,rock);bl=mix(bl,118,rock);const s=1+this.shade[i]*1.6;r*=s;g*=s;bl*=s;cold=clamp((-t+1)/5,0,.92)}
      d[o]=mix(r,236,cold);d[o+1]=mix(g,242,cold);d[o+2]=mix(bl,247,cold);d[o+3]=255}
    this.lc.putImageData(this.image,0,0);
  }

  /** Creatures arrive sorted by id, so old and new positions can be matched in one pass. */
  setFrame(n,ids,tiles,species,mass){
    if(!this.w)return;
    const now=performance.now(),k=this.progress(now),X=new Float32Array(n),Y=new Float32Array(n),PX=new Float32Array(n),PY=new Float32Array(n),face=new Uint8Array(n),born=new Uint8Array(n);
    for(let i=0,j=0;i<n;i++){
      const h=Math.imul(ids[i]+1,2654435761)>>>0,x=X[i]=tiles[i]%this.w+.14+.72*(h&1023)/1023,y=Y[i]=(tiles[i]/this.w|0)+.14+.72*(h>>>10&1023)/1023;
      while(j<this.n&&this.ids[j]<ids[i])j++;
      if(j<this.n&&this.ids[j]===ids[i]){
        PX[i]=this.PX[j]+(this.X[j]-this.PX[j])*k;PY[i]=this.PY[j]+(this.Y[j]-this.PY[j])*k;let dx=x-PX[i];
        if(dx>this.w/2)PX[i]+=this.w;else if(dx<-this.w/2)PX[i]-=this.w;dx=x-PX[i];face[i]=dx>.05?0:dx<-.05?1:this.face[j]}
      else{PX[i]=x;PY[i]=y;face[i]=h>>>21&1;born[i]=1}}
    if(this.at)this.frameTime=clamp(mix(this.frameTime,now-this.at,.3),60,this.longest);
    Object.assign(this,{n,ids,tiles,sp:species,mass,X,Y,PX,PY,face,born,at:now});
    // A young planet has only a few creatures, which are hard to find, so begin right above them.
    if(this.fresh&&n){this.fresh=false;if(n<60){this.cam={x:X[0],y:Y[0],z:Math.max(48,this.minZoom())};this.hold()}}
  }
  /** At slow speeds a step takes longer, so creatures should glide for that whole time instead of dashing and waiting. */
  pace(ticksPerSecond){this.frameTime=Math.max(100,1000/ticksPerSecond);this.longest=Math.max(400,this.frameTime*1.1)}
  progress(now){return this.at?clamp((now-this.at)/this.frameTime,0,1):1}

  resize(){const r=this.canvas.getBoundingClientRect(),d=Math.min(devicePixelRatio||1,2);if(!r.width)return;const was=this.minZoom(),fits=this.cam.z<=was*1.01;this.vw=r.width;this.vh=r.height;this.dpr=d;this.canvas.width=r.width*d;this.canvas.height=r.height*d;if(this.w&&fits)this.cam.z=this.minZoom();this.hold()}
  minZoom(){return this.w&&this.vw?Math.min(this.vw/this.w,this.vh/this.h):0}
  hold(){if(!this.w)return;const c=this.cam;c.z=clamp(c.z,this.minZoom(),90);c.x=(c.x%this.w+this.w)%this.w;const half=this.vh/2/c.z;c.y=half*2>=this.h?this.h/2:clamp(c.y,half,this.h-half)}
  zoomBy(f,sx=this.vw/2,sy=this.vh/2){const c=this.cam,x=c.x+(sx-this.vw/2)/c.z,y=c.y+(sy-this.vh/2)/c.z;c.z=clamp(c.z*f,this.minZoom(),90);c.x=x-(sx-this.vw/2)/c.z;c.y=y-(sy-this.vh/2)/c.z;this.hold()}

  /** Distance from the camera, the short way round the planet. */
  side(x){const w=this.w;return ((x-this.cam.x+w/2)%w+w)%w-w/2}
  width(i){return .62*Math.pow(10,(this.mass[i]/255*4-2)*.27)}         // in tiles
  place(i,k){return [this.vw/2+this.side(this.PX[i]+(this.X[i]-this.PX[i])*k)*this.cam.z,this.vh/2+(this.PY[i]+(this.Y[i]-this.PY[i])*k-this.cam.y)*this.cam.z]}
  find(id){let a=0,b=this.n-1;while(a<=b){const m=a+b>>1;if(this.ids[m]===id)return m;if(this.ids[m]<id)a=m+1;else b=m-1}return -1}
  pick(sx,sy){const k=this.progress(performance.now());let best=-1,far=REACH;for(let i=0;i<this.n;i++){const [x,y]=this.place(i,k),d=this.gap(i,x-sx,y-sy);if(d<far){far=d;best=i}}return best<0?null:{id:this.ids[best],species:this.sp[best]}}
  gap(i,dx,dy){return Math.max(0,Math.hypot(dx,dy)-this.width(i)*this.cam.z*.3)}

  draw(){
    if(!this.w||!this.vw)return;
    const {c,cam,vw,vh}=this,z=cam.z,now=performance.now(),k=this.progress(now);
    c.setTransform(this.dpr,0,0,this.dpr,0,0);c.globalAlpha=1;c.fillStyle='#12181c';c.fillRect(0,0,vw,vh);
    // Exactly one planet is shown, joined at the seam behind you.
    const W=this.w*z,H=this.h*z,left=vw/2-W/2,top=vh/2-cam.y*z,seam=vw/2-cam.x*z;
    c.save();c.beginPath();c.rect(left,top,W,H);c.clip();c.imageSmoothingEnabled=true;
    for(const x of [seam-W,seam,seam+W])if(x<vw&&x+W>0)c.drawImage(this.land,x,top,W+.5,H);
    let ring=null,last=null,aim=null,far=REACH;const m=this.mouse;
    for(let i=0;i<this.n;i++){
      const [x,y]=this.place(i,k),s=this.width(i)*z*1.5;
      if(x<-s||x>vw+s||y<-s||y>vh+s)continue;
      const id=this.sp[i],art=this.sprites.get(id);
      const a=(this.species>=0&&id!==this.species?.13:1)*(this.born[i]?.3+.7*k:1);
      if(c.globalAlpha!==a)c.globalAlpha=a;
      if(s<11||!art){const r=Math.max(1.3,s*.2);const f=art?art.color:colorOf(id);if(f!==last)c.fillStyle=last=f;c.fillRect(x-r,y-r,r*2,r*2)}
      else c.drawImage(this.face[i]?art.left:art.right,x-s/2,y-s/2,s,s);
      if(m){const d=this.gap(i,x-m[0],y-m[1]);if(d<far){far=d;aim=[x,y,Math.max(11,s*.5)]}}
      if(this.ids[i]===this.selected)ring=[x,y,Math.max(13,s*.55)];
    }
    c.globalAlpha=1;
    if(aim){c.beginPath();c.arc(...aim,0,7);c.lineWidth=3.5;c.strokeStyle='#0007';c.stroke();c.lineWidth=1.5;c.strokeStyle='#fff';c.stroke()}   // what a click would choose
    if(ring){c.beginPath();c.arc(...ring,0,7);c.lineWidth=5;c.strokeStyle='#0009';c.stroke();c.lineWidth=2.5;c.strokeStyle='#ffd27a';c.stroke()}
    c.restore();
  }

  controls(onPick){
    const el=this.canvas,down=new Map();let moved=0,gap=0,hit=null;
    const at=e=>{const r=el.getBoundingClientRect();return [e.clientX-r.left,e.clientY-r.top]};
    el.addEventListener('pointerdown',e=>{el.setPointerCapture(e.pointerId);down.set(e.pointerId,at(e));if(down.size===1){moved=0;hit=this.w?this.pick(...at(e)):null}gap=0});   // choose on press: by release the creature has moved on
    el.addEventListener('pointerleave',()=>this.mouse=null);
    el.addEventListener('pointermove',e=>{
      this.mouse=e.pointerType==='mouse'?at(e):null;
      const was=down.get(e.pointerId);if(!was||!this.w)return;const p=at(e);down.set(e.pointerId,p);
      if(down.size===1){const dx=p[0]-was[0],dy=p[1]-was[1];moved+=Math.abs(dx)+Math.abs(dy);if(moved>5){this.cam.x-=dx/this.cam.z;this.cam.y-=dy/this.cam.z;this.hold();el.style.cursor='grabbing'}}
      else{moved=99;const [a,b]=[...down.values()],d=Math.hypot(a[0]-b[0],a[1]-b[1]);if(gap)this.zoomBy(d/gap,(a[0]+b[0])/2,(a[1]+b[1])/2);gap=d}});
    const up=e=>{if(!down.delete(e.pointerId))return;gap=0;el.style.cursor='';if(e.type==='pointerup'&&moved<=5&&!down.size&&this.w)onPick(hit)};
    el.addEventListener('pointerup',up);el.addEventListener('pointercancel',up);
    el.addEventListener('wheel',e=>{e.preventDefault();if(this.w)this.zoomBy(Math.exp(-e.deltaY*.0016),...at(e))},{passive:false});
    el.addEventListener('keydown',e=>{const m={ArrowLeft:[-1,0],ArrowRight:[1,0],ArrowUp:[0,-1],ArrowDown:[0,1]}[e.key];if(m){e.preventDefault();this.cam.x+=m[0]*60/this.cam.z;this.cam.y+=m[1]*60/this.cam.z;this.hold()}else if(e.key==='+'||e.key==='=')this.zoomBy(1.4);else if(e.key==='-')this.zoomBy(1/1.4)});
  }
}
