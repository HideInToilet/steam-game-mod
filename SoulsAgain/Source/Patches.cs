using System;
using System.Collections.Generic;
using HarmonyLib;
using Mirror;
using UnityEngine;

namespace SoulsAgain {
 [HarmonyPatch(typeof(StudentExpressionComponent),"CanPlayExpression",new[]{typeof(cfg.Expression)})]
 static class ExpressionDuringGuard {
  static void Postfix(StudentExpressionComponent __instance,ref bool __result){
   if(__result && __instance.owner!=null && ParryRuntime.Instance?.IsGuardSlowed(__instance.owner.UID)==true)
    __result=false;
  }
 }
 [HarmonyPatch(typeof(ProjectileComponent),nameof(ProjectileComponent.OnTriggerEnter),new[]{typeof(Unit),typeof(Collider)})]
 static class ChalkVisualContext {
  internal static bool Active;
  static void Prefix(out bool __state){__state=Active;Active=true;}
  static Exception Finalizer(Exception __exception,bool __state){Active=__state;return __exception;}
 }
 [HarmonyPatch(typeof(StudentItemUseComponent),nameof(StudentItemUseComponent.ForceDropItem))]
 static class PreserveParriedItem {
  static bool Prefix(StudentItemUseComponent __instance)=>!(ChalkVisualContext.Active&&__instance.owner?.isLocalPlayer==true&&!__instance.owner.IsStun&&ParryRuntime.Instance?.IsGuardSlowed(__instance.owner.UID)==true);
 }
 [HarmonyPatch(typeof(SkillMessageHandler),nameof(SkillMessageHandler.RegisterServerMessageHandlers))]
 static class RegisterServer {static void Postfix()=>ParryNetwork.RegisterServer();}
 [HarmonyPatch(typeof(SkillMessageHandler),nameof(SkillMessageHandler.RegisterClientMessageHandlers))]
 static class RegisterClient {static void Postfix()=>ParryNetwork.RegisterClient();}
 [HarmonyPatch(typeof(UnitMessageHandler),nameof(UnitMessageHandler.OnChalkHitRequest))]
 static class ChalkContext {
  static void Prefix(ChalkHitRequest_C2S request,out (ulong,byte) __state){__state=(ParryRuntime.AttackTeacher,ParryRuntime.AttackVisual);ParryRuntime.AttackVisual=request.StunType==EStunType.Chalk?(byte)0:(byte)1;ParryRuntime.AttackTeacher=request.TeacherUID;}
  static Exception Finalizer(Exception __exception,(ulong,byte) __state){ParryRuntime.AttackTeacher=__state.Item1;ParryRuntime.AttackVisual=__state.Item2;return __exception;}
 }
 [HarmonyPatch(typeof(UnitMessageHandler),nameof(UnitMessageHandler.OnTeacherSlashEnd))]
 static class EraserContext {
  static void Prefix(NetworkConnectionToClient connection,out (ulong,byte) __state){__state=(ParryRuntime.AttackTeacher,ParryRuntime.AttackVisual);ParryRuntime.AttackVisual=2;ParryRuntime.AttackTeacher=connection==null||connection==NetworkServer.localConnection?ParryRuntime.Local?.UID??0:MonoSingletonT<RoomManager>.Instance.GetPlayerUIDByConnection(connection);}
  static Exception Finalizer(Exception __exception,(ulong,byte) __state){ParryRuntime.AttackTeacher=__state.Item1;ParryRuntime.AttackVisual=__state.Item2;return __exception;}
 }
 [HarmonyPatch(typeof(UnitMessageHandler),"ConfirmChalkImpact")]
 static class ParryChalk {
  static void Prefix(Unit teacher,ref ChalkHitRequest_C2S request){
   if(teacher==null||request.UnitUID==0||ParryRuntime.Instance==null)return;
   var chalk=ParryRuntime.Find(request.ChalkUID);
   var projectile=chalk?.GetComponent<ProjectileComponent>();
   if(projectile==null||chalk.backNextFrame||projectile.netData.CreaterUID!=teacher.UID||!SphereSweep.IsFinite(request.Position))return;
   var student=ParryRuntime.Find(request.UnitUID);
   if(student==null||!student.IsStudent)return;
   if(ParryRuntime.Instance.Intercept(student,EStunType.Chalk))request.UnitUID=0;
  }
 }
 [HarmonyPatch(typeof(StudentStunComponent),nameof(StudentStunComponent.GetStun))]
 static class ParryHit {static bool Prefix(StudentStunComponent __instance,EStunType stunType)=>!(ParryRuntime.Instance?.Intercept(__instance.owner,stunType)??false);}
 [HarmonyPatch(typeof(UnitMessageHandler),nameof(UnitMessageHandler.OnTaserImpact))]
 static class TaserContext {
  static void Prefix(TaserImpact_C2S impact,Dictionary<ulong,(ulong,float,int,EClassroomState,double)> ___taserShots,out (ulong,byte) __state){__state=(ParryRuntime.AttackTeacher,ParryRuntime.AttackVisual);ParryRuntime.AttackVisual=3;ParryRuntime.AttackTeacher=___taserShots.TryGetValue(impact.itemUID,out var shot)?shot.Item1:0;}
  static Exception Finalizer(Exception __exception,(ulong,byte) __state){ParryRuntime.AttackTeacher=__state.Item1;ParryRuntime.AttackVisual=__state.Item2;return __exception;}
 }
 [HarmonyPatch(typeof(StudentStunComponent),nameof(StudentStunComponent.TryGetProjectileStun))]
 static class ParryProjectile {static bool Prefix(StudentStunComponent __instance,ref bool __result){if(ParryRuntime.Instance?.Intercept(__instance.owner,EStunType.Sword)!=true)return true;__result=false;return false;}}
 [HarmonyPatch(typeof(StudentStunComponent),nameof(StudentStunComponent.InterruptStun))]
 static class Interrupted {static void Prefix(StudentStunComponent __instance){if(__instance.owner!=null)ParryRuntime.Instance?.InterruptUnit(__instance.owner.UID);}}
 [HarmonyPatch(typeof(StudentStunComponent),nameof(StudentStunComponent.OnStunFinished))]
 static class Recovery {
  static void Prefix(StudentStunComponent __instance,out bool __state)=>__state=__instance.isStuned;
  static void Postfix(StudentStunComponent __instance,bool __state){if(__state)ParryRuntime.Instance?.Recovered(__instance.owner);}
 }
 [HarmonyPatch(typeof(StudentStunComponent),nameof(StudentStunComponent.OnPassive))]
 static class ClearInactive {static void Prefix(StudentStunComponent __instance){if(__instance.owner!=null)ParryRuntime.Instance?.ClearUnit(__instance.owner.UID);}}
 [HarmonyPatch(typeof(InputComponent),nameof(InputComponent.GetCurrentMoveSpeed))]
 static class Slow {static void Postfix(InputComponent __instance,ref float __result){if(__instance.owner!=null)__result*=ParryRuntime.Instance?.MovementMultiplier(__instance.owner.UID)??1f;}}
 [HarmonyPatch(typeof(StudentItemUseComponent),"GetCmdInput")]
 static class ReserveHandInput {static bool Prefix(StudentItemUseComponent __instance,eCmdType cmdType)=>!(__instance.owner?.isLocalPlayer==true&&__instance.owner.IsStudent&&ParryRuntime.Instance?.Enabled==true&&cmdType==eCmdType.UseItem2);}
 [HarmonyPatch(typeof(MouthItemUseComponent),"GetCmdInput")]
 static class ReserveMouthInput {static bool Prefix(MouthItemUseComponent __instance,eCmdType cmdType)=>!(__instance.owner?.isLocalPlayer==true&&__instance.owner.IsStudent&&ParryRuntime.Instance?.Enabled==true&&cmdType==eCmdType.UseItem2);}
}
