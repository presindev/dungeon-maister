using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using DungeonMaister.Engine;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering.Universal;

namespace DungeonMaister.UnityGame
{
    public sealed class WorldView : MonoBehaviour
    {
        public event Action<string> EntityClicked;
        public event Action<double,double> GroundClicked;
        public event Action<string> Hovered;
        readonly Dictionary<string,Sprite> sprites=new Dictionary<string,Sprite>();
        readonly List<GameObject> visuals=new List<GameObject>();
        readonly Dictionary<string,(SpriteRenderer renderer,Vector3 target,string facing,int hp)> actors=new Dictionary<string,(SpriteRenderer,Vector3,string,int)>();
        JObject scene;Camera view;string pack="marsh-v1",hover;Texture2D pixel;Sprite solid;
        LineRenderer pathLine,selectionRing;Material feedbackMaterial;string keyboardSelection;
        Vector2 previewAt=new Vector2(float.NaN,float.NaN);
        public IEnumerable<JToken> Targets=>scene==null?Enumerable.Empty<JToken>():scene["entities"].Concat(scene["companion"]?["x"]?.Type==JTokenType.Float||scene["companion"]?["x"]?.Type==JTokenType.Integer?new[]{scene["companion"]}:Array.Empty<JToken>());
        public bool InputAllowed=true;
        public void SelectEntity(string id){keyboardSelection=id;ShowSelection(id);}
        LineRenderer MakeLine(string name,float width){var go=new GameObject(name);go.transform.SetParent(transform,false);var line=go.AddComponent<LineRenderer>();line.sharedMaterial=feedbackMaterial;line.useWorldSpace=true;line.startWidth=line.endWidth=width;line.startColor=line.endColor=new Color(1,.8f,.4f,.9f);line.sortingOrder=490;line.positionCount=0;return line;}
        void ShowSelection(string id){
            if(selectionRing==null)return;var entity=Targets.FirstOrDefault(e=>(string)e["id"]==id);
            if(entity==null){selectionRing.positionCount=0;return;}
            selectionRing.positionCount=33;
            for(int i=0;i<33;i++){float angle=i*Mathf.PI/16;selectionRing.SetPosition(i,new Vector3((float)entity["x"]+.5f+Mathf.Cos(angle)*.56f,-(float)entity["y"]-.65f+Mathf.Sin(angle)*.24f,0));}
        }
        void ClearPointer(){if(hover!=null){hover=null;Hovered?.Invoke(null);}if(pathLine!=null)pathLine.positionCount=0;previewAt=new Vector2(float.NaN,float.NaN);ShowSelection(keyboardSelection);}
        public void PreviewDestination(double x,double y){
            if(scene==null||pathLine==null)return;
            var point=new Vector2((float)x,(float)y);if(Vector2.Distance(point,previewAt)<.12f)return;previewAt=point;
            var start=new Point((double)scene["player"]["x"],(double)scene["player"]["y"]);
            var occupied=scene["entities"].Select(e=>new Point((double)e["x"],(double)e["y"])).ToArray();
            var path=Geometry.RoutePath(scene["map"].Values<string>().ToArray(),start,new Point(x,y),occupied);
            pathLine.positionCount=path.Count==0?0:path.Count+1;if(path.Count==0)return;
            pathLine.SetPosition(0,new Vector3((float)start.X+.5f,-(float)start.Y-.5f,0));
            for(int i=0;i<path.Count;i++)pathLine.SetPosition(i+1,new Vector3((float)path[i].X+.5f,-(float)path[i].Y-.5f,0));
        }
        public void Initialize(){
            view=Camera.main;if(view==null){var camera=new GameObject("World Camera");camera.tag="MainCamera";view=camera.AddComponent<Camera>();}
            view.orthographic=true;view.orthographicSize=8.2f;view.transform.position=new Vector3(11.5f,-7.5f,-10);view.backgroundColor=new Color(.035f,.065f,.085f);view.clearFlags=CameraClearFlags.SolidColor;
            feedbackMaterial=new Material(Shader.Find("Sprites/Default"));pathLine=MakeLine("Travel preview",.045f);selectionRing=MakeLine("Selected object",.055f);
            pixel=new Texture2D(1,1);pixel.SetPixel(0,0,Color.white);pixel.Apply();solid=UnityEngine.Sprite.Create(pixel,new Rect(0,0,1,1),new Vector2(0,1),1);
        }
        Sprite Sprite(string id){if(sprites.TryGetValue(id,out var found))return found;var texture=Resources.Load<Texture2D>("Art/"+id);if(texture==null)return null;texture.filterMode=FilterMode.Point;var sprite=UnityEngine.Sprite.Create(texture,new Rect(0,0,texture.width,texture.height),new Vector2(0,1),32);sprites[id]=sprite;return sprite;}
        SpriteRenderer Add(string id,Vector3 at,int order){var go=new GameObject(id);go.transform.SetParent(transform,false);go.transform.position=at;var r=go.AddComponent<SpriteRenderer>();r.sprite=Sprite(id);r.sortingOrder=order;visuals.Add(go);return r;}
        void Rectangle(string name,Vector3 at,Vector2 size,Color color,int order){var go=new GameObject(name);go.transform.SetParent(transform,false);go.transform.position=at;var r=go.AddComponent<SpriteRenderer>();r.sprite=solid;r.color=color;r.sortingOrder=order;go.transform.localScale=new Vector3(size.x,size.y,1);visuals.Add(go);}
        public void Display(JObject projection,string previewPack=null){
            var previous=actors.ToDictionary(a=>a.Key,a=>a.Value.renderer.transform.position);
            foreach(var go in visuals)Destroy(go);visuals.Clear();actors.Clear();scene=projection;
            ClearPointer();
            if(scene==null){view.enabled=false;return;}view.enabled=true;pack=previewPack??(string)scene["pack"];
            var map=scene["map"].Values<string>().ToArray();int variant=map[7][11]=='='?1:map[6][11]=='='?2:0;bool drained=(bool)scene["facts"]["channelOpen"];
            Add($"{pack}-terrain-{variant}-{(drained?1:0)}",Vector3.zero,-100);
            foreach(var entity in scene["entities"]){string id=(string)entity["id"];if(id=="ferryman"||id=="guardian")continue;
                bool changed=id=="crate"?scene["inventory"].Values<string>().Contains("spade"):id=="sluice"?drained:false;
                float x=(float)entity["x"],y=(float)entity["y"];Add($"{pack}-prop-{id}-{(changed?1:0)}",new Vector3(x-1,-y+1.5f,0),10+(int)(y*10));
            }
            foreach(var token in scene["entities"].Where(e=>(string)e["id"]=="guardian"||(string)e["id"]=="ferryman").Concat(new[]{scene["companion"],scene["player"]})){
                if(token["x"]==null||token["y"]==null)continue;string id=(string)token["id"],facing=(string)token["facing"]??(id=="guardian"?"west":"south");int hp=(int?)(token["hp"]??(id=="guardian"?scene["guardianHp"]:null))??10;
                var at=new Vector3((float)token["x"]-.125f,-(float)token["y"]+.25f,0);var r=Add($"{pack}-actor-{id}-{facing}-{(hp==0?"incapacitated":"idle")}-0",at,20+(int)((float)token["y"]*10));if(previous.TryGetValue(id,out var before)&&Vector3.Distance(before,at)<2)r.transform.position=before;actors[id]=(r,at,facing,hp);
            }
            for(int y=0;y<15;y++)for(int x=0;x<23;x++){
                bool visible=(bool)scene["visibility"][y][x];if(map[y][x]=='?')Rectangle("Unseen",new Vector3(x,-y,0),Vector2.one,new Color(.043f,.063f,.082f,1),500);
                else if(!visible)Rectangle("Explored",new Vector3(x,-y,0),Vector2.one,new Color(.03f,.06f,.075f,.87f),500);
                else {
                    float light=(float?)scene["light"]?[y]?[x]??.1f;
                    float shade=Mathf.Max(0,.12f-light*.25f);
                    if(shade>0)Rectangle("Visible shade",new Vector3(x,-y,0),Vector2.one,new Color(4f/255,9f/255,16f/255,shade),500);
                }
            }
        }
        public void SetViewport(float left,float top,float width,float height){if(view==null)return;view.rect=new Rect(left,1-top-height,width,height);float aspect=Screen.width*width/Mathf.Max(1,Screen.height*height);view.orthographicSize=Mathf.Max(7.8f,11.9f/aspect);}
        void OnDestroy(){if(feedbackMaterial!=null)Destroy(feedbackMaterial);foreach(var sprite in sprites.Values)Destroy(sprite);if(solid!=null)Destroy(solid);if(pixel!=null)Destroy(pixel);}
        void Update(){
            foreach(var entry in actors){var actor=entry.Value;bool moving=Vector3.Distance(actor.renderer.transform.position,actor.target)>.005f;actor.renderer.transform.position=Vector3.MoveTowards(actor.renderer.transform.position,actor.target,Time.unscaledDeltaTime*6);string state=actor.hp==0?"incapacitated":moving?"walk":"idle";int frame=moving?(int)(Time.unscaledTime/.16f)%2:0;actor.renderer.sprite=Sprite($"{pack}-actor-{entry.Key}-{actor.facing}-{state}-{frame}");}
            if(scene==null||view==null||!InputAllowed||Mouse.current==null){ClearPointer();return;}
            var mouse=Mouse.current.position.ReadValue();if(!view.pixelRect.Contains(mouse)){ClearPointer();return;}
            Vector3 p=view.ScreenToWorldPoint(new Vector3(mouse.x,mouse.y,10));double x=p.x-.5,y=-p.y-.5;
            string selected=null;double nearest=.8;
            foreach(var entity in Targets){double d=Math.Sqrt(Math.Pow((double)entity["x"]-x,2)+Math.Pow((double)entity["y"]-y,2));if(d<nearest){nearest=d;selected=(string)entity["id"];}}
            if(selected!=hover){hover=selected;Hovered?.Invoke(hover);}
            ShowSelection(selected??keyboardSelection);
            if(selected==null)PreviewDestination(x,y);else{pathLine.positionCount=0;previewAt=new Vector2(float.NaN,float.NaN);}
            if(Mouse.current.leftButton.wasPressedThisFrame||Mouse.current.rightButton.wasPressedThisFrame){if(selected!=null)EntityClicked?.Invoke(selected);else if(Mouse.current.leftButton.wasPressedThisFrame)GroundClicked?.Invoke(x,y);}
        }
    }
}
