using System;
using System.Collections.Generic;

namespace S75Pack {
// Canonical game IDs. Keep the case of each existing suffix in saved games.
internal static class CatalogKeys {
    internal const string Prefix="cwsp_";
    private const string Legacy="S75Pack_";

    internal const string Shilka=Prefix+"Shilka";
    internal const string Buk=Prefix+"Buk";
    internal const string BukRadar=Prefix+"BukRadar";
    internal const string BukRound=Prefix+"BukRound";
    internal const string Osa=Prefix+"Osa";
    internal const string OsaRound=Prefix+"OsaRound";
    internal const string Adats=Prefix+"Adats";
    internal const string CWAR=Prefix+"CWAR";
    internal const string ClamShell=Prefix+"ClamShell";
    internal const string Director=Prefix+"Director";
    internal const string FlapLid=Prefix+"FlapLid";
    internal const string Gammon=Prefix+"Gammon";
    internal const string HPIR=Prefix+"HPIR";
    internal const string Hawk=Prefix+"Hawk";
    internal const string Launcher=Prefix+"Launcher";
    internal const string MPQ53=Prefix+"MPQ53";
    internal const string Neva=Prefix+"Neva";
    internal const string P12=Prefix+"P12";
    internal const string P15=Prefix+"P15";
    internal const string P35=Prefix+"P35";
    internal const string PAC1=Prefix+"PAC1";
    internal const string PAC2=Prefix+"PAC2";
    internal const string PAR=Prefix+"PAR";
    internal const string PRV17=Prefix+"PRV17";
    internal const string S300P=Prefix+"S300P";
    internal const string SNR125=Prefix+"SNR125";
    internal const string SquarePair=Prefix+"SquarePair";
    internal const string Strela10=Prefix+"Strela10";
    internal const string TPS77=Prefix+"TPS77";
    internal const string TinShield=Prefix+"TinShield";

    internal const string AdatsRound=Prefix+"AdatsRound";
    internal const string FiveV55R=Prefix+"FiveV55R";
    internal const string GammonRound=Prefix+"GammonRound";
    internal const string HawkRound=Prefix+"HawkRound";
    internal const string NevaRound=Prefix+"NevaRound";
    internal const string PAC1Round=Prefix+"PAC1Round";
    internal const string PAC2Round=Prefix+"PAC2Round";
    internal const string Round=Prefix+"Round";
    internal const string StrelaRound=Prefix+"StrelaRound";

    private static readonly string[] All={
        Adats,CWAR,ClamShell,Director,FlapLid,Gammon,
        HPIR,Hawk,Launcher,MPQ53,Neva,P12,
        P15,P35,PAC1,PAC2,PAR,PRV17,
        S300P,SNR125,SquarePair,Strela10,TPS77,TinShield,
        AdatsRound,FiveV55R,GammonRound,HawkRound,NevaRound,PAC1Round,
        PAC2Round,Round,StrelaRound,Shilka,Osa,OsaRound,Buk,BukRadar,BukRound,
    };

    internal static string LegacySeed(string key){
        if(key==FiveV55R)return Legacy+"FiveV55K";
        return Legacy+key.Substring(Prefix.Length);
    }

    // Only the old keys get translated. All other dictionary comparisons,
    // including the case sensitivity of other mods' keys, use the game comparer.
    private sealed class LegacyComparer:IEqualityComparer<string> {
        internal readonly IEqualityComparer<string> Original;
        private readonly Dictionary<string,string> aliases;
        internal LegacyComparer(IEqualityComparer<string> original,Dictionary<string,string> names){
            Original=original;aliases=names;
        }
        private string Resolve(string key){
            string current;
            if(key!=null && aliases.TryGetValue(key,out current))return current;
            return key;
        }
        public bool Equals(string a,string b){return Original.Equals(Resolve(a),Resolve(b));}
        public int GetHashCode(string key){return Original.GetHashCode(Resolve(key));}
    }

    internal static Dictionary<string,T> Unwrap<T>(Dictionary<string,T> table){
        var previous=table==null?null:table.Comparer as LegacyComparer;
        return previous==null?table:new Dictionary<string,T>(table,previous.Original);
    }

    internal static Dictionary<string,T> WithLegacyNames<T>(Dictionary<string,T> table){
        if(table==null || table.Count==0 || table.Comparer is LegacyComparer)return table;
        var aliases=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
        var occupied=new HashSet<string>(table.Keys,StringComparer.OrdinalIgnoreCase);
        foreach(string key in All){
            if(!table.ContainsKey(key))continue;
            string old=Legacy+key.Substring(Prefix.Length);
            // Give an explicit entry from another plugin priority over an alias.
            if(!occupied.Contains(old))aliases.Add(old,key);
        }
        if(table.ContainsKey(FiveV55R)){
            foreach(string prefix in new[]{Prefix,Legacy}){
                string old=prefix+"FiveV55K";
                if(!occupied.Contains(old))aliases.Add(old,FiveV55R);
            }
        }
        if(aliases.Count==0)return table;
        return new Dictionary<string,T>(table,new LegacyComparer(table.Comparer,aliases));
    }
}
}
