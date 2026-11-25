using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using Mirror;
using UnityEngine;
using UnityEngine.Rendering;

namespace SoulsAgain {
 public struct ParryReturn:NetworkMessage {
  public uint id;public byte kind;public ulong student;public Vector3 origin,direction;public bool ended;
 }
 public sealed class ReturnProjectiles:MonoBehaviour {
  public const float StunSeconds=1f,Speed=22f,Range=32f;
  sealed class Flight {public ParryReturn shot;public GameObject visual;public Vector3 position;public float travelled;public int floor;public EClassroomState state;}
  readonly Dictionary<uint,Flight> flights=new Dictionary<uint,Flight>();
  readonly SphereSweep sweep=new SphereSweep();
  uint sequence;
  Material chalkMaterial;
  public int ActiveCount=>flights.Count;
  static Vector3 Chest(Unit u)=>u.Position+Vector3.up*1.15f;
  public void Reflect(Unit student,Unit teacher,byte kind){
   if(!NetworkServer.active||ParryRuntime.Instance?.Enabled!=true||student==null||teacher==null)return;
   var origin=Chest(student);var delta=Chest(teacher)-origin;
   if(kind==1)StopIncomingSlash(teacher,origin);
   if(!ParryRuntime.Instance.Settings.reflectAttacks)return;
   if(kind==1&&delta.sqrMagnitude<=2.5f*2.5f){StunTeacher(teacher,student.UID);return;}
   var direction=delta.sqrMagnitude>.001f?delta.normalized:student.transform.forward;
   ParryRuntime.Instance.BroadcastReturn(new ParryReturn{id=++sequence,student=student.UID,kind=kind,origin=origin,direction=direction});
  }
  void StopIncomingSlash(Unit teacher,Vector3 point){
   var active=(Dictionary<(ulong,uint),TeacherSlashProjectile>)AccessTools.Field(typeof(TeacherSlashProjectile),"active").GetValue(null);
   var candidate=active.Where(p=>p.Key.Item1==teacher.UID&&p.Value!=null).OrderBy(p=>(p.Value.transform.position-point).sqrMagnitude).FirstOrDefault();
   if(candidate.Value==null||(candidate.Value.transform.position-point).sqrMagnitude>25)return;
   var ended=new TeacherSlashEnded_S2C{teacherUID=teacher.UID,sequence=candidate.Key.Item2,position=point,collided=false};
   TeacherSlashProjectile.ApplyEnd(ended);MonoSingletonT<RoomManager>.Instance.BroadcastToAllExceptHost(ended);
  }
  public static bool StunTeacher(Unit teacher,ulong student){
   if(!NetworkServer.active||ParryRuntime.Instance?.Enabled!=true||!ParryRuntime.Instance.Settings.reflectAttacks||teacher==null||!teacher.isActived||teacher.IsDead||!teacher.IsTeacher)return false;
   float duration=ParryRuntime.Instance.Settings.teacherStunSeconds;
   if(teacher.GetComponent<TeacherStunComponent>()?.TryGetProjectileStun(duration)!=true)return false;
   // The native projectile-hit message applies teacher control and visuals on unmodded clients too.
   // Zero is not an item UID; collided=false avoids unrelated electric impact effects.
   MonoSingletonT<RoomManager>.Instance.BroadcastToAllExceptHost(new TaserHit_S2C{itemUID=0,userUID=student,targetUID=teacher.UID,position=Chest(teacher),stunDuration=duration,collided=false});
   return true;
  }
  public void Apply(ParryReturn message){
   if(ParryRuntime.Instance?.Enabled!=true)return;
   if(message.ended){Remove(message.id);return;}
   if(flights.ContainsKey(message.id)||message.kind>3||!SphereSweep.IsFinite(message.origin)||!SphereSweep.IsFinite(message.direction)||message.direction.sqrMagnitude<.9f)return;
   var classroom=MonoSingletonT<ClassroomManager>.Instance;
   flights[message.id]=new Flight{shot=message,position=message.origin,visual=Visual(message),floor=classroom.currentFloor,state=classroom.curState};
  }
  GameObject Visual(ParryReturn message){
   var root=new GameObject("Reflected classroom attack");root.transform.SetPositionAndRotation(message.origin,Quaternion.LookRotation(message.direction));
   var prefab=message.kind==2?ConfigManager.WeaponEffectSetting.eraserProjectilePrefab:message.kind==3?ConfigManager.TaserSetting.projectilePrefab:null;
   if(prefab!=null){
    var obj=Instantiate(prefab,root.transform);obj.transform.localPosition=Vector3.zero;obj.transform.localRotation=Quaternion.identity;
    foreach(var c in obj.GetComponentsInChildren<Collider>(true))c.enabled=false;
    foreach(var r in obj.GetComponentsInChildren<Rigidbody>(true)){r.isKinematic=true;r.detectCollisions=false;}
    foreach(var b in obj.GetComponentsInChildren<MonoBehaviour>(true))if(!(b is ProjectileTrailVfx))b.enabled=false;
    foreach(var trail in obj.GetComponentsInChildren<ProjectileTrailVfx>(true))trail.SetTrailPlaying(true);
   }else if(message.kind==0){
    var chalk=GameObject.CreatePrimitive(PrimitiveType.Cylinder);Destroy(chalk.GetComponent<Collider>());chalk.transform.SetParent(root.transform,false);chalk.transform.localScale=new Vector3(.018f,.06f,.018f);chalk.transform.localRotation=Quaternion.Euler(90,0,0);
    if(chalkMaterial==null){chalkMaterial=new Material(Shader.Find("Universal Render Pipeline/Unlit")??Shader.Find("Sprites/Default"));chalkMaterial.color=new Color(.98f,.95f,.82f);}
    chalk.GetComponent<Renderer>().sharedMaterial=chalkMaterial;
   }else{
    var arc=root.AddComponent<LineRenderer>();var source=ConfigManager.WeaponEffectSetting.slashProjectilePrefab?.GetComponentInChildren<LineRenderer>(true);
    arc.sharedMaterial=source!=null?source.sharedMaterial:ConfigManager.TaserSetting.trailMaterial;arc.useWorldSpace=false;arc.positionCount=9;arc.startWidth=arc.endWidth=.035f;arc.startColor=arc.endColor=new Color(1,.95f,.7f);arc.shadowCastingMode=ShadowCastingMode.Off;
    for(int i=0;i<9;i++){float x=(i-4)*.12f;arc.SetPosition(i,new Vector3(x,0,.12f*(1-x*x/.24f)));}
   }
   return root;
  }
  bool Accepts(Flight f,Collider collider){
   var unit=TaserBallistics.GetUnit(collider);
   if(unit!=null&&unit.IsStudent)return false;
   return TaserBallistics.Accepts(collider,f.shot.student,0);
  }
  void FixedUpdate(){if(NetworkServer.active)Advance(Time.fixedDeltaTime,true);}
  void Update(){if(!NetworkServer.active)Advance(Time.deltaTime,false);}
  void Advance(float dt,bool authority){
   if(flights.Count==0)return;
   if(ParryRuntime.Instance?.Enabled!=true){Clear();return;}
   foreach(var f in flights.Values.ToArray()){
    var classroom=MonoSingletonT<ClassroomManager>.Instance;
    if(!NetworkClient.isConnected&&!NetworkServer.active||classroom.currentFloor!=f.floor||classroom.curState!=f.state){Finish(f,authority);continue;}
    float step=Mathf.Min(Speed*dt,Range-f.travelled);var delta=f.shot.direction*step;
    if(authority&&sweep.TryHit(f.position,delta,.07f,TaserBallistics.CollisionMask,c=>Accepts(f,c),out var hit,out var point)){
     f.position=point;StunTeacher(TaserBallistics.GetUnit(hit),f.shot.student);Finish(f,true);continue;
    }
    f.position+=delta;f.travelled+=step;if(f.visual!=null)f.visual.transform.position=f.position;
    if(f.travelled>=Range)Finish(f,authority);
   }
  }
  void Finish(Flight f,bool authority){if(authority)ParryRuntime.Instance.BroadcastReturn(new ParryReturn{id=f.shot.id,ended=true,origin=f.position});else Remove(f.shot.id);}
  void Remove(uint id){if(flights.TryGetValue(id,out var f)){if(f.visual!=null)Destroy(f.visual);flights.Remove(id);}}
  public void Clear(){foreach(var id in flights.Keys.ToArray())Remove(id);}
  void OnDestroy(){Clear();if(chalkMaterial!=null)Destroy(chalkMaterial);}
 }
}
