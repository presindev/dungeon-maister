#nullable enable
using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Newtonsoft.Json.Serialization;

namespace DungeonMaister.Engine
{
    public static class SaveJson
    {
        // Every object<->token conversion in the engine goes through this pinned serializer.
        // JsonSerializer.Create (not CreateDefault) ignores JsonConvert.DefaultSettings, so a
        // host process that sets global naming/null/date handling cannot change save bytes or hashes.
        public static readonly JsonSerializer Serializer=JsonSerializer.Create(new JsonSerializerSettings{
            ContractResolver=new DefaultContractResolver(),
            NullValueHandling=NullValueHandling.Include,
            DefaultValueHandling=DefaultValueHandling.Include,
            DateParseHandling=DateParseHandling.None,
            FloatParseHandling=FloatParseHandling.Double,
            TypeNameHandling=TypeNameHandling.None,
            MetadataPropertyHandling=MetadataPropertyHandling.Ignore,
            ReferenceLoopHandling=ReferenceLoopHandling.Error,
            MaxDepth=128,
            Culture=CultureInfo.InvariantCulture,
            Formatting=Formatting.None
        });
        public static JToken ToToken(object value)=>value is JToken token?token:JToken.FromObject(value,Serializer);
        public static T FromToken<T>(JToken token)=>token.ToObject<T>(Serializer)!;
        public static JToken Parse(string json)
        {
            using(var reader=new JsonTextReader(new StringReader(PreserveSurrogates(json))){DateParseHandling=DateParseHandling.None,FloatParseHandling=FloatParseHandling.Double,MaxDepth=128}){
                var result=JToken.Load(reader,new JsonLoadSettings{DuplicatePropertyNameHandling=DuplicatePropertyNameHandling.Error});
                if(reader.Read())throw new GameError("Trailing archive content.");return result;
            }
        }
        // Json.NET substitutes U+FFFD for escaped lone surrogates. JS preserves
        // those UTF-16 code units and hashes their well-formed JSON escapes.
        // Decode only surrogate escapes inside string tokens before Json.NET reads
        // them; leave controls, delimiters and all other escapes to its validator.
        static string PreserveSurrogates(string json)
        {
            var output=new StringBuilder();bool inside=false;
            for(int i=0;i<json.Length;i++){
                char c=json[i];
                if(c=='"'){inside=!inside;output.Append(c);continue;}
                if(inside&&c=='\\'&&i+1<json.Length){
                    if(json[i+1]=='u'&&i+5<json.Length&&ushort.TryParse(json.Substring(i+2,4),NumberStyles.AllowHexSpecifier,CultureInfo.InvariantCulture,out ushort code)&&code>=0xd800&&code<=0xdfff){output.Append((char)code);i+=5;continue;}
                    output.Append(c).Append(json[++i]);continue;
                }
                output.Append(c);
            }return output.ToString();
        }
        // JSON.stringify-compatible encoding for the legacy state/hash domain.
        // Object insertion order is preserved, with JS integer-index keys first.
        public static string Stringify(object value)=>Encode(ToToken(value));
        public static string Hash(object value)=>HashText(Stringify(value));
        public static string HashText(string text){using(var sha=SHA256.Create())return string.Concat(sha.ComputeHash(Encoding.UTF8.GetBytes(text)).Select(b=>b.ToString("x2",CultureInfo.InvariantCulture)));}
        static string Quote(string text)
        {
            var b=new StringBuilder("\"");
            for(int i=0;i<text.Length;i++){
                char c=text[i];switch(c){case '"':b.Append("\\\"");break;case '\\':b.Append("\\\\");break;case '\b':b.Append("\\b");break;case '\f':b.Append("\\f");break;case '\n':b.Append("\\n");break;case '\r':b.Append("\\r");break;case '\t':b.Append("\\t");break;default:
                    if(c<32||(char.IsSurrogate(c)&&!(char.IsHighSurrogate(c)&&i+1<text.Length&&char.IsLowSurrogate(text[i+1]))&&!(char.IsLowSurrogate(c)&&i>0&&char.IsHighSurrogate(text[i-1]))))b.Append("\\u").Append(((int)c).ToString("x4",CultureInfo.InvariantCulture));else b.Append(c);break;
                }
            }return b.Append('"').ToString();
        }
        static string Number(double number)
        {
            if(double.IsInfinity(number)||double.IsNaN(number))return "null";if(number==0)return "0";
            string raw=number.ToString("R",CultureInfo.InvariantCulture).ToLowerInvariant();int e=raw.IndexOf('e');
            if(e<0)return raw;
            int exponent=int.Parse(raw.Substring(e+1),CultureInfo.InvariantCulture);string mantissa=raw.Substring(0,e);
            if(Math.Abs(number)>=1e-6&&Math.Abs(number)<1e21){bool neg=mantissa.StartsWith("-",StringComparison.Ordinal);if(neg)mantissa=mantissa.Substring(1);int dot=mantissa.IndexOf('.');if(dot<0)dot=mantissa.Length;string digits=mantissa.Replace(".","");int point=dot+exponent;string expanded=point<=0?"0."+new string('0',-point)+digits:point>=digits.Length?digits+new string('0',point-digits.Length):digits.Insert(point,".");return (neg?"-":"")+expanded;}
            return mantissa+"e"+(exponent>=0?"+":"")+exponent.ToString(CultureInfo.InvariantCulture);
        }
        static string Encode(JToken t)
        {
            switch(t.Type){
                case JTokenType.Object:
                    bool Index(string name,out uint index)=>uint.TryParse(name,NumberStyles.None,CultureInfo.InvariantCulture,out index)&&index<uint.MaxValue&&index.ToString(CultureInfo.InvariantCulture)==name;
                    var properties=((JObject)t).Properties().ToList();var ordered=properties.Where(p=>Index(p.Name,out _)).OrderBy(p=>uint.Parse(p.Name,CultureInfo.InvariantCulture)).Concat(properties.Where(p=>!Index(p.Name,out _)));
                    return "{"+string.Join(",",ordered.Select(p=>Quote(p.Name)+":"+Encode(p.Value)))+"}";
                case JTokenType.Array:return "["+string.Join(",",((JArray)t).Select(Encode))+"]";
                case JTokenType.String:return Quote((string)t!);
                case JTokenType.Boolean:return (bool)t?"true":"false";
                case JTokenType.Integer:case JTokenType.Float:return Number((double)t);
                case JTokenType.Null:return "null";
                default:throw new GameError("Unsupported JSON value.");
            }
        }
        public static State ReadState(JToken token)
        {
            // Missing required members must not silently acquire C# field defaults.
            var sample=(JObject)ToToken(World.Create("shape",0));
            void Shape(JToken expected,JToken? actual,string path){
                Contracts.Require(actual!=null,$"Missing save field {path}.");
                if(expected.Type==JTokenType.Object){Contracts.Require(actual is JObject,$"Invalid save object {path}.");foreach(var p in ((JObject)expected).Properties())Shape(p.Value,actual![p.Name],path+"."+p.Name);}
                else if(expected.Type==JTokenType.Array){Contracts.Require(actual is JArray,$"Invalid save array {path}.");}
                else if(expected.Type==JTokenType.Integer||expected.Type==JTokenType.Float)Contracts.Require(actual!.Type==JTokenType.Integer||actual.Type==JTokenType.Float,$"Invalid save number {path}.");
                else if(expected.Type!=JTokenType.Null)Contracts.Require(actual!.Type==expected.Type,$"Invalid save value {path}.");
            }
            Shape(sample,token,"state");
            foreach(var entity in token["entities"]!)Shape(sample["entities"]![0]!,entity,"state.entities[]");
            foreach(var entry in token["log"]!)Shape(sample["log"]![0]!,entry,"state.log[]");
            foreach(var id in token["interruption"]!["delivered"]!)Contracts.Require(id.Type==JTokenType.String,"Invalid delivered interruption ID.");
            void PendingShape(JToken pending){
                Shape((JObject)ToToken(new {id="",type="",text=""}),pending,"state.interruption.pending");
                if(pending["proposal"]!=null&&pending["proposal"]!.Type!=JTokenType.Null)Shape((JObject)ToToken(new Proposal()),pending["proposal"],"state.interruption.proposal");
            }
            foreach(var pending in token["interruption"]!["queue"]!)PendingShape(pending);
            if(token["interruption"]!["pending"]!.Type!=JTokenType.Null)PendingShape(token["interruption"]!["pending"]!);
            Contracts.Require(token["outcome"]!.Type==JTokenType.Null||token["outcome"]!.Type==JTokenType.String,"Invalid outcome.");
            if(token["lanternLit"]!=null)Contracts.Require(token["lanternLit"]!.Type==JTokenType.Boolean,"Invalid lantern.");
            foreach(var actor in new[]{"player","companion"}){
                // Positions are fractional; resources must never be rounded during deserialization.
                foreach(var field in new[]{"hp","maxHp"})Integer(token[actor]![field]!,field);
            }
            foreach(var field in new[]{"seed","rng","revision","clock","variant","guardianHp"})Integer(token[field]!,field);
            foreach(var field in new[]{"trust","alarm"})Integer(token["facts"]![field]!,field);
            var s=FromToken<State>(token);Contracts.ValidateState(s);return s;
        }
        static void Integer(JToken token,string label){double value=(double)token;Contracts.Require(Contracts.Finite(value)&&Math.Floor(value)==value&&Math.Abs(value)<=9007199254740991,$"Invalid {label}.");}
    }
}
