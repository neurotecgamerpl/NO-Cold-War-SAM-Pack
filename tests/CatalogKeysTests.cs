using System;
using System.Collections.Generic;
using System.Linq;
using S75Pack;

static class CatalogKeysTests {
    private static int runs;
    static void Check(bool ok,string description){
        if(!ok)throw new Exception(description);
        ++runs;
    }

    static void Main(){
        // Freeze the actual spellings in old mission files, independently of the current code.
        var suffixes=("Launcher Director P12 P15 Gammon SquarePair P35 PRV17 S300P FlapLid ClamShell "+
            "TinShield Hawk HPIR PAR CWAR PAC1 PAC2 MPQ53 Neva SNR125 Strela10 TPS77 Adats "+
            "Round GammonRound FiveV55R HawkRound PAC1Round PAC2Round NevaRound StrelaRound AdatsRound Shilka Osa OsaRound Buk BukRadar BukRound").Split(' ');
        Check(CatalogKeys.WithLegacyNames<object>(null)==null,"before game initialization");
        var stock=new Dictionary<string,object>{{"base",new object()},{"Base",new object()}};
        Check(CatalogKeys.WithLegacyNames(stock)==stock,"no pack installed");
        var table=new Dictionary<string,object>(stock);
        foreach(var suffix in suffixes)table.Add("cwsp_"+suffix,new object());
        var lookup=CatalogKeys.WithLegacyNames(table);
        for(int pass=0;pass<3;++pass){
            Check(lookup.Count==table.Count && lookup.Values.Distinct().Count()==table.Count,"inventory count");
            Check(new HashSet<string>(lookup.Keys).SetEquals(table.Keys),"no legacy names when enumerating");
            Check(lookup["Base"]!=lookup["base"] && !lookup.ContainsKey("BASE"),"native key comparison");
            Check(!lookup.ContainsKey("S75Pack_Unknown") && !lookup.ContainsKey("s75pack_base"),"unregistered keys");
            foreach(string suffix in suffixes){
                string old="S75Pack_"+suffix,id="cwsp_"+suffix;
                object item;
                Check(lookup[old]==table[id] && lookup[id]==table[id],"direct lookup "+suffix);
                Check(lookup.TryGetValue("s75pack_"+suffix,out item) && item==table[id],"mission load "+suffix);
                Check(lookup[old.ToLowerInvariant()]==table[id],"lowercase import "+suffix);
                Check(CatalogKeys.LegacySeed(id)==(suffix=="FiveV55R"?"S75Pack_FiveV55K":old),"network identity "+suffix);
            }
            Check(lookup["cwsp_FiveV55K"]==table[CatalogKeys.FiveV55R] && lookup["S75Pack_FiveV55K"]==table[CatalogKeys.FiveV55R],"legacy missile save migration");
            Check(CatalogKeys.WithLegacyNames(lookup)==lookup,"no nested comparers");
            var plain=CatalogKeys.Unwrap(lookup);
            Check(plain.Comparer==table.Comparer && !plain.ContainsKey("S75Pack_Adats"),"clean reload");
            lookup=CatalogKeys.WithLegacyNames(plain);
        }
        var reserved=new Dictionary<string,object>(StringComparer.OrdinalIgnoreCase){
            {"cwsp_Adats",new object()},{"S75Pack_Adats",new object()},{"cwsp_TPS77",new object()},
            {"cwsp_External",new object()},{"Base",new object()}
        };
        var both=CatalogKeys.WithLegacyNames(reserved);
        Check(both["S75Pack_Adats"]!=both["cwsp_Adats"],"explicit entry wins");
        Check(both["s75pack_tps77"]==reserved["cwsp_tps77"],"remaining alias enabled");
        Check(both["Base"]==both["BASE"] && !both.ContainsKey("s75pack_External"),"other mods unchanged");
        Check(!both.ContainsKey("S75Pack_Hawk"),"partial registration");
        Console.WriteLine("Passed "+runs+" catalogue checks across 39 identifiers and three loading cycles.");
    }
}
