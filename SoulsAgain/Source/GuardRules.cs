using System;

namespace SoulsAgain {
 public enum GuardOutcome : byte { Unprotected, Failed, Perfect }
 public sealed class GuardState {
  public const double Window=.18, Rearm=.60, AttemptDuration=.45;
  readonly ParrySettings rules;
  public GuardState(ParrySettings settings=null){rules=(settings??new ParrySettings()).Copy();rules.Validate();}
  public bool Held {get;private set;}
  public double PressedAt {get;private set;}=double.NegativeInfinity;
  public double RearmAt {get;private set;}=double.NegativeInfinity;
  public double LastReceived {get;private set;}
  public uint Sequence {get;private set;}
  public bool Consumed {get;private set;}
  bool needsRelease;
  public bool Receive(uint sequence, bool held, double time, double now, bool hasStamina=true) {
   if(sequence<=Sequence || double.IsNaN(time)||double.IsInfinity(time)||time<now-.30||time>now+.05) return false;
   Sequence=sequence; LastReceived=now;
   if(!held) {needsRelease=false;Held=false;return true;}
   if(Held||needsRelease)return false;
   if(!hasStamina){needsRelease=true;return false;}
   Held=true;
   double pressTime = Math.Min(time, now);
   if(pressTime<RearmAt) return true;
   PressedAt=pressTime;
   RearmAt=pressTime+rules.rearmSeconds;
   Consumed=false;return true;
  }
  public GuardOutcome Hit(double time, bool facing) {
   double age=time-PressedAt;
   if(!Consumed && facing && age>=0 && age<=rules.perfectWindow) {Consumed=true;return GuardOutcome.Perfect;}
   return Held || (age>=0 && age<=Math.Max(AttemptDuration,rules.perfectWindow)) ? GuardOutcome.Failed : GuardOutcome.Unprotected;
  }
  public void Cancel(){Held=false;Consumed=true;PressedAt=double.NegativeInfinity;}
 }
}
