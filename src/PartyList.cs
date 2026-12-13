using System;
using System.Collections.Generic;

namespace S75Pack {
// Rebuild small disjoint parties in stable join order. Reuse buckets so
// a stationary scene does not create a new set of lists on every update.
internal sealed class PartyList<T> {
    internal const int Maximum=5;
    internal const float Distance=2000f;
    private readonly List<List<T>> groups=new List<List<T>>();
    private readonly Dictionary<T,List<T>> byMember=new Dictionary<T,List<T>>();
    internal void Clear(){
        foreach(var g in groups)g.Clear();
        byMember.Clear();
    }
    internal void Refresh(List<T> members,Predicate<T> active,Func<T,T,bool> neighbours){
        Clear();
        foreach(var m in members){
            if(!active(m) || byMember.ContainsKey(m))continue;
            int i=0;
            for(;i<groups.Count;i++){
                var group=groups[i];
                if(group.Count>=Maximum)continue;
                bool fits=true;
                foreach(var other in group)if(!neighbours(m,other)){fits=false;break;}
                if(fits)break;
            }
            if(i==groups.Count)groups.Add(new List<T>(Maximum));
            groups[i].Add(m);byMember.Add(m,groups[i]);
        }
    }
    internal List<T> Members(T member){
        List<T> result;
        return byMember.TryGetValue(member,out result)?result:null;
    }
}
}
