import {TORCHES} from './geometry.js';
// Original Moonwater artwork. Geometry and decoration never change simulation state.
export function validatePack(pack) {
  if(pack.version!==1||pack.tileSize!==32||pack.layers.join(',')!=='body,outfit,hair,weapon'||!['idle','walk','attack','hit','interact','incapacitated'].every(k=>Number.isFinite(pack.states[k])))throw new Error('Unsupported art manifest.');
  for(const v of Object.values(pack.palette))if(!/^#[0-9a-f]{6}$/i.test(v))throw new Error('Invalid palette.');
  return pack;
}

function theme(pack){const autumn=pack.id==='ember-v1';return {ink:'#233642',stone:'#879b91',stoneLight:'#bfccad',stoneDark:'#536f72',ground:autumn?'#96895d':'#829664',grass:autumn?'#787e46':'#557d53',leaf:autumn?'#c59e56':'#87ac62',leafLight:'#bfcc7a',water:'#315f79',waterLight:'#65a8a6',wood:'#76543d',woodLight:'#be9560',gold:'#dfa85b',cream:'#f5ddb0',purple:'#79597e',red:'#c76651'};}
function polygon(ctx,color,points){ctx.fillStyle=color;ctx.beginPath();points.forEach(([x,y],i)=>i?ctx.lineTo(x,y):ctx.moveTo(x,y));ctx.closePath();ctx.fill();}
function ellipse(ctx,color,x,y,rx,ry){ctx.fillStyle=color;ctx.beginPath();ctx.ellipse(x,y,rx,ry,0,0,Math.PI*2);ctx.fill();}
export function drawActor(ctx,actor,pack,x,y,size,time=0,state='idle'){
 const t=theme(pack),a=actor.appearance,k=a.outfit==='keeper',iona=actor.id==='companion'||a.hair==='long',ferry=actor.id==='ferryman',north=actor.facing==='north';
 const moving=state==='walk'&&!matchMedia('(prefers-reduced-motion: reduce)').matches,step=moving?Math.floor(time/160)%2:0;
 ctx.save();ctx.translate(x,y);ctx.scale(size/32,size/32);ellipse(ctx,'#172e3c55',16,28,9,2.6);
 if(state==='incapacitated'){ctx.translate(1,29);ctx.rotate(-Math.PI/2);}
 if(actor.facing==='west'){ctx.translate(32,0);ctx.scale(-1,1);}
 ctx.translate(0,-step);const r=(c,x,y,w,h)=>{ctx.fillStyle=c;ctx.fillRect(x,y,w,h);};
 const skin=a.body==='deep'?'#b88162':'#e2b58b',hair=iona?'#3b334b':ferry?'#a56743':'#654638',coat=k?'#517d79':iona?t.purple:ferry?'#568998':'#55826b';
 // Distinct outer shapes: travelling cloak, long scholar braid, rolled sleeves, reed mantle.
 if(iona){polygon(ctx,t.ink,[[9,10],[22,9],[24,24],[19,27],[8,24]]);r(hair,9,8,15,15);r('#7c5970',21,13,3,10);r(t.gold,21,21,3,2);}
 polygon(ctx,t.ink,[[10,15],[21,15],[k?27:24,24],[21,27],[9,26],[k?5:8,23]]);
 polygon(ctx,coat,[[11,16],[20,16],[k?25:22,23],[20,25],[10,24],[k?7:9,22]]);
 polygon(ctx,'#ffffff24',[[10,17],[13,17],[12,23],[9,23]]);polygon(ctx,'#10293655',[[19,17],[21,18],[23,24],[18,24]]);
 r('#29373d',11,25,4,3-step);r('#29373d',18,25,4,2+step);r('#ab8158',11,27-step,4,1);r('#ab8158',18,26+step,4,1);
 if(ferry){r('#dfcfad',7,17,4,3);r('#dfcfad',21,17,4,3);}else{r(coat,7,17,4,5);r(coat,21,17,4,5);}r(skin,7,21,3,3);r(skin,22,21,3,3);
 polygon(ctx,t.ink,[[10,5],[20,5],[23,8],[22,15],[19,18],[12,18],[9,15],[8,9]]);
 polygon(ctx,skin,[[11,7],[20,7],[21,10],[20,15],[17,17],[12,16],[10,13],[10,9]]);r('#f6d1a0',11,8,8,3);r('#c38b69',18,13,3,3);
 if(!north){r(t.ink,12,11,2,2);r(t.ink,18,11,2,2);r('#fff0c8',12,11,1,1);r('#fff0c8',18,11,1,1);r('#945d4e',15,15,3,1);}else r(hair,10,8,11,8);
 if(k){polygon(ctx,t.ink,[[8,9],[10,3],[13,5],[15,1],[18,5],[22,3],[23,10]]);polygon(ctx,'#c6bc78',[[10,8],[11,5],[14,7],[15,3],[18,7],[21,5],[21,9]]);r('#e5daa0',10,9,12,2);r('#486567',9,11,2,5);r('#486567',21,10,2,6);polygon(ctx,t.gold,[[7,17],[12,19],[9,21],[5,20]]);polygon(ctx,t.gold,[[21,18],[25,17],[27,20],[23,21]]);}
 else if(ferry){ellipse(ctx,t.ink,16,7,10,3);ellipse(ctx,'#cda973',16,6,9,2);r('#99704b',11,2,10,4);r('#d6b47b',12,2,8,2);r('#71473a',11,5,10,1);}
 else {polygon(ctx,hair,[[9,10],[8,7],[11,3],[19,3],[23,6],[21,10],[17,6],[14,9],[11,8]]);r('#9e7156',11,4,7,1);}
 if(!north){polygon(ctx,k?'#bfbc88':iona?'#c29c7c':t.red,[[10,16],[15,18],[21,16],[20,19],[13,20],[9,18]]);if(!iona&&!k)polygon(ctx,t.red,[[11,18],[13,20],[10,24],[7,23]]);r(t.gold,15,23,3,2);}
 if(a.weapon==='staff'){r(t.ink,26,6,3,22);r('#ba925e',26,8,1,19);polygon(ctx,t.gold,[[24,6],[27,3],[30,6],[27,10]]);polygon(ctx,k?'#91d4b1':'#cab0e0',[[26,5],[28,5],[28,8],[26,8]]);}
 if(a.weapon==='sword'){const shift=state==='attack'?4:0;polygon(ctx,t.ink,[[26-shift,14],[29-shift,11],[29-shift,24],[26-shift,24]]);r('#d4e2d3',27-shift,14,1,10);r(t.gold,25-shift,23,6,2);}
 if(state==='hit'){ctx.fillStyle='#ffcfaa55';ctx.fillRect(6,3,24,25);}ctx.restore();
}
export function drawPortrait(ctx,actor,pack,width=96,height=96){
 const t=theme(pack),a=actor.appearance,k=a.outfit==='keeper',iona=actor.id==='companion'||a.hair==='long',ferry=actor.id==='ferryman',skin=a.body==='deep'?'#b88162':'#e2b58b';
 ctx.save();ctx.scale(width/96,height/96);ctx.fillStyle='#263e4c';ctx.fillRect(0,0,96,96);ellipse(ctx,'#587b78',48,42,39,43);
 polygon(ctx,t.ink,[[9,96],[17,75],[32,66],[65,66],[82,77],[91,96]]);polygon(ctx,k?'#52847e':iona?t.purple:ferry?'#638f9a':'#608269',[[14,96],[22,77],[35,70],[62,70],[77,79],[85,96]]);
 const hair=iona?'#382f43':ferry?'#9a6644':'#634534';if(iona)polygon(ctx,hair,[[24,33],[31,13],[63,12],[75,32],[78,85],[62,82],[24,80]]);
 polygon(ctx,t.ink,[[27,27],[38,18],[60,19],[71,31],[68,60],[59,72],[40,73],[28,60]]);polygon(ctx,skin,[[30,29],[40,22],[59,23],[67,32],[64,60],[56,68],[41,68],[31,57]]);
 polygon(ctx,'#f4c89b',[[32,31],[42,25],[57,26],[61,33],[57,43],[33,43]]);polygon(ctx,'#b77d60',[[60,38],[65,38],[62,59],[55,64],[59,52]]);
 if(k){polygon(ctx,t.ink,[[23,33],[24,11],[35,18],[46,3],[57,17],[72,9],[74,35]]);polygon(ctx,'#b5b77b',[[28,29],[29,18],[37,23],[46,10],[56,23],[67,17],[68,31]]);polygon(ctx,t.gold,[[26,30],[70,30],[70,37],[25,37]]);}
 else if(ferry){ellipse(ctx,t.ink,47,26,32,9);ellipse(ctx,'#ccab77',47,23,31,8);polygon(ctx,'#a37b50',[[29,21],[32,7],[59,5],[66,22]]);polygon(ctx,'#e1c28b',[[34,9],[57,8],[61,15],[32,16]]);}
 else polygon(ctx,hair,[[26,42],[23,30],[28,17],[39,10],[59,12],[71,24],[72,39],[62,32],[54,22],[45,34],[36,29],[31,42]]);
 ctx.fillStyle=t.ink;ctx.fillRect(35,42,8,3);ctx.fillRect(55,42,8,3);ellipse(ctx,t.ink,40,49,2.5,4);ellipse(ctx,t.ink,59,49,2.5,4);ctx.fillStyle='#fff0d2';ctx.fillRect(39,47,2,2);ctx.fillRect(58,47,2,2);
 polygon(ctx,'#b6775b',[[49,48],[47,57],[52,57]]);polygon(ctx,'#925c50',[[43,62],[50,64],[57,61],[52,66],[46,66]]);
 polygon(ctx,k?'#bcbc83':iona?'#d1af88':t.red,[[28,68],[46,78],[67,68],[70,76],[48,86],[27,77]]);ellipse(ctx,t.gold,48,87,4,4);ctx.restore();
}
export function drawWorld(ctx,s,pack,time,selected,animation={},overlay={}){
 const W=ctx.canvas.width,H=ctx.canvas.height,tw=W/23,th=H/15,t=theme(pack),p=pack.palette;
 ctx.imageSmoothingEnabled=false;
 // Render a coherent 32px tile world, scaled together rather than stretching individual details.
 ctx.save();ctx.scale(tw/32,th/32);
 const r=(c,x,y,w,h)=>{ctx.fillStyle=c;ctx.fillRect(Math.round(x),Math.round(y),w,h);};
 const tile=(x,y)=>s.map[y]?.[x];
 if(overlay.bake!=='props'){
 r('#233e48',0,0,736,480);
 for(let y=0;y<15;y++)for(let x=0;x<23;x++){
  const cell=tile(x,y),px=x*32,py=y*32,n=(x*71+y*37)%19;if(cell==='?')continue;
  if(cell==='~'){
   r(s.facts.channelOpen?'#557e7b':t.water,px,py,32,32);
   for(let j=0;j<5;j++){const v=(n*5+j*13)%29;r(j%2?t.waterLight:'#448890',px+v,py+4+j*6,Math.min(9,32-v),1);}
   r('#284f66',px+2,py,3,32);for(let j=0;j<3;j++){r('#77bab0',px+5+(n+j*7)%16,py+j*11+3,8,1);r('#407d91',px+7+(n+j*7)%16,py+j*11+5,5,1);}r('#9cbe9c',px,py,2,32);r('#203f51',px+30,py,2,32);continue;
  }
  r(t.ground,px,py,32,32);
  // Irregular flagstone runs occupy the central court; mossy earth remains at the edges.
  const court=x>=5&&x<=20&&y>=4&&y<=10;
  if(court&&cell!=='#'){
   r('#8d9d88',px,py,32,32);
   for(let j=0;j<2;j++)for(let q=0;q<2;q++){
    const xx=px+q*16,yy=py+j*16,z=(n+q*3+j*7)%5;
    if(z===2){r('#94a082',xx+3,yy+9,7,1);continue;}
    polygon(ctx,'#85947d',[[xx+2,yy+1],[xx+13,yy],[xx+16,yy+5],[xx+14,yy+14],[xx+3,yy+16],[xx,yy+10]]);
    polygon(ctx,['#a5b090','#aeb493','#919f82','#b2b697','#9caa88'][z],[[xx+2,yy+2],[xx+12,yy+1],[xx+15,yy+5],[xx+13,yy+12],[xx+3,yy+14],[xx+1,yy+9]]);
    polygon(ctx,'#b8c19d',[[xx+2,yy+2],[xx+12,yy+1],[xx+14,yy+4],[xx+10,yy+3],[xx+3,yy+4]]);
    if(z===0){r('#738963',xx,yy+11,4,3);r('#81985e',xx+1,yy+12,5,2);r('#bac180',xx+2,yy+12,2,1);}
    if(z===3){r('#8a987e',xx+10,yy+6,1,4);r('#8a987e',xx+8,yy+10,3,1);}
   }
  }else if(cell!=='#'){
   for(let j=0;j<18;j++){const xx=px+(n*3+j*11)%30,yy=py+(n*7+j*5)%29;r(j%3?t.grass:t.leaf,xx,yy,3,1);r(t.leaf,xx+1,yy-2,1,3);if(j%5===0){r('#b9bd80',xx+3,yy+1,3,1);r('#657c52',xx-1,yy+2,4,1);}}
  }
  if(cell==='='){r(t.ink,px,py,32,32);for(let j=0;j<7;j++){r(t.woodLight,px+1,py+j*4+2,30,3);r('#8b6749',px+8+(j%3)*4,py+j*4+3,8,1);}r('#e3c58d',px,py+1,32,2);r('#e3c58d',px,py+29,32,2);}
  if(cell==='.')for(const dx of [-1,1])if(tile(x+dx,y)==='~'){const edge=px+(dx>0?28:0);r('#4e6962',edge,py,4,32);r('#c0bea0',edge,py,2,32);for(let j=0;j<4;j++){r(t.grass,edge-2,py+j*8,3,7);r(t.leaf,edge,py+j*8+1,1,5);}}
 }
 // Continuous perimeter masonry and freestanding columns share a material, not a box icon.
 for(let y=0;y<15;y++)for(let x=0;x<23;x++)if(tile(x,y)==='#'){
  const px=x*32,py=y*32,edge=x===0||x===22||y===0||y===14;
  r(t.stoneDark,px,py,32,32);
  if(edge){for(let j=0;j<3;j++)for(let q=0;q<2;q++){const xx=px+q*16;r(t.stone,xx+1,py+j*10+2,14,8);r(t.stoneLight,xx+2,py+j*10+2,12,1);}r('#c6c9a6',px,py,32,3);}
  else{ellipse(ctx,'#263c4055',px+17,py+29,14,3);r(t.ink,px+3,py+6,26,23);r(t.stoneDark,px+5,py+5,22,23);r(t.stone,px+7,py+4,18,20);r(t.stoneLight,px+5,py+3,22,6);r('#d0d2ac',px+7,py+3,18,2);r('#bac5a3',px+9,py+11,3,12);r('#6d8980',px+19,py+10,3,14);r(t.stoneLight,px+3,py+25,26,4);}
  // Foliage stays inside solid terrain, so decoration cannot create false obstructions.
  if((x+y)%3===0){for(let j=0;j<19;j++){const xx=px+3+(j*11)%26,yy=py+2+(j*7)%24;ellipse(ctx,'#355f4a',xx,yy,5,4);ellipse(ctx,j%2?t.grass:t.leaf,xx-1,yy-1,4,3);r(t.leafLight,xx-2,yy-2,3,1);}}
 }
 // Inlaid court mosaic, not a mechanically raised platform.
 if(tile(19,7)!=='?'){for(let y=6;y<=8;y++)for(let x=18;x<=20;x++){r('#647e79',x*32,y*32,32,32);r('#9cac92',x*32+2,y*32+2,28,28);}ctx.strokeStyle='#d0bd84';ctx.lineWidth=2;ctx.beginPath();ctx.ellipse(624,240,37,31,0,0,Math.PI*2);ctx.stroke();ctx.beginPath();ctx.ellipse(624,240,30,25,0,0,Math.PI*2);ctx.stroke();}
 }
 if(overlay.bake!=='terrain')for(const e of s.entities){const x=e.x*32,y=e.y*32;if(['guardian','ferryman'].includes(e.id))continue;ctx.save();if(e.id===selected){ctx.shadowColor='#ffe3a1';ctx.shadowBlur=10;}
  if(e.kind==='bell'&&!s.facts.bellTaken){
   ellipse(ctx,'#263c4066',x+16,y+28,27,6);
   r(t.ink,x-5,y-20,7,47);r(t.ink,x+30,y-20,7,47);r(t.wood,x-4,y-18,5,43);r(t.woodLight,x-4,y-18,2,43);r(t.wood,x+31,y-18,5,43);r(t.woodLight,x+31,y-18,2,43);
   polygon(ctx,t.ink,[[x-10,y-18],[x+16,y-32],[x+43,y-18],[x+42,y-13],[x-10,y-13]]);polygon(ctx,'#658d7c',[[x-7,y-19],[x+16,y-29],[x+39,y-19]]);r('#a6be91',x-7,y-18,45,3);r(t.gold,x+14,y-16,3,11);
   polygon(ctx,'#684d36',[[x+7,y-5],[x+23,y-5],[x+26,y+14],[x+31,y+19],[x+30,y+24],[x,y+24],[x-1,y+19],[x+4,y+14]]);
   polygon(ctx,t.gold,[[x+9,y-4],[x+21,y-4],[x+23,y+14],[x+28,y+19],[x+2,y+19],[x+7,y+14]]);polygon(ctx,'#f7d38a',[[x+10,y-2],[x+13,y-2],[x+11,y+14],[x+6,y+17],[x+9,y+10]]);r('#a57745',x+20,y+1,3,15);r('#f5d38e',x+1,y+20,28,2);r('#70543d',x+14,y+25,2,5);r('#d9c39b',x+25,y+24,1,8);
  }
  if(e.kind==='crate'){ellipse(ctx,'#263c4055',x+16,y+28,16,4);polygon(ctx,t.ink,[[x+1,y+10],[x+24,y+5],[x+31,y+11],[x+30,y+29],[x+5,y+31]]);polygon(ctx,t.wood,[[x+4,y+13],[x+23,y+9],[x+24,y+27],[x+5,y+29]]);polygon(ctx,t.woodLight,[[x+4,y+10],[x+23,y+6],[x+29,y+11],[x+9,y+15]]);r('#d4b37e',x+7,y+15,2,12);r('#d4b37e',x+20,y+12,2,14);r('#59483a',x+9,y+13,12,3);if(!s.inventory.includes('spade')){r('#d6b17b',x+23,y+3,2,21);polygon(ctx,'#c6d5c5',[[x+20,y+1],[x+27,y+1],[x+27,y+6],[x+24,y+9],[x+20,y+6]]);ellipse(ctx,'#d9bf88',x+13,y+13,6,3);ellipse(ctx,t.wood,x+13,y+13,3,1);}}
  if(e.kind==='inscription'){polygon(ctx,t.ink,[[x+4,y+29],[x+4,y+9],[x+9,y+3],[x+24,y+3],[x+29,y+10],[x+27,y+29]]);polygon(ctx,t.stoneLight,[[x+7,y+26],[x+7,y+10],[x+11,y+6],[x+23,y+6],[x+26,y+11],[x+24,y+26]]);for(let j=0;j<4;j++)r(t.stoneDark,x+11,y+12+j*3,10-j%2*3,1);r(t.leaf,x+4,y+27,10,3);}
  if(e.kind==='sluice'){r(t.stoneDark,x+1,y+3,30,28);r(t.water,x+5,y+7,22,20);for(let j=0;j<4;j++){r('#334c50',x+6+j*6,y+5,3,22);r('#abb99f',x+6+j*6,y+5,1,22);}r(t.woodLight,x,y+3,32,4);if(!s.facts.channelOpen){polygon(ctx,'#ae9b73',[[x+4,y+24],[x+10,y+18],[x+18,y+22],[x+25,y+17],[x+30,y+29],[x+4,y+29]]);}}
  if(e.kind==='exit'){polygon(ctx,'#c8bb8c',[[x+3,y+13],[x+15,y+9],[x+28,y+13],[x+17,y+18]]);polygon(ctx,'#c8bb8c',[[x+2,y+23],[x+13,y+19],[x+24,y+23],[x+12,y+29]]);}
  ctx.restore();
 }
 ctx.restore();
  if(overlay.bake)return; // Build-time texture export; ordinary rendering is unchanged.
  const rect=r;
  const keeper=s.entities.find(e=>e.id==='guardian'),ferry=s.entities.find(e=>e.id==='ferryman');
  const actors=[...(keeper?[{...keeper,hp:s.guardianHp,appearance:{body:'warm',hair:'short',outfit:'keeper',weapon:'staff'},facing:'west'}]:[]),...(ferry?[{...ferry,hp:10,appearance:{body:'warm',hair:'short',outfit:'scholar',weapon:'none'},facing:'south'}]:[]),s.companion,s.player].filter(a=>Number.isFinite(a.x)&&Number.isFinite(a.y)).sort((a,b)=>a.y-b.y);
  for(const a of actors){const state=a.hp===0?'incapacitated':animation.id===a.id&&time<animation.until?animation.state:'idle';ctx.save();if(selected===a.id){ctx.shadowColor='#ffdf91';ctx.shadowBlur=15;}drawActor(ctx,a,pack,a.x*tw-2,a.y*th-7,tw+4,time,state);ctx.restore();
    if(a.id==='hero'){ctx.strokeStyle=p.gold;ctx.lineWidth=1.5;ctx.beginPath();ctx.ellipse(a.x*tw+tw/2,a.y*th+th-5,tw*.43,th*.14,0,0,Math.PI*2);ctx.stroke();}
  }
  if(overlay.path?.length){ctx.strokeStyle='#e1c28c99';ctx.lineWidth=2;ctx.setLineDash([4,6]);ctx.beginPath();ctx.moveTo((s.player.x+.5)*tw,(s.player.y+.7)*th);for(const point of overlay.path)ctx.lineTo((point.x+.5)*tw,(point.y+.7)*th);ctx.stroke();ctx.setLineDash([]);}
  if(overlay.destination&&overlay.path?.length){const d=overlay.destination;ctx.strokeStyle=p.gold;ctx.lineWidth=1.5;ctx.beginPath();ctx.ellipse((d.x+.5)*tw,(d.y+.7)*th,tw*.23,th*.12,0,0,Math.PI*2);ctx.stroke();}
  const vignette=ctx.createRadialGradient(W*.52,H*.45,W*.15,W*.5,H*.5,W*.65);vignette.addColorStop(0,'#0a1b1800');vignette.addColorStop(1,'#18324428');ctx.fillStyle=vignette;ctx.fillRect(0,0,W,H);
  for(const {x,y} of TORCHES){if(s.visibility&&!s.visibility[y]?.[x])continue;const gradient=ctx.createRadialGradient(x*tw+tw/2,y*th+th/2,2,x*tw+tw/2,y*th+th/2,tw*2);gradient.addColorStop(0,p.light+'38');gradient.addColorStop(1,p.light+'00');ctx.fillStyle=gradient;ctx.fillRect((x-2)*tw,(y-2)*th,tw*5,th*5);rect(p.light,x*tw+tw/2-2,y*th+th/2,4,7);}
  if(s.visibility)for(let y=0;y<15;y++)for(let x=0;x<23;x++){
    if(s.map[y][x]==='?')rect('#0b1015',x*tw,y*th,tw+.5,th+.5);
    else if(!s.visibility[y][x])rect('#081019dd',x*tw,y*th,tw+.5,th+.5);
    else {const shade=Math.max(0,.12-(s.light?.[y]?.[x]??.1)*.25);ctx.fillStyle=`rgba(4,9,16,${shade})`;ctx.fillRect(x*tw,y*th,tw+.5,th+.5);}
  }

}

// Decorative title-screen scene, independent of every campaign and its hidden facts.
export function drawMenuScene(ctx,pack){
 const t=theme(pack),r=(c,x,y,w,h)=>{ctx.fillStyle=c;ctx.fillRect(x,y,w,h);};
 ctx.save();ctx.scale(ctx.canvas.width/480,ctx.canvas.height/300);ctx.imageSmoothingEnabled=false;
 r('#294a59',0,0,480,300);r('#3b6370',0,80,480,100);
 // A pale evening sky and layered hills, with a clear silhouette for the shrine.
 ellipse(ctx,'#e1d9ad',351,49,24,24);ellipse(ctx,'#365866',360,42,22,22);
 for(const [x,y] of [[45,33],[106,51],[188,20],[278,44],[419,29],[449,80]]){r('#b9cbb9',x,y,2,2);}
 polygon(ctx,'#426d72',[[0,143],[0,95],[47,75],[99,121],[155,73],[215,130],[279,94],[329,133],[390,83],[480,118],[480,170]]);
 polygon(ctx,'#32595d',[[0,174],[58,112],[100,145],[163,106],[210,165],[280,123],[337,160],[421,110],[480,141],[480,204]]);
 polygon(ctx,'#557966',[[0,158],[82,146],[145,163],[213,142],[290,151],[353,139],[480,154],[480,300],[0,300]]);
 polygon(ctx,'#365f70',[[217,150],[267,150],[275,180],[249,220],[277,300],[153,300],[191,244],[226,205],[235,173]]);
 polygon(ctx,'#70a39b',[[217,154],[222,172],[213,204],[179,246],[154,300],[161,300],[187,248],[219,207],[228,172],[222,154]]);
 for(let j=0;j<16;j++)r(j%3?'#548b91':'#8bb6a4',212+(j*17)%32-j*2,167+j*8,10+j%5*3,2);
 // The shrine is a composed illustration, not an extra playable area.
 polygon(ctx,'#2b4547',[[286,210],[309,183],[426,183],[455,214],[440,244],[295,244]]);
 polygon(ctx,'#9bab89',[[291,208],[314,187],[420,187],[448,212],[434,231],[302,231]]);
 for(let i=0;i<5;i++){r('#718a79',304+i*25,209,20,12);r('#bfca9e',305+i*25,208,19,2);}
 for(const x of [309,410]){r('#354f51',x,129,16,79);r('#7b9786',x+3,130,12,75);r('#bdcaa5',x+4,134,3,65);r('#b1bf98',x-4,124,24,10);r('#b1bf98',x-5,204,26,7);}
 polygon(ctx,'#233b43',[[288,126],[367,79],[446,126],[445,137],[290,137]]);
 polygon(ctx,'#527e6b',[[296,125],[367,86],[436,125]]);
 polygon(ctx,'#96b086',[[300,125],[367,89],[367,95],[310,127]]);r('#b4bc8d',290,131,154,5);
 r('#936b45',347,142,6,64);r('#c4a070',348,145,2,59);r('#936b45',386,142,6,64);r('#c4a070',387,145,2,59);r('#b68a55',343,141,53,5);r('#caa368',369,147,2,11);
 polygon(ctx,'#71503a',[[359,157],[380,157],[383,183],[390,194],[349,194],[355,183]]);
 polygon(ctx,'#dca55c',[[361,159],[377,159],[380,183],[386,190],[354,190],[359,183]]);polygon(ctx,'#f4d08a',[[362,161],[367,161],[365,181],[359,187],[362,179]]);r('#f0c781',349,193,41,3);
 // Foreground masonry, grass and a timber crossing frame the travelling party.
 polygon(ctx,'#233b43',[[0,249],[65,225],[138,230],[164,264],[149,300],[0,300]]);
 polygon(ctx,'#849463',[[0,241],[60,220],[134,225],[155,258],[142,279],[0,285]]);
 for(let i=0;i<6;i++){const x=151+i*12,y=254-i*3;r('#493e34',x,y,11,20);r('#b28c59',x,y,10,16);r('#d4b47b',x,y,9,2);}
 const foliage=(x,y,size)=>{for(let j=0;j<12;j++){const xx=x+(j*17)%size,yy=y+(j*11)%(size*.7);ellipse(ctx,'#254c43',xx,yy,14,9);ellipse(ctx,j%2?'#4f7950':'#6d9259',xx-3,yy-4,12,6);r('#a2b673',xx-8,yy-7,5,2);}};
 foliage(-10,175,45);foliage(2,250,50);foliage(403,211,65);foliage(442,149,45);foliage(294,192,25);
 for(let j=0;j<35;j++){const x=10+(j*19)%128,y=240+(j*7)%32;r('#b1be76',x,y,2,4);r('#4a724d',x+2,y+2,4,2);}
 const hero={id:'hero',facing:'east',appearance:{body:'warm',hair:'short',outfit:'ranger',weapon:'sword'}};
 const iona={id:'companion',facing:'east',appearance:{body:'deep',hair:'long',outfit:'scholar',weapon:'staff'}};
 drawActor(ctx,iona,pack,61,203,48,0);drawActor(ctx,hero,pack,103,213,48,0);
 ctx.restore();
}
