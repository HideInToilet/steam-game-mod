using System;

namespace SoulsAgain {
 [Serializable]
 public sealed class ParrySettings {
  public bool reflectAttacks=true, staminaEnabled=false;
  public int staminaMaximum=100;
  public double perfectWindow=.18, rearmSeconds=.60, failedSlowSeconds=1, releaseRecoverySeconds=.15, perfectRecoverySeconds=.65;
  public float guardSpeedMultiplier=.60f, failedSpeedMultiplier=.65f, teacherStunSeconds=1;
  public ParrySettings Copy()=>(ParrySettings)MemberwiseClone();
  public static bool MayEdit(bool server,bool connected)=>server||!connected;
  public void Validate(){
   Range(staminaMaximum,25,200,"体力上限");
   Range(perfectWindow,.05,.50,"精确格挡窗口");
   Range(rearmSeconds,Math.Max(.20,perfectWindow),3,"再次招架间隔");
   Range(guardSpeedMultiplier,.10,.95,"招架移动速度");
   Range(failedSpeedMultiplier,.10,.95,"失误后移动速度");
   Range(failedSlowSeconds,.1,5,"失误减速时间");
   Range(releaseRecoverySeconds,.05,2,"松手收招时间");
   Range(perfectRecoverySeconds,.1,3,"成功收招时间");
   Range(teacherStunSeconds,.1,3,"老师眩晕时间");
  }
  static void Range(double value,double min,double max,string name){
   if(double.IsNaN(value)||double.IsInfinity(value)||value<min||value>max)throw new ArgumentException(name+"超出允许范围");
  }
 }
}
