using UnityEngine;

namespace S75Pack {
internal static class GammonArt {
    internal static Transform[] Round(Transform root){
        MeshLibrary.Place(root,"G_Body",Vector3.zero).localRotation=Quaternion.Euler(0,0,45f);
        var pods=new Transform[4];
        for(int i=0;i<pods.Length;i++){
            pods[i]=MeshLibrary.Place(root,"G_Pod",Vector3.zero);
            pods[i].localRotation=Quaternion.Euler(0,0,45f+i*90f);
        }
        return pods;
    }
    internal static void RadarModel(BatteryUnit b,Transform t,float ground){
        bool square=b.kind==Kind.SquarePair,search=b.kind==Kind.P35;
        var baseModel=MeshLibrary.Place(t,square?"SQ_Base":search?"P35_Base":"G_Trailer",Vector3.up*ground);
        string body=square?"SQ_Yaw":search?"P35_Yaw":"PRV_Yaw";
        b.yaw=MeshLibrary.Place(baseModel,body,Vector3.up*(square?.79f:1.26f));
        if(square){
            b.pitch=MeshLibrary.Node(b.yaw,"Scan elevation",Vector3.up*3.04f);
            b.artworkElevation=MeshLibrary.Place(b.yaw,"SQ_Head",new Vector3(0,5.49f,-.35f));
        }else if(!search){
            b.pitch=MeshLibrary.Node(b.yaw,"Scan elevation",new Vector3(0,3.55f,1.68f));
            b.artworkElevation=MeshLibrary.Place(b.yaw,"PRV_Head",new Vector3(0,5.24f,1.24f));
        }
    }
}
}
