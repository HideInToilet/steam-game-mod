using System;
using SoulsAgain;
int n=0;void Check(bool ok,string name){if(!ok)throw new Exception(name);n++;}
GuardState New(double t=1){var s=new GuardState();s.Receive(1,true,t,t);return s;}
Check(new GuardState().Hit(1,true)==GuardOutcome.Unprotected,"no input no penalty");
Check(New().Hit(1.1,true)==GuardOutcome.Perfect,"within window");
Check(New().Hit(1.181,true)==GuardOutcome.Failed,"early press fails");
Check(New().Hit(1.1,false)==GuardOutcome.Failed,"rear attack fails");
var g=New();Check(g.Hit(1.05,true)==GuardOutcome.Perfect,"first hit");Check(g.Hit(1.06,true)==GuardOutcome.Failed,"one hit per press");
g=New();g.Receive(2,true,2,2);Check(g.Hit(2,true)==GuardOutcome.Failed,"hold does not rearm");
g=New();g.Receive(2,false,1.2,1.2);g.Receive(3,true,1.21,1.21);Check(g.Hit(1.22,true)==GuardOutcome.Failed,"spam cooldown");
g.Receive(4,false,1.6,1.6);g.Receive(5,true,1.7,1.7);Check(g.Hit(1.75,true)==GuardOutcome.Perfect,"rearm after release cooldown");
g=New();g.Receive(2,false,1.03,1.03);Check(g.Hit(1.12,true)==GuardOutcome.Perfect,"tap remains active");
g=New();g.Receive(2,false,1.2,1.2);Check(g.Hit(1.3,true)==GuardOutcome.Failed,"mistimed tap recovery");Check(g.Hit(1.8,true)==GuardOutcome.Unprotected,"expired attempt no penalty");
g=New();g.Cancel();Check(g.Hit(1.1,true)==GuardOutcome.Unprotected,"reset cancels window");
foreach(var time in new[]{double.NaN,double.NegativeInfinity,double.PositiveInfinity,0.0,5.0})Check(!new GuardState().Receive(1,true,time,1),"invalid timestamp");
g=New();Check(!g.Receive(1,false,1,1),"duplicate packet ignored");
var predicted = new GuardState();
Check(predicted.Receive(1, true, 10.020, 10.000), "accept small client clock lead");
Check(predicted.Hit(10.010, true) == GuardOutcome.Perfect, "front hit after receipt can parry immediately");
var expires = new GuardState();
expires.Receive(1, true, 10.020, 10.000);
Check(expires.Hit(10.181, true) == GuardOutcome.Failed, "client clock lead does not extend the window");
var delayed = new GuardState();
delayed.Receive(1, true, 9.900, 10.000);
Check(delayed.Hit(10.100, true) == GuardOutcome.Failed, "delayed input keeps its original start time");
var rearming = New(10);
rearming.Receive(2, false, 10.100, 10.100);
rearming.Receive(3, true, 10.610, 10.590);
Check(rearming.Hit(10.611, true) == GuardOutcome.Failed, "client clock lead does not shorten rearm");
Check(!new GuardState().Receive(1, true, 10.051, 10.000), "reject clock lead outside tolerance");
var longCooldown = new GuardState(new ParrySettings { rearmSeconds = 3 });
longCooldown.Receive(1, true, 10, 10);
longCooldown.Receive(2, false, 10.1, 10.1);
longCooldown.Cancel(); // Host cleared the attempt after the input heartbeat timed out.
longCooldown.Receive(3, true, 11.71, 11.71);
Check(longCooldown.Hit(11.72, true) == GuardOutcome.Failed, "input timeout preserves three-second cooldown");
longCooldown.Receive(4, false, 11.73, 11.73);
longCooldown.Cancel();
longCooldown.Receive(5, true, 13.019, 12.999);
Check(longCooldown.Hit(12.999, true) == GuardOutcome.Failed, "repeated cleanup and clock lead keep the original deadline");
longCooldown.Receive(6, false, 12.999, 12.999);
longCooldown.Receive(7, true, 13, 13);
Check(longCooldown.Hit(13, true) == GuardOutcome.Perfect, "new press can parry exactly at the original deadline");
for(int i=0;i<10000;i++){double age=i/10000.0;var result=New(10).Hit(10+age,true);Check(result==(age<=.18?GuardOutcome.Perfect:GuardOutcome.Failed),"window sample "+age);}
var properties=new System.Collections.Generic.Dictionary<string,string>{{"roomName","private classroom"},{"playerLimit","8"}};
var published=ParryCapability.Publish(properties,"1.1.1",42);
Check(published["roomName"]==properties["roomName"]&&published["playerLimit"]=="8","preserve native relay room metadata");
Check(!properties.ContainsKey(ParryCapability.Key),"publishing does not mutate original room snapshot");
Check(ParryCapability.Read(published,42)=="1.1.1","matching relay host is discoverable");
Check(ParryCapability.Read(published,43)==null,"stale capability ignored after owner change");
Check(ParryCapability.Read(properties,42)==null,"unmodded room does not trigger custom handshake");
Check(ParryCapability.Read(published,0)==null,"room must have an owner");
foreach(var invalid in new[]{"", "1.1.1", "1.1.1|bad", "junk|42", "1.1.1|42|extra"}){
 published[ParryCapability.Key]=invalid;Check(ParryCapability.Read(published,42)==null,"reject malformed capability");
}
var defaults=new ParrySettings();defaults.Validate();
Check(defaults.reflectAttacks&&defaults.perfectWindow==.18&&defaults.teacherStunSeconds==1,"default settings preserve original parry");
Check(ParrySettings.MayEdit(true,true)&&ParrySettings.MayEdit(true,false)&&ParrySettings.MayEdit(false,false)&&!ParrySettings.MayEdit(false,true),"only host or offline player edits rules");
var custom=new ParrySettings{perfectWindow=.30,rearmSeconds=1.2,reflectAttacks=false};
g=new GuardState(custom);g.Receive(1,true,1,1);custom.perfectWindow=.05;
Check(g.Hit(1.25,true)==GuardOutcome.Perfect,"attempt captures configured window");
g.Receive(2,false,1.4,1.4);g.Receive(3,true,1.7,1.7);Check(g.Hit(1.71,true)==GuardOutcome.Failed,"configured rearm rejects fast second press");
g.Receive(4,false,2.21,2.21);g.Receive(5,true,2.22,2.22);Check(g.Hit(2.23,true)==GuardOutcome.Perfect,"configured rearm accepts later press");
g=new GuardState(new ParrySettings{perfectWindow=.1});g.Receive(1,true,1,1);Check(g.Hit(1.15,true)==GuardOutcome.Failed,"shorter configured window applies");
foreach(var field in typeof(ParrySettings).GetFields()){
 if(field.FieldType!=typeof(float)&&field.FieldType!=typeof(double))continue;
 foreach(var invalid in new[]{double.NaN,double.PositiveInfinity,double.NegativeInfinity,-1.0,100.0}){
  var settings=new ParrySettings();field.SetValue(settings,field.FieldType==typeof(float)?(object)(float)invalid:invalid);
  bool rejected=false;try{settings.Validate();}catch(ArgumentException){rejected=true;}Check(rejected,"reject invalid "+field.Name);
 }
}
bool shortRearm=false;try{new ParrySettings{perfectWindow=.5,rearmSeconds=.2}.Validate();}catch(ArgumentException){shortRearm=true;}Check(shortRearm,"rearm cannot be shorter than perfect window");
new ParrySettings{perfectWindow=.05,rearmSeconds=.2,guardSpeedMultiplier=.1f,failedSpeedMultiplier=.1f,failedSlowSeconds=.1,releaseRecoverySeconds=.05,perfectRecoverySeconds=.1,teacherStunSeconds=.1f}.Validate();
new ParrySettings{perfectWindow=.5,rearmSeconds=3,guardSpeedMultiplier=.95f,failedSpeedMultiplier=.95f,failedSlowSeconds=5,releaseRecoverySeconds=2,perfectRecoverySeconds=3,teacherStunSeconds=3}.Validate();
Check(true,"all configurable range endpoints are valid");
Check(!defaults.staminaEnabled&&defaults.staminaMaximum==100,"stamina is optional");
foreach(int bad in new[]{0,24,201}){bool rejected=false;try{new ParrySettings{staminaMaximum=bad}.Validate();}catch(ArgumentException){rejected=true;}Check(rejected,"invalid capacity");}
var pool=new StaminaPool(100,0).Spend(2,100);
Check(pool.Available(2.99,100)==75&&pool.Available(4,100)==90,"cost and regeneration delay");
var resized=pool.Resize(2.5,100,200);
Check(resized.Available(2.75,200)==150&&resized.Available(4,200)==165&&resized.Available(20,200)==200,"resizing preserves percentage and recovery");
g=new GuardState();
Check(!g.Receive(1,true,1,1,false)&&g.Hit(1,true)==GuardOutcome.Unprotected,"empty meter cannot parry");
Check(!g.Receive(2,true,3,3,true),"recovery while holding cannot start an unpaid guard");
g.Receive(3,false,3.1,3.1);Check(g.Receive(4,true,3.2,3.2,true)&&g.Hit(3.2,true)==GuardOutcome.Perfect,"release and pay to parry");
Console.WriteLine($"PASS {n} guard rule checks");
