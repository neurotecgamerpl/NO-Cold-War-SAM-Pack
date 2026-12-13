using System.Collections.Generic;
using UnityEngine;

namespace S75Pack {
// Both animation phases were cloned from the same donor. The native player
// calls Play on every entry each time the phase changes. Keep impact audio,
// flightSound, and the separate spin-up cue out of this list.
internal static class StrelaAudio {
    internal static AudioSource[] Sources(AudioSource[] donor,AudioSource launch,bool continuation,AudioSource flight=null){
        var selected=new List<AudioSource>();
        var clips=new HashSet<AudioClip>();
        bool nativeShot=launch && launch.clip && launch.enabled && !launch.mute && launch.volume>0f;
        bool hasLaunch=nativeShot;
        if(donor!=null)foreach(var source in donor){
            if(!source || !source.clip || source==launch || source==flight)continue;
            if(nativeShot && source.clip==launch.clip)continue;
            if(!source.loop){
                if(continuation || hasLaunch || !source.enabled || source.mute || source.volume<=0f)continue;
                hasLaunch=true;
            }
            if(clips.Add(source.clip))selected.Add(source);
        }
        return selected.ToArray();
    }
}
}
