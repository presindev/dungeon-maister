// Shared geometry only. Rules and visibility remain server-authoritative.
export const length = (a,b)=>Math.hypot(a.x-b.x,a.y-b.y);
export const tileAt = (map,x,y)=>map[Math.round(y)]?.[Math.round(x)];
export function clearSegment(map,a,b,radius=0,vision=false) {
  // Slab intersection against expanded obstacle squares also prevents corner cutting.
  for(let y=Math.max(0,Math.floor(Math.min(a.y,b.y)-1));y<=Math.min(map.length-1,Math.ceil(Math.max(a.y,b.y)+1));y++)
    for(let x=Math.max(0,Math.floor(Math.min(a.x,b.x)-1));x<=Math.min(map[0].length-1,Math.ceil(Math.max(a.x,b.x)+1));x++){
      const tile=map[y][x];if(vision?tile!=='#':tile==='.'||tile==='=')continue;
      if(vision&&x===Math.round(b.x)&&y===Math.round(b.y))continue; // The visible face of a wall.
      let lo=0,hi=1;
      for(const [start,delta,min,max] of [[a.x,b.x-a.x,x-.5-radius,x+.5+radius],[a.y,b.y-a.y,y-.5-radius,y+.5+radius]]){
        if(Math.abs(delta)<1e-9){if(start<min||start>max){lo=2;break;}}
        else {const t1=(min-start)/delta,t2=(max-start)/delta;lo=Math.max(lo,Math.min(t1,t2));hi=Math.min(hi,Math.max(t1,t2));}
      }
      if(lo<=hi&&hi>1e-7&&lo<1-1e-7)return false;
    }
  return true;
}
export function routePath(map,start,end,occupied=[]) {
  const fits=p=>['.','='].includes(tileAt(map,p.x,p.y))&&clearSegment(map,p,p,.18)&&!occupied.some(o=>length(o,p)<.65);
  const clear=(a,b)=>clearSegment(map,a,b,.18)&&!occupied.some(o=>{
    const dx=b.x-a.x,dy=b.y-a.y,t=Math.max(0,Math.min(1,((o.x-a.x)*dx+(o.y-a.y)*dy)/(dx*dx+dy*dy||1)));
    return length(o,{x:a.x+t*dx,y:a.y+t*dy})<.65;
  });
  if(!fits(end))return [];
  if(clear(start,end))return length(start,end)<.001?[]:[end];
  const nodes=[start,end];for(let y=1;y<map.length-1;y++)for(let x=1;x<map[0].length-1;x++)if(fits({x,y}))nodes.push({x,y});
  const costs=new Map([[0,0]]),parent=new Map(),open=new Set([0]),closed=new Set();
  while(open.size){let current=-1,best=Infinity;for(const i of open){const f=costs.get(i)+length(nodes[i],end);if(f<best){best=f;current=i;}}
    if(current===1){const path=[];for(let i=1;i!==0;i=parent.get(i))path.unshift(nodes[i]);
      // String-pull the shortest grid route to remove staircase motion.
      const result=[];let from=start;while(path.length){let i=path.length-1;while(i>0&&!clear(from,path[i]))i--;from=path[i];result.push(from);path.splice(0,i+1);}return result;
    }
    open.delete(current);closed.add(current);
    for(let j=1;j<nodes.length;j++){if(closed.has(j)||j===current)continue;
      if(current>1&&j>1&&length(nodes[current],nodes[j])>1.42)continue;
      if(!clear(nodes[current],nodes[j]))continue;
      const cost=costs.get(current)+length(nodes[current],nodes[j]);if(cost<(costs.get(j)??Infinity)){costs.set(j,cost);parent.set(j,current);open.add(j);}
    }
  }
  return [];
}
export const TORCHES=[{x:4,y:2},{x:8,y:10},{x:16,y:2},{x:20,y:10}];
