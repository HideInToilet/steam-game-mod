using System;
using System.Collections.Generic;
using System.Globalization;

namespace SoulsAgain {
 public static class ParryCapability {
  public const string Key="soulsagain.parry";
  public static string Encode(string version,ulong owner)=>version+"|"+owner.ToString(CultureInfo.InvariantCulture);
  public static string Read(Dictionary<string,string> properties,ulong owner){
   if(owner==0||properties==null||!properties.TryGetValue(Key,out var value)||value==null)return null;
   var parts=value.Split('|');
   return parts.Length==2&&Version.TryParse(parts[0],out _)&&ulong.TryParse(parts[1],NumberStyles.None,CultureInfo.InvariantCulture,out var declared)&&declared==owner?parts[0]:null;
  }
  public static Dictionary<string,string> Publish(Dictionary<string,string> properties,string version,ulong owner){
   var copy=properties==null?new Dictionary<string,string>():new Dictionary<string,string>(properties);
   copy[Key]=Encode(version,owner);return copy;
  }
 }
}
