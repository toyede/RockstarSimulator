using System;
using GameJamKit;
using UnityEngine;
using UnityEngine.Audio;

namespace ContextStage
{
    /// <summary>Opt-in listening trial; never change gameplay RNG, latency, or the song itself.</summary>
    internal sealed class CardHarmonyTrial
    {
        [Serializable] sealed class Region { public float start=0f, end=0f; public int shift=0; }
        [Serializable] sealed class Chart { public string track="", sample=""; public Region[] segments=null; }
        const string Folder = "HarmonyLab/";
        const string Song = "osaka_rain", Sample = "guitarsolo_acoustic2";
        readonly ResourceRequest[] _loads = new ResourceRequest[7];
        readonly AudioClip[] _bank = new AudioClip[7];
#if !UNITY_WEBGL || UNITY_EDITOR
        readonly ResourceRequest[] _mixerLoads = new ResourceRequest[7];
        readonly AudioMixerGroup[] _routes = new AudioMixerGroup[7];
#endif
        ResourceRequest _chartRequest;
        Chart _chart;
        bool _requested, _read;
        public void Prepare()
        {
            if (_requested) return;
            _requested = true;
            _chartRequest = Resources.LoadAsync<TextAsset>(Folder+"OsakaTrial");
        }
        public void Poll()
        {
            if (!_requested || _read || !_chartRequest.isDone) return;
            _read = true;
            var asset = _chartRequest.asset as TextAsset;
            if (asset == null) return;
            var chart = JsonUtility.FromJson<Chart>(asset.text);
            if (chart == null || chart.track!=Song || chart.sample!=Sample || chart.segments==null) return;
            float end=0f;
            foreach(var region in chart.segments) {
                if(region==null || region.start<end || region.end<=region.start || Mathf.Abs(region.shift)>3) return;
                end=region.end;
            }
            _chart=chart;
            foreach(var r in chart.segments) {
                int s=r.shift, index=s+3;
                if(s==0 || _loads[index]!=null) continue;
                string id=(s>0?"p":"m")+Mathf.Abs(s);
                _loads[index]=Resources.LoadAsync<AudioClip>(Folder+"shift_"+id);
#if !UNITY_WEBGL || UNITY_EDITOR
                _mixerLoads[index]=Resources.LoadAsync<AudioMixer>(Folder+"Pitch_"+id);
#endif
            }
        }
        public SfxVoiceChoice Map(AudioClip original)
        {
            if (original==null || original.name!=Sample || _chart==null || !AudioManager.HasInstance ||
                !AudioManager.Instance.TryGetBgmPosition(Song,out float position)) return default;
            int lo=0, hi=_chart.segments.Length-1;
            while(lo<=hi) {
                int m=(lo+hi)>>1; var r=_chart.segments[m];
                if(position < r.start) hi=m-1;
                else if(position >= r.end) lo=m+1;
                else {
                    int index=r.shift+3;
                    if(r.shift==0) return default;
#if !UNITY_WEBGL || UNITY_EDITOR
                    if (_routes[index]==null && _mixerLoads[index]?.isDone==true &&
                        _mixerLoads[index].asset is AudioMixer mixer)
                    {
                        var groups=mixer.FindMatchingGroups("Master");
                        if(groups.Length>0)_routes[index]=groups[0];
                    }
                    // A static pitch per bus: a new card cannot detune an already ringing voice.
                    if(_routes[index]!=null) return new SfxVoiceChoice(original,_routes[index]);
#endif
                    if(_bank[index]==null && _loads[index]!=null && _loads[index].isDone) _bank[index]=_loads[index].asset as AudioClip;
                    var clip=_bank[index];
                    return clip!=null && clip.loadState==AudioDataLoadState.Loaded ? new SfxVoiceChoice(clip) : default;
                }
            }
            return default;
        }
    }
}
