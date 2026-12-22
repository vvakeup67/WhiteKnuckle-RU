using System;
using System.IO;
using System.Collections.Generic;
using BepInEx;
using HarmonyLib;
using UnityEngine;
[BepInPlugin(Id, "SAPS RU Industrial", "1.0.0")]
public sealed class SapsRu: BaseUnityPlugin {
 const string Id="dakilir.whiteknuckle.sapsru";
 static SapsRu mod;
 Harmony patches;
 readonly Dictionary<string,string> paths=new Dictionary<string,string>(StringComparer.Ordinal);
 readonly Dictionary<string,AudioClip> cache=new Dictionary<string,AudioClip>(StringComparer.Ordinal);
 readonly Queue<string> order=new Queue<string>();
 readonly HashSet<string> errors=new HashSet<string>();
 void Awake(){
  mod=this;
  string dir=Path.GetDirectoryName(Info.Location);
  foreach(var row in File.ReadAllLines(Path.Combine(dir,"voices.tsv"))){
   var p=row.Split('\t');
   if(p.Length!=2 || !p[0].StartsWith("ANN_",StringComparison.Ordinal) || !p[1].StartsWith("ANN_",StringComparison.Ordinal) || Path.GetFileName(p[1])!=p[1])continue;
   string file=Path.Combine(dir,"Voice",p[1]+".wav");
   if(File.Exists(file))paths[p[0]]=file;
  }
  patches=new Harmony(Id);
  try{
   var pre=new HarmonyMethod(typeof(SapsRu),"Before");
   var post=new HarmonyMethod(typeof(SapsRu),"AfterGet");
   foreach(string name in new[]{"PlayAnnouncement","ForceAnnouncement"})
    patches.Patch(AccessTools.DeclaredMethod(typeof(AnnouncementSource),name),prefix:pre);
   foreach(var method in AccessTools.GetDeclaredMethods(typeof(UT_AudioClipHandler.AudioSet)))
    if(method.Name=="GetClip" && method.ReturnType==typeof(AudioClip))patches.Patch(method,postfix:post);
   patches.Patch(AccessTools.DeclaredMethod(typeof(UT_AudioClipHandler.AudioSet),"PlaySound"),prefix:new HarmonyMethod(typeof(SapsRu),"BeforeSet"));
   var sample=Load("ANN_EmergencyCoreTemp");
   var test=AudioClip.Create("ANN_EmergencyCoreTemp",128,1,22050,false);
   var other=AudioClip.Create("SapsRu_test_other",128,1,22050,false);
   try {
    var probe=new UT_AudioClipHandler.AudioSet {clips=new List<AudioClip>{test,other}};
    var get=AccessTools.DeclaredMethod(typeof(UT_AudioClipHandler.AudioSet),"GetClip",new[]{typeof(int)});
    bool ok=(AudioClip)get.Invoke(probe,new object[]{0})==sample && (AudioClip)get.Invoke(probe,new object[]{1})==other;
    Logger.LogInfo("AudioSet test (replace announcement, preserve unrelated audio): "+ok);
   } finally {Destroy(test);Destroy(other);}
   Logger.LogInfo("Industrial voice bank ready: "+paths.Count+" clip names. Test decoded "+sample.samples+" samples at "+sample.frequency+" Hz.");
  }catch{patches.UnpatchSelf();throw;}
 }
 static void Before(ref AudioClip __0){Substitute(ref __0);}
 static void BeforeSet(ref AudioClip __1){Substitute(ref __1);}
 static void AfterGet(ref AudioClip __result){Substitute(ref __result);}
 static void Substitute(ref AudioClip clip){
  if(!mod || !clip)return;
  string k=clip.name;
  if(!mod.paths.ContainsKey(k)||mod.errors.Contains(k))return;
  try{
   var replacement=mod.Load(k);
   if(replacement!=clip){
    clip=replacement;
    mod.Logger.LogDebug("SAPS RU: "+k);
   }
  }catch(Exception e){mod.errors.Add(k);mod.Logger.LogWarning("Original retained for "+k+" : "+e.Message);}
 }
 AudioClip Load(string k){
  AudioClip hit;
  if(cache.TryGetValue(k,out hit)&&hit)return hit;
  byte[] data=File.ReadAllBytes(paths[k]);
  if(data.Length<46 || BitConverter.ToUInt32(data,0)!=0x46464952 || BitConverter.ToUInt32(data,8)!=0x45564157 ||
   BitConverter.ToUInt16(data,20)!=1 || BitConverter.ToUInt16(data,22)!=1 || BitConverter.ToInt32(data,24)!=22050 ||
   BitConverter.ToUInt16(data,34)!=16 || BitConverter.ToUInt32(data,36)!=0x61746164 || BitConverter.ToInt32(data,40)!=data.Length-44)
    throw new InvalidDataException("Expected 22050 Hz mono PCM16");
  float[] samples=new float[(data.Length-44)/2];
  for(int i=0,j=44;i<samples.Length;i++,j+=2)samples[i]=(short)(data[j]|(data[j+1]<<8))/32768f;
  var clip=AudioClip.Create(k,samples.Length,1,22050,false);
  if(!clip.SetData(samples,0)){Destroy(clip);throw new IOException("SetData failed");}
  if(!cache.ContainsKey(k))order.Enqueue(k);
  cache[k]=clip;
  while(order.Count>18){
   var old=order.Dequeue();
   var unused=cache[old];cache.Remove(old);
   if(unused)Destroy(unused,90f);
  }
  return clip;
 }
 void OnDestroy(){
  if(patches!=null)patches.UnpatchSelf();
  mod=null;
 }
}
