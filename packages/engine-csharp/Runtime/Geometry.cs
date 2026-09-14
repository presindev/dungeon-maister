#nullable enable
using System;
using System.Collections.Generic;

namespace DungeonMaister.Engine
{
    public readonly struct Point
    {
        public readonly double X, Y;
        public Point(double x, double y) { X=x; Y=y; }
    }

    public static class Geometry
    {
        // JS Math.round resolves half values toward positive infinity.
        public static int TileIndex(double value) => checked((int)Math.Floor(value + .5));
        public static double Distance(Point a, Point b) => Math.Sqrt((a.X-b.X)*(a.X-b.X)+(a.Y-b.Y)*(a.Y-b.Y));
        public static char TileAt(IReadOnlyList<string> map, Point p)
        {
            if(double.IsNaN(p.X)||double.IsNaN(p.Y)||double.IsInfinity(p.X)||double.IsInfinity(p.Y))return '\0';
            if(p.Y<-.5||p.Y>=map.Count-.5||p.X<-.5||map.Count==0||p.X>=map[0].Length-.5)return '\0';
            int x=TileIndex(p.X), y=TileIndex(p.Y);
            return y>=0&&y<map.Count&&x>=0&&x<map[y].Length?map[y][x]:'\0';
        }
        public static bool ClearSegment(IReadOnlyList<string> map, Point a, Point b, double radius=0, bool vision=false)
        {
            for(int y=Math.Max(0,(int)Math.Floor(Math.Min(a.Y,b.Y)-1));y<=Math.Min(map.Count-1,(int)Math.Ceiling(Math.Max(a.Y,b.Y)+1));y++)
            for(int x=Math.Max(0,(int)Math.Floor(Math.Min(a.X,b.X)-1));x<=Math.Min(map[0].Length-1,(int)Math.Ceiling(Math.Max(a.X,b.X)+1));x++)
            {
                char tile=map[y][x];
                if(vision?tile!='#':tile=='.'||tile=='=')continue;
                if(vision&&x==TileIndex(b.X)&&y==TileIndex(b.Y))continue;
                double lo=0,hi=1;
                bool Clip(double start,double delta,double min,double max)
                {
                    if(Math.Abs(delta)<1e-9)return start>=min&&start<=max;
                    double t1=(min-start)/delta,t2=(max-start)/delta;
                    lo=Math.Max(lo,Math.Min(t1,t2));hi=Math.Min(hi,Math.Max(t1,t2));return true;
                }
                if(!Clip(a.X,b.X-a.X,x-.5-radius,x+.5+radius)||!Clip(a.Y,b.Y-a.Y,y-.5-radius,y+.5+radius))continue;
                if(lo<=hi&&hi>1e-7&&lo<1-1e-7)return false;
            }
            return true;
        }
        public static List<Point> RoutePath(IReadOnlyList<string> map, Point start, Point end, IReadOnlyList<Point>? occupied=null)
        {
            occupied ??= Array.Empty<Point>();
            bool Fits(Point p)
            {
                char tile=TileAt(map,p);
                if((tile!='.'&&tile!='=')||!ClearSegment(map,p,p,.18))return false;
                foreach(var o in occupied)if(Distance(o,p)<.65)return false;
                return true;
            }
            bool Clear(Point a,Point b)
            {
                if(!ClearSegment(map,a,b,.18))return false;
                double dx=b.X-a.X,dy=b.Y-a.Y,den=dx*dx+dy*dy;
                foreach(var o in occupied)
                {
                    double t=Math.Max(0,Math.Min(1,((o.X-a.X)*dx+(o.Y-a.Y)*dy)/(den==0?1:den)));
                    if(Distance(o,new Point(a.X+t*dx,a.Y+t*dy))<.65)return false;
                }
                return true;
            }
            if(!Fits(end))return new List<Point>();
            if(Clear(start,end))return Distance(start,end)<.001?new List<Point>():new List<Point>{end};
            var nodes=new List<Point>{start,end};
            for(int y=1;y<map.Count-1;y++)for(int x=1;x<map[0].Length-1;x++)if(Fits(new Point(x,y)))nodes.Add(new Point(x,y));
            var costs=new Dictionary<int,double>{{0,0}};var parent=new Dictionary<int,int>();
            // Insertion order is part of legacy A* tie-breaking; do not use unordered sets here.
            var open=new List<int>{0};var closed=new HashSet<int>();
            while(open.Count>0)
            {
                int current=-1;double best=double.PositiveInfinity;
                foreach(int i in open){double f=costs[i]+Distance(nodes[i],end);if(f<best){best=f;current=i;}}
                if(current==1)
                {
                    var path=new List<Point>();for(int i=1;i!=0;i=parent[i])path.Insert(0,nodes[i]);
                    var result=new List<Point>();var from=start;
                    while(path.Count>0){int i=path.Count-1;while(i>0&&!Clear(from,path[i]))i--;from=path[i];result.Add(from);path.RemoveRange(0,i+1);}
                    return result;
                }
                open.Remove(current);closed.Add(current);
                for(int j=1;j<nodes.Count;j++)
                {
                    if(closed.Contains(j)||j==current)continue;
                    if(current>1&&j>1&&Distance(nodes[current],nodes[j])>1.42)continue;
                    if(!Clear(nodes[current],nodes[j]))continue;
                    double cost=costs[current]+Distance(nodes[current],nodes[j]);
                    if(!costs.TryGetValue(j,out double old)||cost<old){costs[j]=cost;parent[j]=current;if(!open.Contains(j))open.Add(j);}
                }
            }
            return new List<Point>();
        }
    }
}
