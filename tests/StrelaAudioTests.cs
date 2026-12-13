using System;
using UnityEngine;
using S75Pack;

namespace UnityEngine {
    internal class AudioClip {
        public static implicit operator bool(AudioClip o){return o!=null;}
    }
    internal class AudioSource {
        public bool loop,enabled=true,mute;
        public float volume=1;
        public AudioClip clip;
        public static implicit operator bool(AudioSource o){return o!=null;}
    }
}
internal static class StrelaAudioTests {
    static void Check(bool ok){if(!ok)throw new Exception("Audio selection regression");}
    static void Main(){
        var bang=new AudioClip();
        var launch=new AudioSource{clip=bang};
        var clone=new AudioSource{clip=bang};
        var extra=new AudioSource{clip=new AudioClip()};
        var flight=new AudioSource{clip=new AudioClip(),loop=true};
        var loopCopy=new AudioSource{clip=flight.clip,loop=true};
        var donor=new[]{null,new AudioSource(),clone,flight,extra,loopCopy};
        foreach(var part in new[]{false,true}){
            var chosen=StrelaAudio.Sources(donor,launch,part);
            Check(chosen.Length==1 && chosen[0]==flight);
            Check(StrelaAudio.Sources(null,launch,part).Length==0);
            Check(StrelaAudio.Sources(new[]{clone,flight},launch,part,flight).Length==0);
        }
        foreach(var alternative in new AudioSource[]{null,new AudioSource(),new AudioSource{clip=bang,mute=true},
                    new AudioSource{clip=bang,enabled=false},new AudioSource{clip=bang,volume=0}}){
            for(int shot=0;shot<2;shot++){
                var a=StrelaAudio.Sources(donor,alternative,false);
                var b=StrelaAudio.Sources(donor,alternative,true);
                Check(a.Length==2 && a[0]==clone && a[1]==flight);
                Check(b.Length==1 && b[0]==flight);
            }
        }
        Check(donor.Length==6 && donor[2]==clone && donor[5]==loopCopy && launch.clip==bang);
        Check(StrelaAudio.Sources(new[]{launch,extra},launch,false).Length==0);
        Console.WriteLine("Strela audio selection tests passed.");
    }
}
