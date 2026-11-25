using System;

namespace SoulsAgain {
 public readonly struct StaminaPool {
  public const int Cost=25, RecoveryPerSecond=15;
  public const double RecoveryDelay=1;
  public readonly double Value, RegenFrom;
  public StaminaPool(double value,double regenFrom){Value=value;RegenFrom=regenFrom;}
  public double Available(double now,int maximum)=>Math.Min(maximum,Value+Math.Max(0,now-RegenFrom)*RecoveryPerSecond);
  public StaminaPool Spend(double now,int maximum)=>new StaminaPool(Available(now,maximum)-Cost,now+RecoveryDelay);
  public StaminaPool Resize(double now,int previous,int maximum)=>new StaminaPool(Available(now,previous)*maximum/previous,Math.Max(now,RegenFrom));
 }
}
