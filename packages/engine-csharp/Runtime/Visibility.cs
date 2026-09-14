#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;

namespace DungeonMaister.Engine
{
    public static class Visibility
    {
        private static readonly Point[] Torches={new Point(4,2),new Point(8,10),new Point(16,2),new Point(20,10)};
        public static double Illumination(State s,Point p)
        {
            double light=.10;
            IEnumerable<Point> sources=Torches;
            if(s.inventory.Contains("lantern")&&s.lanternLit!=false)sources=sources.Concat(new[]{s.player.Point});
            foreach(var source in sources){double d=Geometry.Distance(source,p);if(d<7&&Geometry.ClearSegment(s.map,source,p,0,true))light+=1.8/(1+d*d*.45);}
            return Math.Min(1,light);
        }
        public static bool CanSee(State s,Point p)
        {
            if(!Contracts.Finite(p.X)||!Contracts.Finite(p.Y)||Geometry.TileAt(s.map,p)=='\0')return false;
            double d=Geometry.Distance(s.player.Point,p);
            return Geometry.ClearSegment(s.map,s.player.Point,p,0,true)&&(d<=1.5||Illumination(s,p)/(1+Math.Pow(d/7,2))>=.065);
        }
        public static bool[][] Sight(State s)=>s.map.Select((row,y)=>row.Select((_,x)=>CanSee(s,new Point(x,y))).ToArray()).ToArray();
        private static List<string> KnownMap(State s,bool[][] visible)=>s.map.Select((row,y)=>new string(row.Select((tile,x)=>visible[y][x]?tile:s.explored?[y][x]??'?').ToArray())).ToList();
        public static void RememberVisible(State s)=>s.explored=KnownMap(s,Sight(s));
        /// <summary>Only this allowlisted projection crosses the authority/presentation boundary.</summary>
        public static JObject PublicScene(State s)
        {
            var visible=Sight(s);var entities=s.entities.Where(e=>CanSee(s,e.Point)&&!(e.id=="bell"&&s.facts.bellTaken)).ToList();
            var companion=(JObject)SaveJson.ToToken(s.companion);if(!CanSee(s,s.companion.Point)){companion.Remove("x");companion.Remove("y");}
            var p=s.interruption.pending;
            var log=new JArray();
            // Queued interruptions are future dialogue, not delivered knowledge: hide their line until Resume moves them to pending.
            bool Queued(GameEvent e)=>e.type=="DMInterrupted"&&e.data["trigger"]?.Type==JTokenType.String&&s.interruption.queue.Any(q=>q.id==(string)e.data["trigger"]!);
            foreach(var e in s.log.Where(e=>!string.IsNullOrEmpty(e.text)&&!Queued(e))){var line=(JObject)SaveJson.ToToken(new {e.id,e.type,e.text,e.authority});string? speaker=(string?)e.data["speaker"];if(e.type=="NPCSpoke"&&Contracts.OneOf(speaker,"guardian","ferryman","companion"))line["speaker"]=speaker;log.Add(line);}
            return (JObject)SaveJson.ToToken(new {
                s.version,s.rulepack,s.campaignId,s.branchId,s.title,s.premise,s.revision,s.clock,s.pack,s.player,companion,
                map=KnownMap(s,visible),visibility=visible,light=s.map.Select((row,y)=>row.Select((_,x)=>visible[y][x]?Illumination(s,new Point(x,y)):0).ToArray()).ToArray(),
                entities,s.facts,s.inventory,lanternLit=s.lanternLit!=false,guardianHp=entities.Any(e=>e.id=="guardian")?(int?)s.guardianHp:null,
                s.combat,s.outcome,s.ui,s.navigation,interruption=new {s.interruption.status,pending=p==null?null:new {p.id,p.type,p.text}},log
            });
        }
    }
}
