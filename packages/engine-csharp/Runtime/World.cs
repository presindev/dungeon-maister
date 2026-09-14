#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;

namespace DungeonMaister.Engine
{
    public sealed class CampaignOptions { public string? name,premise,tone,pack; }
    public static class World
    {
        public static State Create(string id,uint seed,CampaignOptions? options=null)
        {
            options ??=new CampaignOptions();int variant=(int)(seed%3);
            var map=Enumerable.Range(0,15).Select(y=>Enumerable.Range(0,23).Select(x=>x==0||y==0||x==22||y==14?'#':'.').ToArray()).ToArray();
            for(int y=1;y<14;y++)map[y][11]='~';foreach(int y in new[]{4,10})map[y][11]='=';
            foreach(var p in new[]{(4,3),(4,11),(8,3),(8,11),(16,3),(16,11),(20,3),(20,11)})map[p.Item2][p.Item1]='#';
            if(variant==1){map[4][11]='~';map[7][11]='=';}if(variant==2){map[10][11]='~';map[6][11]='=';}
            var titles=new[]{"The Bell That Borrowed Tomorrow","A Debt to the River","The Last Light of Mere"};
            var premises=new[]{"A drowned shrine rings one day ahead. A ferryman is trapped beneath its landing; its keeper refuses to let the bell fall silent.","The shrine keeper holds the flood back for an unpaid village. A ferryman has come to steal the bell that seals their debt.","The river is swallowing the old road. A keeper guards the only bell that can guide the missing villagers home."};
            var s=new State{campaignId=id,worldId=$"world-{id}",partyId=$"party-{id}",adventureId=$"adventure-{id}",title=titles[variant],premise=string.IsNullOrWhiteSpace(options.premise)?premises[variant]:options.premise!.Trim(),tone=string.IsNullOrEmpty(options.tone)?"Wonder & wit":options.tone!,seed=seed,rng=DeterministicRandom.Next(seed),pack=string.IsNullOrEmpty(options.pack)?"marsh-v1":options.pack!,map=map.Select(row=>new string(row)).ToList(),variant=variant,
                player=new Actor{id="hero",name=string.IsNullOrWhiteSpace(options.name)?"Rowan":options.name!.Trim(),x=3,y=7,hp=16,maxHp=16,facing="east",appearance=new Appearance{body="warm",hair="short",outfit="ranger",weapon="sword"}},
                companion=new Actor{id="companion",name="Iona",x=2,y=7,hp=12,maxHp=12,facing="east",appearance=new Appearance{body="deep",hair="long",outfit="scholar",weapon="staff"}}};
            void Entity(string eid,string name,string kind,int x,int y,string description)=>s.entities.Add(new Entity{id=eid,name=name,kind=kind,x=x,y=y,description=description});
            Entity("ferryman","Tamsin","npc",7,9,"A ferryman pinned under a beam beside the water. A loose rope trails from the landing.");
            Entity("guardian","The Reed Keeper","guardian",17,7,"An armored keeper stands before the bell. They watch the water, not your purse.");
            Entity("bell","The tide bell","bell",19,7,"A bronze bell hangs on a timber frame. Its rope reaches the floor; the frame could carry a person.");
            Entity("sluice","Silted sluice","sluice",9,5,"Soft silt blocks a narrow drainage channel. A spade could open it, changing the current.");
            Entity("crate","Supply crate","crate",5,6,"An open crate holds a rope, a spade and an oil lantern. Supplies are yours to take once.");
            Entity("inscription","Weathered inscription","inscription",15,5,"Words cut into stone, low enough to read. Someone has scraped away the final line.");
            Entity("exit","Road to Mere","exit",2,12,"The road back to the village. You can leave with the consequences of your choices.");
            s.log.Add(new GameEvent{id="opening",type="SceneOpened",text=$"{premises[variant]} Iona lowers her lantern. “We should decide what we came here to save.”",cause="creation"});return s;
        }
        public static bool Walkable(State s,double x,double y)=>Math.Floor(x)==x&&Math.Floor(y)==y&&Contracts.OneOf(Geometry.TileAt(s.map,new Point(x,y)).ToString(),".","=");
        public static List<Point> PathTo(State s,double x,double y)
        {
            if(!Walkable(s,x,y))return new List<Point>();
            var start=new Point(Geometry.TileIndex(s.player.x),Geometry.TileIndex(s.player.y));
            var queue=new List<(Point p,List<Point> path)>{(start,start.X==s.player.x&&start.Y==s.player.y?new List<Point>():new List<Point>{start})};
            var seen=new HashSet<(double,double)>{(start.X,start.Y)};
            for(int i=0;i<queue.Count;i++){
                var node=queue[i];if(node.p.X==x&&node.p.Y==y)return node.path;
                foreach(var d in new[]{(1,0),(0,1),(-1,0),(0,-1)}){
                    var p=new Point(node.p.X+d.Item1,node.p.Y+d.Item2);
                    if(Walkable(s,p.X,p.Y)&&seen.Add((p.X,p.Y))){var path=new List<Point>(node.path){p};queue.Add((p,path));}
                }
            }return new List<Point>();
        }
    }
}
