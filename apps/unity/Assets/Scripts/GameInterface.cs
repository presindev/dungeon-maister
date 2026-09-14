using System;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace DungeonMaister.UnityGame
{
    public sealed class GameInterface : MonoBehaviour
    {
        GameSession session;WorldView world;VisualElement root,menu,game,modal,conversation,side,footer;
        Label heading,status,speaker,caption,hoverLabel;TextField composer;ScrollView journal;Image portrait;
        string selectedItem,previewPack;Button paletteButton;JObject itemDescriptions;
        string scope="",seenUtterance="";string draft="",addressee="dm",panel="journal",selected;bool refreshing;float advanceAt,draftAt;bool draftDirty;
        readonly Color ink=new Color(.08f,.14f,.18f),paper=new Color(.91f,.84f,.67f),gold=new Color(.83f,.65f,.37f);
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]static void Bootstrap(){if(FindFirstObjectByType<GameInterface>()!=null)return;var go=new GameObject("Dungeon mAIster");go.AddComponent<GameInterface>();}
        void Awake(){
            Application.targetFrameRate=60;session=gameObject.AddComponent<GameSession>();world=new GameObject("Shrine World").AddComponent<WorldView>();world.Initialize();
            var document=gameObject.AddComponent<UIDocument>();var settings=ScriptableObject.CreateInstance<PanelSettings>();settings.scaleMode=PanelScaleMode.ScaleWithScreenSize;settings.referenceResolution=new Vector2Int(1440,900);settings.screenMatchMode=PanelScreenMatchMode.MatchWidthOrHeight;settings.match=.5f;settings.themeStyleSheet=Resources.Load<ThemeStyleSheet>("UI/Default");document.panelSettings=settings;root=document.rootVisualElement;root.style.flexGrow=1;root.pickingMode=PickingMode.Ignore;root.style.color=paper;
            Build();session.Changed+=Refresh;world.EntityClicked+=OpenContext;world.GroundClicked+=(x,y)=>{FlushDraft();session.Send("navigate",x:x,y:y);};world.Hovered+=id=>hoverLabel.text=id==null?"":(string)world.Targets.FirstOrDefault(e=>(string)e["id"]==id)?["name"];
            root.RegisterCallback<GeometryChangedEvent>(_=>Viewport());Refresh();
        }
        VisualElement Box(VisualElement parent,Color? color=null){var box=new VisualElement();if(color.HasValue)box.style.backgroundColor=color.Value;box.style.paddingLeft=14;box.style.paddingRight=14;box.style.paddingTop=10;box.style.paddingBottom=10;parent.Add(box);return box;}
        Label Label(VisualElement parent,string text,int size=16){var label=new Label(text);label.style.fontSize=size;label.style.whiteSpace=WhiteSpace.Normal;label.style.color=paper;parent.Add(label);return label;}
        Button Button(VisualElement parent,string text,Action action){var b=new Button(action){text=text};b.style.minHeight=32;b.style.marginBottom=5;b.style.backgroundColor=new Color(.23f,.34f,.34f);b.style.color=paper;b.style.borderTopWidth=0;b.style.borderBottomWidth=0;b.style.borderLeftWidth=0;b.style.borderRightWidth=0;parent.Add(b);return b;}
        VisualElement Row(VisualElement parent){var r=new VisualElement();r.style.flexDirection=FlexDirection.Row;parent.Add(r);return r;}
        void Build(){
            menu=Box(root,ink);menu.style.position=Position.Absolute;menu.style.left=0;menu.style.right=0;menu.style.top=0;menu.style.bottom=0;
            game=new VisualElement();game.pickingMode=PickingMode.Ignore;game.style.position=Position.Absolute;game.style.left=0;game.style.right=0;game.style.top=0;game.style.bottom=0;root.Add(game);
            var top=Box(game,ink);top.style.position=Position.Absolute;top.style.left=0;top.style.right=340;top.style.top=0;top.style.height=52;top.style.flexDirection=FlexDirection.Row;heading=Label(top,"",21);heading.style.flexGrow=1;paletteButton=Button(top,"Art: Moonwater",TogglePalette);Button(top,"Campaigns",()=>{FlushDraft();session.Shelf();});
            side=Box(game,ink);side.style.position=Position.Absolute;side.style.right=0;side.style.width=340;side.style.top=0;side.style.bottom=0;
            footer=Box(game,ink);footer.style.position=Position.Absolute;footer.style.left=0;footer.style.right=340;footer.style.bottom=0;footer.style.height=220;
            conversation=Row(footer);portrait=new Image();portrait.style.width=68;portrait.style.height=68;portrait.style.marginRight=12;conversation.Add(portrait);var text=new VisualElement();text.style.flexGrow=1;conversation.Add(text);speaker=Label(text,"Narration",17);caption=Label(text,"",14);caption.style.maxHeight=52;caption.style.overflow=Overflow.Hidden;
            var compose=Row(footer);compose.style.marginTop=8;composer=new TextField(){multiline=true};composer.style.flexGrow=1;composer.style.height=70;composer.maxLength=2000;composer.style.fontSize=16;compose.Add(composer);var input=composer.Q<VisualElement>("unity-text-input");if(input!=null){input.style.backgroundColor=new Color(.12f,.2f,.23f);input.style.color=paper;}Button(compose,"Send",Submit);
            composer.RegisterValueChangedCallback(e=>{if(refreshing)return;draft=e.newValue;draftDirty=true;draftAt=Time.unscaledTime+.4f;});
            composer.RegisterCallback<KeyDownEvent>(e=>{if(e.keyCode==KeyCode.Return&&!e.shiftKey){e.StopImmediatePropagation();Submit();}});
            var actions=Row(footer);Button(actions,"Back to narration",()=>Address("dm"));Button(actions,"Talk to Iona",()=>Address("companion"));Button(actions,"Stop travelling",()=>session.Send("stop"));
            status=Label(footer,"",12);status.style.color=new Color(1,.76f,.51f);hoverLabel=Label(game,"",14);hoverLabel.style.position=Position.Absolute;hoverLabel.style.left=20;hoverLabel.style.top=60;hoverLabel.pickingMode=PickingMode.Ignore;
            modal=Box(root,new Color(.06f,.11f,.15f,.98f));modal.style.position=Position.Absolute;modal.style.left=Length.Percent(22);modal.style.right=Length.Percent(22);modal.style.top=Length.Percent(18);modal.style.maxHeight=Length.Percent(52);modal.style.display=DisplayStyle.None;
        }
        void Viewport(){float w=Mathf.Max(1,root.resolvedStyle.width),h=Mathf.Max(1,root.resolvedStyle.height);world.SetViewport(0,52/h,Mathf.Max(.3f,(w-340)/w),Mathf.Max(.25f,(h-272)/h));}
        void Refresh(){
            if(root==null)return;refreshing=true;var scene=session.Scene;bool playing=scene!=null;menu.style.display=playing?DisplayStyle.None:DisplayStyle.Flex;game.style.display=playing?DisplayStyle.Flex:DisplayStyle.None;Viewport();
            if(!playing){scope="";previewPack=null;world.Display(null);BuildShelf();refreshing=false;return;}
            string identity=scene["campaignId"]+"/"+scene["branchId"];
            if(identity!=scope){previewPack=null;scope=identity;draft=(string)scene["ui"]["draft"]??"";draftDirty=false;}
            if(session.LastUtteranceId!=seenUtterance){seenUtterance=session.LastUtteranceId;if(draft==session.LastUtteranceText){draft="";draftDirty=false;}}addressee=(string)scene["ui"]["addressee"]??"dm";composer.SetValueWithoutNotify(draft);
            world.Display(scene,previewPack);string artPack=previewPack??(string)scene["pack"];paletteButton.text="Art: "+(artPack=="marsh-v1"?"Moonwater":"Autumn ember")+(previewPack==null?"":" (preview)");
            heading.text=(string)scene["title"];status.text=session.Error.Length>0?session.Error:$"HP {scene["player"]["hp"]}/{scene["player"]["maxHp"]}   •   Turn {scene["clock"]}   •   Autosaved";
            var pending=scene["interruption"]["pending"];string target=addressee;
            if(target=="dm"&&pending?.Type==JTokenType.Object&&(string)pending["type"]=="conversation")target=DungeonMaister.Engine.OfflineDM.ConversationTarget(pending.ToObject<DungeonMaister.Engine.Pending>());
            speaker.text=target=="dm"?"Describe your action or speak to the DM":target=="companion"?"Speaking to Iona":target=="ferryman"?"Speaking to Tamsin":"Speaking to the Reed Keeper";
            portrait.image=Resources.Load<Texture2D>($"Art/{artPack}-portrait-{(target=="dm"?"hero":target)}");
            caption.text=pending?.Type==JTokenType.Object?(string)pending["text"]:(string)scene["log"].LastOrDefault()?["text"]??"";
            BuildSide();refreshing=false;
        }
        public void TogglePalette(){if(session.Scene==null)return;previewPack=previewPack==null?((string)session.Scene["pack"]=="marsh-v1"?"ember-v1":"marsh-v1"):null;Refresh();}
        void BuildShelf(){menu.Clear();var image=new Image{image=Resources.Load<Texture2D>("Art/marsh-v1-menu"),scaleMode=ScaleMode.ScaleToFit};image.style.position=Position.Absolute;image.style.left=0;image.style.top=0;image.style.bottom=0;image.style.width=Length.Percent(62);image.pickingMode=PickingMode.Ignore;menu.Add(image);
            var shelf=Box(menu,new Color(.08f,.14f,.18f,.96f));shelf.style.marginLeft=Length.Percent(55);shelf.style.flexGrow=1;Label(shelf,"DUNGEON\nmAIster",34);Label(shelf,"Your stories leave a mark.",16);Button(shelf,"New story",NewStory);Button(shelf,"Import save",ImportDialog);
            if(!session.Ready){Label(shelf,session.Error.Length>0?session.Error:"Opening your campaign shelf…");return;}
            var scroll=new ScrollView();scroll.style.flexGrow=1;shelf.Add(scroll);
            foreach(var party in session.Parties()){
                if((bool?)party["corrupt"]==true){Label(scroll,"A save could not be read. Import an intact archive to recover it.");continue;}
                string campaign=(string)party["campaignId"],branch=(string)party["branchId"];var card=Box(scroll,new Color(.16f,.24f,.27f));card.style.marginBottom=9;Label(card,(string)party["title"],18);Label(card,$"{party["hero"]} • turn {party["clock"]}",13);if(party["outcome"]?.Type==JTokenType.String)Label(card,(string)party["outcome"],13);Button(card,"Continue story",()=>{draft="";session.Load(campaign,branch);});Button(card,"Delete party",()=>Confirm("Delete "+party["hero"]+"’s party?","All of this party’s timelines and checkpoints will be removed.",()=>session.Delete(campaign)));
            }if(session.Error.Length>0)Label(shelf,session.Error);
        }
        public void OpenPanel(string name){if(name!="journal"&&name!="inventory"&&name!="saves")throw new ArgumentException("Unknown panel");session.StopTravel();FlushDraft();panel=name;BuildSide();}
        void BuildSide(){side.Clear();var tabs=Row(side);Button(tabs,"Journal",()=>OpenPanel("journal"));Button(tabs,"Inventory",()=>OpenPanel("inventory"));Button(tabs,"Saves",()=>OpenPanel("saves"));var scene=session.Scene;
            if(panel=="inventory"){BuildInventory(scene);return;}
            if(panel=="saves"){
                Label(side,"Bookmarks & timelines",20);Button(side,"New checkpoint",()=>{ShowModal("Name this moment");var name=new TextField(){value="A moment at the shrine"};modal.Add(name);Button(modal,"Save checkpoint",()=>{FlushDraft();session.Checkpoint(name.value);CloseModal();});});
                var scroll=new ScrollView();scroll.style.flexGrow=1;side.Add(scroll);foreach(var cp in session.Checkpoints()){string id=(string)cp["id"];Button(scroll,"Resume: "+cp["name"],()=>{FlushDraft();session.Restore(id);});}Button(side,"Export timeline",ExportDialog);Button(side,"Import save",ImportDialog);return;
            }
            Label(side,"Your journal",21);journal=new ScrollView();journal.style.flexGrow=1;side.Add(journal);
            var premise=Label(journal,(string)scene["premise"],14);premise.style.marginBottom=16;
            foreach(var entry in scene["log"]){
                string type=(string)entry["type"],text=(string)entry["text"];
                if(string.IsNullOrEmpty(text)||type=="PlayerUtterance"||type=="Resumed"||type=="TravelStopped")continue;
                var category=Label(journal,type=="DiceRolled"?"DICE & CONSEQUENCES":type=="Inspected"?"OBSERVATIONS":"YOUR STORY",11);category.style.color=gold;
                var line=Label(journal,text,14);line.style.marginBottom=12;
            }
            journal.schedule.Execute(()=>journal.scrollOffset=new Vector2(0,float.MaxValue));
            var pending=scene["interruption"]["pending"];if(pending?.Type==JTokenType.Object&&(string)pending["type"]=="announcement")Button(side,"Continue",()=>session.Send("continue"));
        }
        public void SelectInventoryItem(string id){if(session.Scene==null||!session.Scene["inventory"].Values<string>().Contains(id))return;selectedItem=id;BuildSide();}
        void BuildInventory(JObject scene){
            if(itemDescriptions==null)itemDescriptions=JObject.Parse(Resources.Load<TextAsset>("UI/Items").text);
            Label(side,"Your belongings",21);Label(side,$"{scene["player"]["name"]} · {scene["inventory"].Count()} items carried",13);
            var scroll=new ScrollView();scroll.style.flexGrow=1;side.Add(scroll);
            var grid=new VisualElement();grid.style.flexDirection=FlexDirection.Row;grid.style.flexWrap=Wrap.Wrap;scroll.Add(grid);
            var carried=scene["inventory"].Values<string>().ToArray();if(!carried.Contains(selectedItem))selectedItem=null;
            foreach(string id in carried){
                var info=itemDescriptions[id];var button=new Button(()=>SelectInventoryItem(id));button.name="item-"+id;button.tooltip=(string)info?["text"];
                button.style.width=94;button.style.height=120;button.style.flexShrink=0;button.style.paddingLeft=3;button.style.paddingRight=3;button.style.paddingTop=6;button.style.paddingBottom=6;button.style.alignItems=Align.Center;button.style.marginRight=5;button.style.marginBottom=5;button.style.backgroundColor=id==selectedItem?new Color(.29f,.39f,.34f):new Color(.15f,.23f,.25f);
                var image=new Image(){image=Resources.Load<Texture2D>("Art/item-"+id.Replace(' ','-')),scaleMode=ScaleMode.ScaleToFit};image.style.height=40;image.style.width=40;image.style.flexShrink=0;button.Add(image);
                Label(button,(string)info?["name"]??id,12);Label(button,(string)info?["category"]??"Item",10);grid.Add(button);
            }
            for(int i=carried.Length;i<12;i++){var slot=new VisualElement();slot.style.width=94;slot.style.height=120;slot.style.marginRight=5;slot.style.marginBottom=5;slot.style.backgroundColor=new Color(.1f,.18f,.2f);grid.Add(slot);}
            var detail=Box(scroll,new Color(.11f,.19f,.21f));detail.style.marginTop=10;
            if(selectedItem==null){Label(detail,carried.Length==0?"Your pack is empty. Look for supplies in the shrine.":"Select an item to examine it.",14);return;}
            var item=itemDescriptions[selectedItem];Label(detail,(string)item?["name"]??selectedItem,18);Label(detail,(string)item?["text"]??"Describe your intention to the DM.",14);
            if(selectedItem=="lantern")Button(detail,(bool)scene["lanternLit"]?"Shutter lantern":"Light lantern",()=>session.Send("lantern"));
            else Button(detail,"Describe how you use it",()=>{OpenPanel("journal");composer.Focus();});
        }
        void ShowModal(string title){session.StopTravel();FlushDraft();modal.Clear();modal.style.display=DisplayStyle.Flex;world.InputAllowed=false;Label(modal,title,23);Button(modal,"Close",CloseModal);}
        void CloseModal(){modal.style.display=DisplayStyle.None;world.InputAllowed=true;}
        void Confirm(string title,string description,Action action){ShowModal(title);Label(modal,description);Button(modal,"Delete party",()=>{action();CloseModal();});}
        void NewStory(){ShowModal("Begin a new story");var name=new TextField("Name"){value="Rowan"};var premise=new TextField("Personal premise (optional)"){multiline=true};premise.style.height=70;var tone=new DropdownField("Tone",new System.Collections.Generic.List<string>{"Wonder & wit","Quiet mystery","Bold adventure"},0);var pack=new DropdownField("Palette",new System.Collections.Generic.List<string>{"Moonwater","Autumn ember"},0);modal.Add(name);modal.Add(premise);modal.Add(tone);modal.Add(pack);Button(modal,"Enter the shrine",()=>{CloseModal();session.Create(name.value,premise.value,tone.value,pack.index==0?"marsh-v1":"ember-v1");});}
        public void OpenContext(string id){
            var entity=world.Targets.FirstOrDefault(e=>(string)e["id"]==id);if(entity==null)return;
            selected=id;world.SelectEntity(id);ShowModal((string)entity["name"]);
            if(id!="companion")Button(modal,"Examine",()=>{CloseModal();session.Send("inspect",target:id);});
            if(id=="guardian"||id=="ferryman"||id=="companion")Button(modal,"Talk",()=>{CloseModal();FlushDraft();if(id!="companion")session.Send("navigate",target:id,action:"talk");Address(id);});
            var facts=session.Scene["facts"];
            bool complete=id=="crate"?session.Scene["inventory"].Values<string>().Contains("spade"):id=="ferryman"?(bool)facts["rescued"]:id=="sluice"?(bool)facts["channelOpen"]:false;
            if(id!="guardian"&&id!="companion"&&!complete){
                string label=id=="crate"?"Take supplies":id=="ferryman"?"Help Tamsin":id=="sluice"?"Clear silt":id=="bell"?"Take bell":id=="inscription"?"Read inscription":id=="exit"?"Leave shrine":"Interact";
                Button(modal,label,()=>{CloseModal();FlushDraft();session.Send("navigate",target:id,action:"interact");});
            }
            if(id=="guardian"&&!(bool)facts["guardianFriendly"]&&!(bool)facts["guardianDefeated"])Button(modal,"Attack",()=>{CloseModal();FlushDraft();session.Send("navigate",target:id,action:"attack");});
        }

        void Address(string who){FlushDraft();addressee=who;session.Send("ui",draft:draft,addressee:who);composer.Focus();}
        void FlushDraft(){if(!draftDirty||session.Scene==null||session.JobOpen)return;draftDirty=false;session.Send("ui",draft:draft,addressee:addressee);} // a draft waits while the DM is answering (D3)
        void Submit(){if(string.IsNullOrWhiteSpace(draft)||session.SubmissionPending)return;string text=draft;FlushDraft();if(session.UseJobs)session.Say(text,addressee);else session.Send("utterance",text:text,addressee:addressee);composer.Focus();}
        void ExportDialog(){
            FlushDraft();ShowModal("Export timeline");
            Label(modal,"Copy this archive to keep a backup or move this timeline between desktop and the demo.",14);
            var field=new TextField(){multiline=true,value="Waiting for saved progress…",isReadOnly=true};field.style.height=180;modal.Add(field);
            string json="";var copy=new Button(()=>GUIUtility.systemCopyBuffer=json){text="Copy archive"};copy.SetEnabled(false);modal.Add(copy);
            var status=Label(modal,"",13);var files=GetComponent<ArchiveFiles>()??gameObject.AddComponent<ArchiveFiles>();
            var download=new Button(()=>files.Download(json,message=>status.text=message,message=>status.text=message)){text="Save JSON file"};download.SetEnabled(false);modal.Add(download);
            StartCoroutine(session.ExportCommitted(archive=>{if(!modal.Contains(field))return;json=archive;field.SetValueWithoutNotify(archive);copy.SetEnabled(true);download.SetEnabled(true);}));
        }

        void ImportDialog(){ShowModal("Import a saved timeline");Label(modal,"Paste an exported archive. Existing timelines will be preserved.",14);var field=new TextField(){multiline=true};field.style.height=180;modal.Add(field);
#if UNITY_WEBGL && !UNITY_EDITOR
            var files=GetComponent<ArchiveFiles>()??gameObject.AddComponent<ArchiveFiles>();
            Button(modal,"Choose JSON file",()=>files.Choose(json=>{if(modal.Contains(field))field.SetValueWithoutNotify(json);},message=>session.Failure(new Exception(message))));
#else
            Button(modal,"Choose JSON file",()=>ChooseLocalArchive(ArchiveFiles.DefaultDirectory,field.value));
#endif
            Button(modal,"Import",()=>{session.Import(field.value);if(session.Error.Length==0)CloseModal();});}
#if !UNITY_WEBGL || UNITY_EDITOR
        void ChooseLocalArchive(string directory,string previous){
            ShowModal("Choose a saved timeline");
            var path=new TextField("Folder"){value=directory};modal.Add(path);
            Button(modal,"Open folder",()=>ChooseLocalArchive(path.value,previous));
            Button(modal,"Back to import",()=>{ImportDialog();modal.Query<TextField>().First().SetValueWithoutNotify(previous);});
            try{
                var parent=System.IO.Directory.GetParent(directory);if(parent!=null)Button(modal,"Parent folder",()=>ChooseLocalArchive(parent.FullName,previous));
                if(!System.IO.Directory.Exists(directory)){Label(modal,"This folder does not exist yet. Choose its parent or enter another folder.",13);return;}
                var list=new ScrollView();list.style.height=180;modal.Add(list);
                foreach(string folder in System.IO.Directory.EnumerateDirectories(directory).OrderBy(p=>p))Button(list,"Folder: "+System.IO.Path.GetFileName(folder),()=>ChooseLocalArchive(folder,previous));
                foreach(string file in System.IO.Directory.EnumerateFiles(directory,"*.json").OrderBy(p=>p))Button(list,System.IO.Path.GetFileName(file),()=>{
                    try{string json=ArchiveFiles.Read(file);ImportDialog();var field=modal.Query<TextField>().First();field.SetValueWithoutNotify(json);}catch(Exception e){session.Failure(e);}
                });
            }catch(Exception e){Label(modal,e.Message,13);}
        }
#endif
        void Update(){if(session==null||session.Scene==null)return;if(draftDirty&&Time.unscaledTime>=draftAt)FlushDraft();if(world.InputAllowed&&session.Scene["navigation"]?.Type==JTokenType.Object&&Time.unscaledTime>=advanceAt&&!session.Busy){advanceAt=Time.unscaledTime+.18f;session.Send("advance");}
            var keyboard=Keyboard.current;if(keyboard==null)return;bool typing=root.focusController.focusedElement is TextElement||root.focusController.focusedElement is TextField;if(typing)return;
            if(world.InputAllowed&&keyboard.fKey.wasPressedThisFrame){var ids=world.Targets.Select(e=>(string)e["id"]).ToArray();if(ids.Length>0){selected=ids[(Array.IndexOf(ids,selected)+1)%ids.Length];world.SelectEntity(selected);hoverLabel.text=(string)world.Targets.First(e=>(string)e["id"]==selected)["name"];}}
            if(world.InputAllowed&&keyboard.eKey.wasPressedThisFrame&&selected!=null&&world.Targets.Any(e=>(string)e["id"]==selected))OpenContext(selected);
            if(keyboard.iKey.wasPressedThisFrame)OpenPanel("inventory");if(keyboard.jKey.wasPressedThisFrame)OpenPanel("journal");if(keyboard.slashKey.wasPressedThisFrame)composer.Focus();if(keyboard.escapeKey.wasPressedThisFrame){CloseModal();session.Send("stop");}
            if(!world.InputAllowed)return;
            int dx=keyboard.dKey.wasPressedThisFrame||keyboard.rightArrowKey.wasPressedThisFrame?1:keyboard.aKey.wasPressedThisFrame||keyboard.leftArrowKey.wasPressedThisFrame?-1:0;int dy=keyboard.sKey.wasPressedThisFrame||keyboard.downArrowKey.wasPressedThisFrame?1:keyboard.wKey.wasPressedThisFrame||keyboard.upArrowKey.wasPressedThisFrame?-1:0;
            if(dx!=0||dy!=0){FlushDraft();session.Send("navigate",x:(double)session.Scene["player"]["x"]+dx,y:(double)session.Scene["player"]["y"]+dy);}
        }
        void OnApplicationFocus(bool focused){if(!focused)FlushDraft();}
    }
}
