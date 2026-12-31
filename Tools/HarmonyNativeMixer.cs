// Pipeline authoring only. Unity 6000.3 exposes mixer creation in its editor assemblies.
using System;
using System.Linq;
using System.Reflection;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Audio;

public static class HarmonyNativeMixer
{
    [Serializable] sealed class Segment { public float start=0, end=0; public int shift=0; }
    [Serializable] sealed class Chart { public int sourceMidi=0; public float estimatedMidi=0; public Segment[] segments=null; }
    const string Root="Assets/Resources/HarmonyLab/", BusPath="Assets/Audio/GameAudioMixer.mixer";
    const BindingFlags Member=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
    static Type EditorType(string name)=>AppDomain.CurrentDomain.GetAssemblies().Select(a=>a.GetType("UnityEditor.Audio."+name)).First(t=>t!=null);
    static object Get(object o,string name)=>o.GetType().GetProperty(name,Member).GetValue(o);
    static object Call(object o,string name,params object[] args)=>o.GetType().GetMethod(name,Member).Invoke(o,args);
    static string Id(int s)=>(s<0?"m":"p")+Math.Abs(s);
    public static string Ensure()=>Run(true);
    public static string Verify()=>Run(false);
    static string Run(bool create)
    {
        // Pipeline compiles this authoring script into a temporary assembly which is not in
        // Unity's native field-serialization registry. Read its small chart with Json.NET.
        var chart=Newtonsoft.Json.JsonConvert.DeserializeObject<Chart>(AssetDatabase.LoadAssetAtPath<TextAsset>(Root+"OsakaTrial.json").text);
        if(!create){
            var runtime=typeof(ContextStage.CardSfxPlayer).Assembly.GetType("ContextStage.CardHarmonyTrial+Chart",true);
            var data=JsonUtility.FromJson(AssetDatabase.LoadAssetAtPath<TextAsset>(Root+"OsakaTrial.json").text,runtime);
            var regions=(Array)runtime.GetField("segments").GetValue(data);
            if(regions==null || regions.Length!=chart.segments.Length || (string)runtime.GetField("track").GetValue(data)!="osaka_rain")
                throw new Exception("Runtime chart did not deserialize");
        }
        var target=AssetDatabase.LoadAllAssetsAtPath(BusPath).OfType<AudioMixerGroup>().Single(x=>x.name=="CardSFX");
        var src=AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/Audio/OneShot/guitarsolo_acoustic2.wav");
        float last=0;
        foreach (var r in chart.segments){
            if(r.start<last || r.end<=r.start || Math.Abs(r.shift)>3) throw new Exception("Invalid region");
            last=r.end;
        }
        var result=new List<string>();
        foreach(var s in chart.segments.Select(r=>r.shift).Where(n=>n!=0).Distinct()){
            string path=Root+"Pitch_"+Id(s)+".mixer";
            var ctl=AssetDatabase.LoadAssetAtPath<AudioMixer>(path);
            if (!ctl && create) {
                if(!string.IsNullOrEmpty(AssetDatabase.AssetPathToGUID(path))) throw new Exception("Unexpected asset: "+path);
                ctl=(AudioMixer)EditorType("AudioMixerController").GetMethod("CreateMixerControllerAtPath",BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Static).Invoke(null,new object[]{path});
                if(!ctl) ctl=AssetDatabase.LoadAssetAtPath<AudioMixer>(path);
            }
            if(!ctl)throw new Exception("Missing dedicated mixer "+path);
            var group=(AudioMixerGroup)Get(ctl,"masterGroup");
            var snapshot=(UnityEngine.Object)Get(ctl,"TargetSnapshot");
            var effects=(Array)Get(group,"effects");
            var fx=effects.Cast<UnityEngine.Object>().FirstOrDefault(e=>(string)Get(e,"effectName")=="Pitch Shifter");
            var ratio=Mathf.Pow(2f,(chart.sourceMidi+s-chart.estimatedMidi)/12f);
            if(create){
                if(!fx){
                    fx=(UnityEngine.Object)Activator.CreateInstance(EditorType("AudioMixerEffectController"),Member,null,new object[]{"Pitch Shifter"},null);
                    fx.name="Pitch Shifter";fx.hideFlags|=HideFlags.HideInHierarchy;
                    Call(fx,"PreallocateGUIDs");
                    AssetDatabase.AddObjectToAsset(fx,ctl);
                    Call(group,"InsertEffect",fx,effects.Length);
                }
                // The inspector's SetValueForParameter may write to the live preview while
                // in Play mode. Author the dedicated asset's startup snapshot itself.
                Call(snapshot,"SetValue",Call(fx,"GetGUIDForParameter","Pitch"),ratio);
                ctl.outputAudioMixerGroup=target;
                foreach(var obj in new UnityEngine.Object[]{fx,snapshot,group,ctl})EditorUtility.SetDirty(obj);
                AssetDatabase.SaveAssetIfDirty(ctl);
            }
            if(!fx || ctl.outputAudioMixerGroup!=target)throw new Exception("Missing effect or incorrect routing: "+path);
            object[] pitchArgs={Call(fx,"GetGUIDForParameter","Pitch"),0f};
            bool hasValue=(bool)snapshot.GetType().GetMethod("GetValue",Member).Invoke(snapshot,pitchArgs);
            if(!hasValue || Math.Abs((float)pitchArgs[1]-ratio)>.0001f)throw new Exception("Unexpected snapshot pitch "+pitchArgs[1]+" in "+path);
            var clip=AssetDatabase.LoadAssetAtPath<AudioClip>(Root+"shift_"+Id(s)+".wav");
            if(!src || !clip || src.samples!=clip.samples || src.frequency!=clip.frequency)throw new Exception("Baked clip changed duration");
            result.Add($"{Id(s)}: native pitch {ratio:F4} -> {target.name}; Web {clip.samples} frames at {clip.frequency} Hz");
        }
        if(result.Count==0)throw new Exception("No shifted interval");
        return chart.segments.Length+" ordered regions. "+string.Join("; ",result);
    }
}
