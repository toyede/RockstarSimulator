"""Prepare the opt-in Osaka Rain / acoustic solo 2 listening trial from Unity-exported PCM.

Usage: python Tools/prepare_harmony.py TEMP_DIRECTORY   (requires numpy).
The chart is an estimate, not sheet music. Low-confidence or unanalysed passages keep the original.
"""
import json
import math
import sys
import wave
from pathlib import Path
import numpy as np


def read_wav(path):
    with wave.open(str(path), "rb") as f:
        assert f.getnchannels() == 1 and f.getsampwidth() == 2
        return np.frombuffer(f.readframes(f.getnframes()), dtype="<i2").astype(float)/32768, f.getframerate()


def write_wav(path, x, sr):
    with wave.open(str(path), "wb") as f:
        f.setparams((1, 2, sr, 0, 'NONE', 'not compressed'))
        f.writeframes(np.rint(np.clip(x, -.9999, .9999)*32767).astype("<i2").tobytes())


def pitched_note(x, sr):
    size = 4096
    notes = []
    for off in range(int(.04*sr), min(len(x)-size, int(1.4*sr)), size//4):
        frame = x[off:off+size]
        if np.sqrt(np.mean(frame**2)) < .018: continue
        frame = frame-frame.mean()
        corr = np.fft.irfft(abs(np.fft.rfft(frame, 2*size))**2)[:size]
        lo, hi = int(sr/500), int(sr/90)
        lags=np.arange(lo,hi)
        peaks=lags[(corr[lags]>corr[lags-1]) & (corr[lags]>=corr[lags+1])]
        if not len(peaks): continue
        lag=int(peaks[corr[peaks] >= corr[peaks].max()*.9][0])
        if corr[lag]<.45*corr[0]: continue
        corr0,corr1,corr2=corr[lag-1:lag+2]
        precise=lag+(.5*(corr0-corr2)/(corr0-2*corr1+corr2))
        notes.append(69+12*np.log2(sr/precise/440))
    if not notes: raise ValueError("No stable pitched solo found")
    groups=np.rint(notes).astype(int)
    root=int(np.bincount(groups).argmax())
    return root, float(np.median(np.asarray(notes)[groups==root]))


def chord_chart(track, sr, source_note):
    n=4096; window=np.hanning(n); step=int(.55*sr)
    triads=[(k,minor,(k,(k+(3 if minor else 4))%12,(k+7)%12)) for k in range(12) for minor in (False,True)]
    blocks=[]
    for off in range(0,len(track)-n,step):
        chroma=np.zeros(12)
        for d in (0,step//3,2*step//3):
            frame=track[off+d:off+d+n]
            if len(frame)!=n: continue
            mag=abs(np.fft.rfft(frame*window))
            bins=np.arange(max(2,int(67*n/sr)),min(len(mag)-1,int(1650*n/sr)))
            peaks=bins[(mag[bins]>mag[bins-1])&(mag[bins]>=mag[bins+1])]
            if not len(peaks): continue
            peaks=peaks[np.argsort(mag[peaks])[-22:]]
            a,b,c=np.log(np.maximum(1e-8,[mag[peaks-1],mag[peaks],mag[peaks+1]]))
            freq=(peaks+.5*(a-c)/np.minimum(-1e-8,a-2*b+c))*sr/n
            mids=np.rint(69+12*np.log2(freq/440)).astype(int)
            np.add.at(chroma,mids%12,mag[peaks]**.75/(freq/180)**.20)
        chroma/=max(1e-6,chroma.sum())
        scores=np.array([chroma[list(tones)].sum() + .14*chroma[k] for k,m,tones in triads])
        order=np.argsort(scores); best=int(order[-1]); second=int(order[-2])
        blocks.append(best if scores[best]>.50 and scores[best]-scores[second]>.025 else -1)
    names="C C# D Eb E F F# G Ab A Bb B".split()
    segments=[]
    i=0
    while i<len(blocks):
        j=i+1
        while j<len(blocks) and blocks[j]==blocks[i]: j+=1
        if blocks[i]>=0 and j-i>=2:
            k,minor,tones=triads[blocks[i]]
            offsets=[s for s in range(-3,4) if (source_note+s)%12 in tones]
            if offsets:
                shift=min(offsets,key=lambda s:(abs(s),s))
                segments.append(dict(start=round(i*step/sr,3),end=round(j*step/sr,3),
                                     chord=names[k]+("m" if minor else ""),shift=int(shift)))
        i=j
    return segments


def shift_fixed(x,sr,semitones):
    # Phase-vocoder time stretch, then resample to the original sample count.
    # Each voice lives in its own baked clip: a later card cannot bend an earlier tail.
    ratio=2**(semitones/12); size=2048; hop=256; win=np.hanning(size)
    padded=np.pad(x,(size//2,size))
    frames=np.lib.stride_tricks.sliding_window_view(padded,size)[::hop]
    spec=np.fft.rfft(frames*win).T; phase=np.angle(spec[:,0]); expect=2*np.pi*hop*np.arange(spec.shape[0])/size
    times=np.arange(0,spec.shape[1]-1,1/ratio)
    out=np.zeros(len(times)*hop+size); norm=np.zeros_like(out)
    for j,t in enumerate(times):
        k=int(t); u=t-k; a=spec[:,k]; b=spec[:,k+1]
        amp=(1-u)*abs(a)+u*abs(b)
        off=j*hop; out[off:off+size]+=np.fft.irfft(amp*np.exp(1j*phase))*win
        norm[off:off+size]+=win*win
        delta=np.angle(b)-np.angle(a)-expect
        phase+=expect+delta-2*np.pi*np.rint(delta/(2*np.pi))
    out=out[size//2:]/np.maximum(norm[size//2:],1e-8)
    y=np.interp(np.arange(len(x))*ratio,np.arange(len(out)),out,right=0.)
    y*=np.sqrt(np.mean(x*x)/max(np.mean(y*y),1e-10))
    # Retain the pluck's initial transient and avoid a hard edge at the end.
    count=min(len(y),int(.012*sr)); t=np.linspace(0,1,count); y[:count]=(1-t)*x[:count]+t*y[:count]
    tail=min(len(y),int(.007*sr)); y[-tail:]*=np.linspace(1,0,tail)
    return y


def main(folder):
    solo,sr=read_wav(folder/"solo.wav"); track,tr=read_wav(folder/"track.wav")
    root,midi=pitched_note(solo,sr); segments=chord_chart(track,tr,root)
    used=sorted({s['shift'] for s in segments if s['shift']})
    if not used: raise ValueError("No confident chord changes; keep the original")
    variants={s:shift_fixed(solo,sr,s+root-midi) for s in used}
    for s,v in variants.items():
        write_wav(folder/("shift_"+("p" if s>0 else "m")+str(abs(s))+".wav"),v,sr)
    chart=dict(track="osaka_rain",sample="guitarsolo_acoustic2",sourceMidi=root,estimatedMidi=round(midi,3),segments=segments)
    (folder/"chart.json").write_text(json.dumps(chart,indent=2),encoding="utf8")
    # Same input timestamps, backing mix, source sample, gain and duration for A and B.
    duration=8.; candidates=np.arange(0,max(1,len(track)/tr-duration),1.)
    def shift_at(t):
        return next((s["shift"] for s in segments if s["start"]<=t<s["end"]),0)
    onsets=[.45,2.25,4.25,6.15]
    start=max(candidates,key=lambda t:(sum(shift_at(t+a)!=0 for a in onsets),len({shift_at(t+a) for a in onsets})))
    out_sr=22050; pos=np.arange(int(duration*out_sr))/out_sr
    backing=np.interp((pos+start)*tr,np.arange(len(track)),track)*.44
    original=backing.copy(); matched=backing.copy()
    for t in onsets:
        a=int(t*out_sr); clip=variants.get(shift_at(start+t),solo)
        n=min(len(original)-a,round(len(solo)*out_sr/sr))
        tt=np.arange(n)*sr/out_sr
        for dest,data in [(original,solo),(matched,clip)]:
            dest[a:a+n]+=.72*np.interp(tt,np.arange(len(data)),data)
    peak=max(1.,max(abs(original))/.92,max(abs(matched))/.92)
    write_wav(folder/"Original.wav",original/peak,out_sr);write_wav(folder/"Matched.wav",matched/peak,out_sr)
    summary=(f"One-song trial, inferred chord chart (not human approved).\nSource note MIDI {midi:.2f}; "
             f"solo: {len(solo)} frames at {sr} Hz. Every variant has exactly the same sample count.\n"
             f"Recognised {len(segments)} segments; {sum(s['end']-s['start'] for s in segments):.1f}s of {len(track)/tr:.1f}s. "
             f"Semitone variants: {used}. Uncertain regions use the original.\nA/B excerpt: {start:.1f}s to {start+duration:.1f}s. "
             f"Onsets {onsets}; shifts {[shift_at(start+t) for t in onsets]}.\n")
    (folder/"analysis.txt").write_text(summary,encoding="utf8"); print(summary)


if __name__=="__main__": main(Path(sys.argv[1]))
