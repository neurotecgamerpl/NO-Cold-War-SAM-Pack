using System;
using System.IO;
using HarmonyLib;
using UnityEngine;

namespace S75Pack {
internal sealed class GyroSound {
    private static readonly System.Reflection.FieldInfo elapsed=AccessTools.Field(typeof(Turret),"timeOnTarget");
    private static AudioClip clip;
    private readonly AudioSource source;
    private readonly SpinCue cue=new SpinCue();
    private readonly float interval,delay;
    private bool paused;
    private readonly float duration=40176f/44100f;
    private const float Level=.45f;

    // Fixed-format, mono 16-bit PCM asset made from the supplied recording.
    private static AudioClip Load(){
        using(var stream=typeof(GyroSound).Assembly.GetManifestResourceStream("S75.StrelaGyro"))
        using(var reader=new BinaryReader(stream)){
            if(reader.ReadUInt32()!=0x46464952 || reader.ReadUInt32()+8!=stream.Length ||
               reader.ReadUInt32()!=0x45564157 || reader.ReadUInt32()!=0x20746d66 || reader.ReadInt32()!=16 ||
               reader.ReadInt16()!=1 || reader.ReadInt16()!=1)throw new IOException("Invalid mono PCM header");
            int rate=reader.ReadInt32();
            if(rate!=44100 || reader.ReadInt32()!=rate*2 || reader.ReadInt16()!=2 || reader.ReadInt16()!=16 ||
               reader.ReadUInt32()!=0x61746164)throw new IOException("Unexpected PCM layout");
            int size=reader.ReadInt32();
            if(size!=stream.Length-44 || size<=0 || size%2!=0)throw new IOException("Invalid PCM size");
            var values=new float[size/2];
            for(int i=0;i<values.Length;i++)values[i]=reader.ReadInt16()/32768f;
            var result=AudioClip.Create("Strela spin-up",values.Length,1,rate,false);
            if(!result || !result.SetData(values,0))throw new IOException("Could not load spin-up sound");
            return result;
        }
    }
    internal GyroSound(BatteryUnit art){
        interval=art.launcher.info.fireInterval;
        delay=Member.Get<float>(art.turret,"lockTime");
        if(GameManager.IsHeadless || !art.pitch)return;
        try{
            if(!clip)clip=Load();
            duration=clip.length;
            var stock=Member.Get<AudioSource>(art.launcher,"launchSound");
            source=art.pitch.gameObject.AddComponent<AudioSource>();
            source.playOnAwake=false;source.loop=false;source.spatialBlend=1f;
            source.minDistance=12f;source.maxDistance=285f;source.dopplerLevel=0f;
            source.rolloffMode=AudioRolloffMode.Logarithmic;
            source.volume=Level;source.priority=48;
            if(stock)source.outputAudioMixerGroup=stock.outputAudioMixerGroup;
            source.clip=clip;
        }catch(Exception e){
            source=null;
            Plugin.Log.LogWarning("Strela audio disabled, retaining the spin timer: "+e.Message);
        }
    }
    internal void Stop(){
        if(source)source.Stop();
        paused=false;cue.Reset();
    }
    internal bool Tick(BatteryUnit art,int ready,int count,Unit requested=null){
        if(!art.turret || !art.launcher)return false;
        if(Time.timeScale<=0){
            if(source && source.isPlaying){source.Pause();paused=true;}
            return false;
        }
        if(source && paused){source.UnPause();paused=false;}
        var turret=art.turret;
        var target=requested?requested:turret.GetTarget();
        bool active=ready>0 && target && !target.disabled && turret.isActiveAndEnabled &&
            (requested || turret.IsOnTarget()) && MobileRackView.Inside((target.transform.position-art.unit.transform.position).sqrMagnitude);
        float countdown=active && delay>duration && elapsed!=null?Mathf.Max(0,delay-(float)elapsed.GetValue(turret)):0;
        int id=active?target.GetInstanceID():0;
        bool playing=source && source.isPlaying;
        if(cue.Update(id,count,Time.time,interval,countdown,duration,playing,requested)){
            if(source)source.Play();
            return false;
        }
        return active && cue.Complete(id,Time.time,duration,playing);
    }
}
}
