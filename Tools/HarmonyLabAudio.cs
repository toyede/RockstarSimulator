// Pipeline-only authoring. Original audio/import settings and the game mixer are never modified.
using System;
using System.IO;
using UnityEditor;
using UnityEngine;

public static class HarmonyLabAudio
{
    const string SessionKey="RaccoonRoll.HarmonyLab.Scratch";
    static AudioClip Asset(string path) => AssetDatabase.LoadAssetAtPath<AudioClip>(path);
    public static string Export()
    {
        string dir=Path.Combine(Path.GetTempPath(),"raccoon-harmony-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        SessionState.SetString(SessionKey,dir);
        ExportMono(Asset("Assets/Audio/BGM/Osaka Rain - ALBIS.mp3"),Path.Combine(dir,"track.wav"),4);
        ExportMono(Asset("Assets/Audio/OneShot/guitarsolo_acoustic2.wav"),Path.Combine(dir,"solo.wav"),1);
        return dir;
    }
    static void ExportMono(AudioClip clip,string path,int step)
    {
        if(!clip) throw new FileNotFoundException(path);
        clip.LoadAudioData();
        if (clip.loadState!=AudioDataLoadState.Loaded) throw new IOException("PCM unavailable: "+clip.name);
        int n=clip.samples, channels=clip.channels, outRate=clip.frequency/step, count=n/step;
        using(var b=new BinaryWriter(File.Create(path))){
            void Id(string s)=>b.Write(System.Text.Encoding.ASCII.GetBytes(s));
            Id("RIFF");b.Write(36+count*2);Id("WAVE");Id("fmt ");b.Write(16);b.Write((short)1);
            b.Write((short)1);b.Write(outRate);b.Write(outRate*2);b.Write((short)2);b.Write((short)16);Id("data");b.Write(count*2);
            for(int off=0;off<count*step;){
                int len=Math.Min(16384,count*step-off);var data=new float[len*channels];
                if(!clip.GetData(data,off))throw new IOException("Clip data could not be read: "+clip.name);
                for(int frame=0;frame<len;frame+=step){
                    float sum=0; for(int k=0;k<step*channels;k++)sum+=data[frame*channels+k];
                    b.Write((short)Mathf.RoundToInt(Mathf.Clamp(sum/(step*channels),-1,1)*32767));
                }
                off+=len;
            }
        }
    }
    public static string Import()
    {
        string dir=SessionState.GetString(SessionKey,"");
        if(!File.Exists(Path.Combine(dir,"chart.json")))throw new FileNotFoundException("Run prepare_harmony.py on the exported PCM first.");
        const string root="Assets/Resources/HarmonyLab/";
        if(!AssetDatabase.IsValidFolder("Assets/Resources/HarmonyLab"))AssetDatabase.CreateFolder("Assets/Resources","HarmonyLab");
        string[] waves=Directory.GetFiles(dir,"shift_*.wav");
        if(waves.Length<1 || waves.Length>6)throw new InvalidDataException("Bad variant count.");
        foreach(string file in waves){
            string relative=root+Path.GetFileName(file);
            File.Copy(file,relative,true);AssetDatabase.ImportAsset(relative,ImportAssetOptions.ForceSynchronousImport);
            var imp=(AudioImporter)AssetImporter.GetAtPath(relative);
            var settings=imp.defaultSampleSettings;
            settings.loadType=AudioClipLoadType.DecompressOnLoad; settings.compressionFormat=AudioCompressionFormat.Vorbis;
            settings.quality=.88f;settings.preloadAudioData=true;imp.defaultSampleSettings=settings;imp.SaveAndReimport();
        }
        File.Copy(Path.Combine(dir,"chart.json"),root+"OsakaTrial.json",true);
        AssetDatabase.ImportAsset(root+"OsakaTrial.json",ImportAssetOptions.ForceSynchronousImport);
        const string review="Docs/FirstShowQA/Harmony";Directory.CreateDirectory(review);
        foreach(string f in new[]{"Original.wav","Matched.wav","analysis.txt"})File.Copy(Path.Combine(dir,f),Path.Combine(review,f),true);
        return waves.Length+" imported variants and an equal-length A/B pair";
    }
}
