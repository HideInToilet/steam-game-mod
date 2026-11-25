using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.Rendering;

namespace SoulsAgain {
 [DefaultExecutionOrder(10000)]
 public sealed class ParryPresentation:MonoBehaviour {
  sealed class PoseState {public Unit unit;public double until,started;public bool held,success;public byte attack,gesture;}
  readonly Dictionary<ulong,PoseState> poses=new Dictionary<ulong,PoseState>();
  readonly Dictionary<Transform,Quaternion> restored=new Dictionary<Transform,Quaternion>();
  readonly Dictionary<Transform,Vector3> restoredPositions=new Dictionary<Transform,Vector3>();
  readonly List<AudioSource> playing=new List<AudioSource>();
  AudioClip perfect,failed,catchSound;
  public AudioClip PreviewClip=>perfect;
  GameObject viewRoot,viewLeft,viewRight,chalk;
  ulong viewOwner;
  byte viewGesture;
  Animator viewAnimator;
  Vector3 leftPalm,rightPalm,nativeLeftPosition,nativeRightPosition;
  Quaternion leftBasis,rightBasis,nativeLeftRotation,nativeRightRotation;
  readonly Dictionary<ulong,NativeGuardPose> nativePoses=new Dictionary<ulong,NativeGuardPose>();
  Material chalkMaterial,sparkMaterial;
  public void Initialize(string dir){StartCoroutine(LoadAudio(dir));}
  IEnumerator LoadAudio(string dir){
   foreach(var name in new[]{"parry","failed","catch"}) {
    using(var request=UnityWebRequestMultimedia.GetAudioClip(new Uri(Path.Combine(dir,"Audio",name+".ogg")).AbsoluteUri,AudioType.OGGVORBIS)) {
     yield return request.SendWebRequest();
     if(request.result!=UnityWebRequest.Result.Success){Debug.LogWarning("[SoulsAgain] audio: "+request.error);continue;}
     var clip=DownloadHandlerAudioClip.GetContent(request);if(name=="parry")perfect=clip;else if(name=="failed")failed=clip;else catchSound=clip;
    }
   }
  }
  public void Pose(Unit u,bool held,bool success,byte attack,byte gesture=0,byte sharedVoice=0){
   if(u==null||!u.isActived)return;
   if(!poses.TryGetValue(u.UID,out var p))poses[u.UID]=p=new PoseState{unit=u};
   if(held&&p.success&&ParryRuntime.Now<p.until)return;
   if(held&&p.held&&!success&&p.gesture==gesture)return;
   var expression=u.GetComponent<StudentExpressionComponent>();
   if(expression!=null&&(expression.IsPlaying||expression.IsAwaitingExpression))
    expression.StopExpression();
   p.started=ParryRuntime.Now;p.until=p.started+(success?ParryRuntime.Instance.Settings.perfectRecoverySeconds:.25);p.held=held;p.success=success;p.attack=attack;p.gesture=gesture;
   if(success){
    var audio=ParryRuntime.Instance.SuccessAudio;
    var impact=attack==(byte)EStunType.Chalk?catchSound:perfect;
    if(u.isLocalPlayer){if(!audio.PlaySelected())Play(u,impact);}
    else{
     var voice=audio.SharedClip(sharedVoice);
     if(voice!=null)PlayNearby(u,voice,audio.Settings.volume);
     else if(sharedVoice!=SuccessAudio.SilentId)Play(u,impact);
    }
    Burst(u);
   }
  }
  public void Failure(Unit u){if(u==null)return;Release(u.UID);Play(u,failed);}
  void PlayNearby(Unit student,AudioClip clip,float volume){
   var anchor=student.transform.Find("SoulsAgain voice");
   if(anchor==null){
    var go=new GameObject("SoulsAgain voice");anchor=go.transform;anchor.SetParent(student.transform,false);anchor.localPosition=Vector3.up;
    var added=go.AddComponent<AudioSource>();added.playOnAwake=false;added.spatialBlend=1;added.rolloffMode=AudioRolloffMode.Linear;added.minDistance=2;added.maxDistance=18;added.dopplerLevel=0;
   }
   var source=anchor.GetComponent<AudioSource>();source.Stop();source.clip=clip;source.volume=volume;source.Play();Track(source);
  }
  void Play(Unit u,AudioClip clip){
   if(clip==null)return;
   var go=new GameObject("Parry impact");go.transform.position=u.Position+Vector3.up;
   var source=go.AddComponent<AudioSource>();source.clip=clip;source.volume=u.isLocalPlayer?(clip==failed?.65f:ParryRuntime.Instance.SuccessAudio.Settings.volume):.8f;source.spatialBlend=u.isLocalPlayer?0:1;source.minDistance=2;source.maxDistance=18;source.rolloffMode=AudioRolloffMode.Linear;source.Play();Track(source);Destroy(go,clip.length+.1f);
  }
  public void Release(ulong id){if(poses.TryGetValue(id,out var p)){p.held=false;if(!p.success)p.until=ParryRuntime.Now+ParryRuntime.Instance.Settings.releaseRecoverySeconds;}}
  void Update(){Restore();}
  void Restore(){foreach(var pair in restored)if(pair.Key!=null)pair.Key.localRotation=pair.Value;restored.Clear();foreach(var pair in restoredPositions)if(pair.Key!=null)pair.Key.localPosition=pair.Value;restoredPositions.Clear();}
  void LateUpdate(){
   bool localVisible=false;
   foreach(var id in poses.Keys.ToArray()) {
    var p=poses[id];var u=p.unit;
    if(u==null||!u.isActived||u.IsDead||u.IsStun){poses.Remove(id);continue;}
    if(!p.held&&ParryRuntime.Now>=p.until){if(ParryRuntime.Instance.IsHolding(id)){p.held=true;p.success=false;p.started=ParryRuntime.Now-.1;}else{poses.Remove(id);continue;}}
    float enter=Mathf.SmoothStep(0,1,(float)(ParryRuntime.Now-p.started)/.09f);
    float exit=p.held?1:Mathf.Clamp01((float)(p.until-ParryRuntime.Now)/.14f);
    if(u.isLocalPlayer){localVisible=true;ViewPose(u,p,enter*exit);}else BodyPose(u,p,enter*exit);
   }
   if(!localVisible&&viewRoot!=null)viewRoot.SetActive(false);
  }
  static Transform Bone(Unit u,HumanBodyBones humanoid,string side,string part){
   var animator=u.GetComponent<AnimationComponent>()?.animator;
   if(animator==null)return null;
   if(animator.isHuman)return animator.GetBoneTransform(humanoid);
   var all=animator.GetComponentsInChildren<Transform>(true);
   return all.FirstOrDefault(t=> {var n=t.name.ToLowerInvariant();return (n.Contains(side)||n.Contains(side=="left"?"_l":"_r")||n.EndsWith(side=="left"?".l":".r"))&&n.Contains(part)&&!n.Contains("ik")&&!n.Contains("end");});
  }
  static Transform Hand(Unit u,bool left){var hand=Bone(u,left?HumanBodyBones.LeftHand:HumanBodyBones.RightHand,left?"left":"right","shouzhang2")??Bone(u,left?HumanBodyBones.LeftHand:HumanBodyBones.RightHand,left?"left":"right","hand");if(hand!=null)return hand;var fore=Forearm(u,left);return fore?.GetComponentsInChildren<Transform>(true).FirstOrDefault(t=>t!=fore&&t.name.EndsWith("_end"));}
  static Transform Forearm(Unit u,bool left)=>Bone(u,left?HumanBodyBones.LeftLowerArm:HumanBodyBones.RightLowerArm,left?"left":"right","forearm");
  static Transform Upper(Unit u,bool left)=>Bone(u,left?HumanBodyBones.LeftUpperArm:HumanBodyBones.RightUpperArm,left?"left":"right","upper_arm")??Forearm(u,left)?.parent;
  void Aim(Transform bone,Transform end,Vector3 target,float strength){if(bone==null||end==null)return;restored[bone]=bone.localRotation;bone.rotation=Quaternion.Slerp(bone.rotation,Quaternion.FromToRotation(end.position-bone.position,target-bone.position)*bone.rotation,strength);}
  NativeGuardPose NativePose(Unit u,byte gesture){
   if(!nativePoses.TryGetValue(u.UID,out var pose)||pose.Animator!=u.GetComponent<AnimationComponent>()?.animator||pose.Gesture!=gesture){GestureMenu.ResolveExpressions();nativePoses[u.UID]=pose=new NativeGuardPose(u,gesture);}
   return pose;
  }
  void BodyPose(Unit u,PoseState p,float strength){
   if(p.gesture>0&&!p.success){var pose=NativePose(u,p.gesture);if(pose.Ready){pose.Apply(strength,restored,restoredPositions);return;}}
   var head=u.GetPartRoot(EUnitPartType.HeadPosition);if(head==null)return;
   foreach(bool left in new[]{true,false}){
    var upper=Upper(u,left);var fore=Forearm(u,left);var hand=Hand(u,left);
    if(upper==null||fore==null||hand==null)continue;
    var relativeHand=fore.InverseTransformPoint(hand.position);var relativeRotation=Quaternion.Inverse(fore.rotation)*hand.rotation;
    if(!hand.IsChildOf(fore)){restoredPositions[hand]=hand.localPosition;restored[hand]=hand.localRotation;}
    var f=u.transform.forward;var r=u.transform.right;
    var target=head.position+f*.35f+r*(left?-.16f:.16f)-Vector3.up*.15f;
    Aim(upper,fore,head.position+r*(left?-.3f:.3f)-Vector3.up*.28f+f*.1f,strength);
    if(!hand.IsChildOf(fore)){hand.position=fore.TransformPoint(relativeHand);hand.rotation=fore.rotation*relativeRotation;}
    Aim(fore,hand,target,strength);
    if(!hand.IsChildOf(fore)){hand.position=fore.TransformPoint(relativeHand);hand.rotation=fore.rotation*relativeRotation;}
   }
  }
  static Material Surface(Color color){var shader=Shader.Find("Universal Render Pipeline/Unlit")??Shader.Find("Unlit/Color")??Shader.Find("Sprites/Default");var m=new Material(shader);m.color=color;if(m.HasProperty("_BaseColor"))m.SetColor("_BaseColor",color);return m;}
  void ViewPose(Unit u,PoseState p,float weight){
   var camera=MonoSingletonT<SceneManager>.Instance.MainCamera;if(camera==null)return;
   byte gesture=p.success?(byte)0:p.gesture;
   var animator=u.GetComponent<AnimationComponent>()?.animator;
   if(viewRoot==null||viewOwner!=u.UID||viewGesture!=gesture||viewAnimator!=animator){
    DestroyView();viewOwner=u.UID;viewGesture=gesture;viewAnimator=animator;
    viewRoot=new GameObject("Parry first person arms");viewRoot.transform.SetParent(camera.transform,false);
    var rotations=new Dictionary<Transform,Quaternion>();var positions=new Dictionary<Transform,Vector3>();
    try{
     if(gesture>0)NativePose(u,gesture).Apply(1,rotations,positions);
     viewLeft=ExtractArm(u,true);viewRight=ExtractArm(u,false);
     var center=(leftPalm+rightPalm)*.5f;var inverse=Quaternion.Inverse(u.transform.rotation);
     nativeLeftPosition=inverse*(leftPalm-center)+new Vector3(0,-.13f,.48f);
     nativeRightPosition=inverse*(rightPalm-center)+new Vector3(0,-.13f,.48f);
     nativeLeftRotation=inverse*leftBasis;nativeRightRotation=inverse*rightBasis;
    }finally{foreach(var pair in rotations)pair.Key.localRotation=pair.Value;foreach(var pair in positions)pair.Key.localPosition=pair.Value;}
   }
   if(viewRoot.transform.parent!=camera.transform)viewRoot.transform.SetParent(camera.transform,false);
   viewRoot.SetActive(true);
   bool catching=p.success&&p.attack==(byte)EStunType.Chalk;
   bool bracing=p.success&&!catching;
   float recoil=p.success?Mathf.Sin(Mathf.Clamp01((float)(ParryRuntime.Now-p.started)/.22f)*Mathf.PI)*.04f:0;
   if(viewLeft!=null){viewLeft.transform.localPosition=new Vector3(bracing?-.12f:-.20f,-.30f+(weight*(bracing?.28f:.19f)),.46f-recoil);viewLeft.transform.localRotation=Quaternion.Euler((bracing?-58:-38)*weight,24,35);}
   if(viewRight!=null){viewRight.transform.localPosition=new Vector3(catching||bracing?.11f:.20f,-.30f+weight*(catching||bracing?.26f:.19f),.46f-recoil);viewRight.transform.localRotation=Quaternion.Euler(catching?-18:(bracing?-62:-38)*weight,-24,-35);}
   if(gesture>0){
    if(viewLeft!=null){viewLeft.transform.localPosition=nativeLeftPosition+Vector3.down*((1-weight)*.22f);viewLeft.transform.localRotation=nativeLeftRotation;}
    if(viewRight!=null){viewRight.transform.localPosition=nativeRightPosition+Vector3.down*((1-weight)*.22f);viewRight.transform.localRotation=nativeRightRotation;}
   }
   if(chalk==null){chalk=GameObject.CreatePrimitive(PrimitiveType.Cylinder);chalk.name="Caught chalk";Destroy(chalk.GetComponent<Collider>());chalk.transform.SetParent(viewRoot.transform,false);chalk.transform.localScale=new Vector3(.009f,.032f,.009f);if(chalkMaterial==null)chalkMaterial=Surface(new Color(.98f,.95f,.82f));chalk.GetComponent<Renderer>().sharedMaterial=chalkMaterial;}
   chalk.SetActive(catching&&ParryRuntime.Now-p.started<.10);if(viewRight!=null&&chalk.transform.parent!=viewRight.transform)chalk.transform.SetParent(viewRight.transform,false);chalk.transform.localPosition=new Vector3(0,.015f,.025f);chalk.transform.localRotation=Quaternion.Euler(8,0,65);
  }
  GameObject ExtractArm(Unit u,bool left){
   var fore=Forearm(u,left);var hand=Hand(u,left);if(fore==null||hand==null)return null;
   var obj=new GameObject(left?"Original left arm":"Original right arm");obj.transform.SetParent(viewRoot.transform,false);
   var orientation=Quaternion.LookRotation((hand.position-fore.position).normalized,left?fore.right:-fore.right);
   var inv=Quaternion.Inverse(orientation);
   Vector3 palm=Vector3.zero;bool foundPalm=false;
   foreach(var skin in u.model.GetComponentsInChildren<SkinnedMeshRenderer>(false)){
    var source=skin.sharedMesh;if(source==null||source.boneWeights.Length==0)continue;
    var weights=source.boneWeights;var bones=skin.bones;
    var accepted=new HashSet<int>();
    for(int i=0;i<bones.Length;i++)if(bones[i]!=null&&(bones[i]==fore||bones[i].IsChildOf(fore)||bones[i]==hand||bones[i].IsChildOf(hand)))accepted.Add(i);
    if(accepted.Count==0)continue;
    var baked=new Mesh();skin.BakeMesh(baked);var vertices=baked.vertices;
    bool[] include=weights.Select(w=>(accepted.Contains(w.boneIndex0)?w.weight0:0)+(accepted.Contains(w.boneIndex1)?w.weight1:0)+(accepted.Contains(w.boneIndex2)?w.weight2:0)+(accepted.Contains(w.boneIndex3)?w.weight3:0)>.45f).ToArray();
    // BakeMesh already includes the avatar's imported scale in its posed vertices.
    var mesh=new Mesh();var aligned=vertices.Select(v=>inv*(skin.transform.position+skin.transform.rotation*v-fore.position)).ToArray();
    mesh.vertices=aligned;mesh.uv=baked.uv;mesh.subMeshCount=source.subMeshCount;int count=0;
    for(int s=0;s<baked.subMeshCount;s++){var tris=baked.GetTriangles(s);var chosen=new List<int>();for(int i=0;i<tris.Length;i+=3)if(include[tris[i]]&&include[tris[i+1]]&&include[tris[i+2]]){chosen.Add(tris[i]);chosen.Add(tris[i+1]);chosen.Add(tris[i+2]);}mesh.SetTriangles(chosen,s);count+=chosen.Count;}
    Destroy(baked);if(count==0){Destroy(mesh);continue;}
    mesh.RecalculateNormals();mesh.RecalculateBounds();
    var used=mesh.triangles.Distinct().Select(i=>aligned[i]).ToArray();var bounds=new Bounds(used[0],Vector3.zero);foreach(var v in used)bounds.Encapsulate(v);mesh.bounds=bounds;
    if(skin.name.StartsWith("Hand",StringComparison.OrdinalIgnoreCase)){palm=bounds.center;foundPalm=true;}
    var part=new GameObject(skin.name);part.transform.SetParent(obj.transform,false);part.AddComponent<MeshFilter>().sharedMesh=mesh;var renderer=part.AddComponent<MeshRenderer>();renderer.sharedMaterials=skin.sharedMaterials;renderer.shadowCastingMode=ShadowCastingMode.Off;renderer.receiveShadows=false;
   }
   if(left){leftBasis=orientation;leftPalm=fore.position+orientation*palm;}else{rightBasis=orientation;rightPalm=fore.position+orientation*palm;}
   if(foundPalm)foreach(var mf in obj.GetComponentsInChildren<MeshFilter>()){var mesh=mf.sharedMesh;var v=mesh.vertices.Select(p=>p-palm).ToArray();for(int i=0;i<v.Length;i++)if(v[i].z<-.045f)v[i].z=-.045f+(v[i].z+.045f)*3;mesh.vertices=v;var indices=mesh.triangles;var b=new Bounds(v[indices[0]],Vector3.zero);foreach(var i in indices)b.Encapsulate(v[i]);mesh.bounds=b;mesh.RecalculateNormals();}
   return obj;
  }
  void Burst(Unit u){
   if(sparkMaterial==null)sparkMaterial=Surface(new Color(1f,.84f,.34f));
   Vector3 pos=u.Position+Vector3.up*1.2f+u.transform.forward*.35f;
   if(u.isLocalPlayer){var camera=MonoSingletonT<SceneManager>.Instance.MainCamera;if(camera!=null)pos=camera.transform.position+camera.transform.forward*.5f-camera.transform.up*.08f;}
   for(int i=0;i<7;i++){
    var go=new GameObject("Parry chalk spark");go.transform.position=pos;var line=go.AddComponent<LineRenderer>();line.sharedMaterial=sparkMaterial;line.positionCount=2;line.startWidth=.009f;line.endWidth=.001f;line.useWorldSpace=true;
    float angle=i*Mathf.PI*2/7;var direction=new Vector3(Mathf.Cos(angle),Mathf.Sin(angle),.15f);line.SetPosition(0,pos);line.SetPosition(1,pos+direction*.10f);StartCoroutine(FadeSpark(go,line,pos,direction));
   }
  }
  IEnumerator FadeSpark(GameObject go,LineRenderer line,Vector3 pos,Vector3 direction){float age=0;while(age<.18f&&go!=null){age+=Time.deltaTime;float t=age/.18f;line.SetPosition(0,pos+direction*t*.10f);line.SetPosition(1,pos+direction*(.10f+t*.10f));line.widthMultiplier=1-t;yield return null;}if(go!=null)Destroy(go);}
  void DestroyView(){if(viewRoot!=null){foreach(var mf in viewRoot.GetComponentsInChildren<MeshFilter>())if(mf.gameObject!=chalk)Destroy(mf.sharedMesh);Destroy(viewRoot);}viewRoot=viewLeft=viewRight=chalk=null;viewOwner=0;}
  void Track(AudioSource source){playing.RemoveAll(item=>item==null||!item.isPlaying||item==source);playing.Add(source);}
  public void Clear(){foreach(var source in playing)if(source!=null)source.Stop();playing.Clear();Restore();poses.Clear();nativePoses.Clear();DestroyView();}
  void OnDestroy(){Clear();foreach(var clip in new[]{perfect,failed,catchSound})if(clip!=null)Destroy(clip);if(sparkMaterial!=null)Destroy(sparkMaterial);if(chalkMaterial!=null)Destroy(chalkMaterial);}
 }
}
