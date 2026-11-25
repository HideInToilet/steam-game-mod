using System;
using System.IO;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace SoulsAgain {
 public sealed class SettingsHotkey {
  static readonly KeyCode[] choices={
   KeyCode.None,KeyCode.F1,KeyCode.F3,KeyCode.F4,KeyCode.F5,KeyCode.F6,KeyCode.F7,KeyCode.F8,
   KeyCode.F9,KeyCode.F10,KeyCode.F11,KeyCode.F12,KeyCode.Insert,KeyCode.Home,KeyCode.End,
   KeyCode.PageUp,KeyCode.PageDown
  };
  readonly string path;
  public KeyCode Current {get;private set;}=KeyCode.F5;
  public SettingsHotkey(string directory){
   path=Path.Combine(directory,"hotkeys.json");
   try{
    if(!File.Exists(path)){Write(Current);return;}
    string raw=(string)JObject.Parse(File.ReadAllText(path))["settingsKey"];
    string name=raw?.Trim();
    if(string.IsNullOrEmpty(name)||string.Equals(name,"None",StringComparison.OrdinalIgnoreCase)||string.Equals(name,"Off",StringComparison.OrdinalIgnoreCase)||name=="关闭"){Current=KeyCode.None;return;}
    foreach(var key in choices){
     if(key!=KeyCode.None&&string.Equals(key.ToString(),name,StringComparison.OrdinalIgnoreCase)){Current=key;return;}
    }
    Debug.LogWarning("[SoulsAgain] 设置快捷键无效，使用 F5");
   }catch(Exception ex){Debug.LogWarning("[SoulsAgain] 无法读取快捷键，使用 F5："+ex.Message);}
  }
  public static string Label(KeyCode key)=>key==KeyCode.None?"关闭":key.ToString();
  public static KeyCode Next(KeyCode current,int direction){
   int index=Array.IndexOf(choices,current);
   if(index<0)index=Array.IndexOf(choices,KeyCode.F5);
   return choices[(index+direction+choices.Length)%choices.Length];
  }
  public bool IsPressed(){
   if(Current==KeyCode.None||!Input.GetKeyDown(Current))return false;
   return !(Input.GetKey(KeyCode.LeftControl)||Input.GetKey(KeyCode.RightControl)||
            Input.GetKey(KeyCode.LeftAlt)||Input.GetKey(KeyCode.RightAlt)||
            Input.GetKey(KeyCode.LeftShift)||Input.GetKey(KeyCode.RightShift));
  }
  void Write(KeyCode key)=>ParryRuntime.WriteSettings(path,new {settingsKey=key.ToString()});
  public bool Save(KeyCode key){
   if(key==Current)return true;
   try{Write(key);Current=key;return true;}
   catch(Exception ex){Debug.LogWarning("[SoulsAgain] 保存快捷键失败："+ex.Message);ParryRuntime.Notify("快捷键未能保存");return false;}
  }
 }
}
