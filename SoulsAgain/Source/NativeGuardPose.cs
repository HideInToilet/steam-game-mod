using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace SoulsAgain {
 // Sample only transforms, so native animation events and expression gameplay never run.
 sealed class NativeGuardPose {
  public Animator Animator;
  public byte Gesture;
  sealed class BonePose {public Transform target;public Vector3 position;public Quaternion rotation;public bool palm;}
  readonly List<BonePose> bones=new List<BonePose>();
  Transform chest;
  public bool Ready=>bones.Count>0;
  public NativeGuardPose(Unit u,byte gesture){
   Animator=u.GetComponent<AnimationComponent>()?.animator;Gesture=gesture;
   var expression=GestureMenu.Expression(gesture);
   if(Animator==null||expression==null)return;
   string clipName=gesture==1?"Pose1":gesture==2?"DoubleHand03":"DoubleHand02";
   var clip=Animator.runtimeAnimatorController?.animationClips.FirstOrDefault(c=>c.name.EndsWith(clipName));
   if(clip==null){Debug.LogWarning("[SoulsAgain] native gesture clip missing: "+expression.AnimParam);return;}
   var root=new GameObject("Parry pose sample"){hideFlags=HideFlags.HideAndDontSave};
   var copies=new Dictionary<Transform,Transform>();
   void Copy(Transform src,Transform dst){
    copies[src]=dst;dst.localPosition=src.localPosition;dst.localRotation=src.localRotation;dst.localScale=src.localScale;
    foreach(Transform child in src){if(child.GetComponent<ObjectModel>()!=null)continue;var go=new GameObject(child.name){hideFlags=HideFlags.HideAndDontSave};go.transform.SetParent(dst,false);Copy(child,go.transform);}
   }
   try{
    Copy(Animator.transform,root.transform);
    var sampler=root.AddComponent<Animator>();sampler.avatar=Animator.avatar;sampler.runtimeAnimatorController=Animator.runtimeAnimatorController;
    sampler.cullingMode=AnimatorCullingMode.AlwaysAnimate;sampler.applyRootMotion=false;sampler.fireEvents=false;sampler.Rebind();sampler.Update(0);
    string layer=expression.Type==3?"ExpressionLayer":"ExpressionHandLayer";
    for(int i=1;i<sampler.layerCount;i++)sampler.SetLayerWeight(i,sampler.GetLayerName(i)==layer?1:0);
    sampler.SetTrigger(expression.AnimParam);
    for(int i=0;i<15;i++)sampler.Update(.1f);
    chest=copies.Keys.FirstOrDefault(t=>t.name=="spine2");if(chest==null)return;
    var sampledChest=copies[chest];
    void Branch(Transform target,bool palm){
     if(target==null||!copies.TryGetValue(target,out var sample))return;
     bones.Add(new BonePose{target=target,palm=palm,position=palm?sampledChest.InverseTransformPoint(sample.position):sample.localPosition,rotation=palm?Quaternion.Inverse(sampledChest.rotation)*sample.rotation:sample.localRotation});
     foreach(Transform child in target)Branch(child,false);
    }
    foreach(var side in new[]{".L",".R"}){Branch(copies.Keys.FirstOrDefault(t=>t.name=="shoulder"+side),false);Branch(copies.Keys.FirstOrDefault(t=>t.name=="shouzhang2"+side),true);}
   }finally{Object.Destroy(root);}
  }
  public void Apply(float weight,Dictionary<Transform,Quaternion> rotations,Dictionary<Transform,Vector3> positions){
   if(chest==null)return;
   foreach(var p in bones){
    if(p.target==null)continue;
    if(!rotations.ContainsKey(p.target))rotations[p.target]=p.target.localRotation;
    if(!positions.ContainsKey(p.target))positions[p.target]=p.target.localPosition;
    if(p.palm)p.target.SetPositionAndRotation(Vector3.Lerp(p.target.position,chest.TransformPoint(p.position),weight),Quaternion.Slerp(p.target.rotation,chest.rotation*p.rotation,weight));
    else{p.target.localPosition=Vector3.Lerp(p.target.localPosition,p.position,weight);p.target.localRotation=Quaternion.Slerp(p.target.localRotation,p.rotation,weight);}
   }
  }
 }
}
