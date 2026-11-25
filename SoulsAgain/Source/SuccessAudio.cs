using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using UnityEngine;
using UnityEngine.Networking;

namespace SoulsAgain {
 [Serializable] public sealed class PersonalAudioSettings {
  public string sound=SuccessAudio.DefaultSound;
  public float volume=.65f;
  public bool shareNearby=true;
  public PersonalAudioSettings Copy()=>(PersonalAudioSettings)MemberwiseClone();
 }
 public sealed class SuccessAudio:MonoBehaviour {
  public PersonalAudioSettings Settings {get;private set;}=new PersonalAudioSettings();
  readonly Dictionary<string,AudioClip> clips=new Dictionary<string,AudioClip>();
  public const string DefaultSound="voice/kun", Silent="silent", Metal="metal";
  static readonly (string key,string label)[] Voices={
   (DefaultSound,"厉不厉害你坤哥"),("voice/never-lose","我從來都唔會輸"),
   ("voice/same-age","我原本没想降维打击"),("voice/next","你不行，下一个"),
   ("voice/underdog","以下犯上"),("voice/hit-me","打我呀，笨蛋")
  };
  public const byte SilentId=255;
  public byte SharedVoice(){
   if(!Settings.shareNearby)return 0;
   if(Settings.sound==Silent)return SilentId;
   return (byte)(Array.FindIndex(Voices,voice=>voice.key==Settings.sound)+1);
  }
  public static bool ValidSharedVoice(byte id)=>id<=Voices.Length||id==SilentId;
  public AudioClip SharedClip(byte id)=>id>0&&id<=Voices.Length&&clips.TryGetValue(Voices[id-1].key,out var clip)?clip:null;
  public string[] Choices=>Voices.Select(v=>v.key).Concat(new[]{Silent,Metal})
   .Concat(clips.Keys.Where(k=>!k.StartsWith("voice/",StringComparison.Ordinal)).OrderBy(k=>k,StringComparer.Ordinal)).ToArray();
  public static string Name(string key){
   if(key==Silent)return "无音效";
   if(key==Metal)return "金属音效";
   foreach(var voice in Voices)if(key==voice.key)return voice.label;
   return Path.GetFileNameWithoutExtension(key);
  }
  string configPath;
  AudioSource source;
  public bool Ready {get;private set;}
  public void Initialize(string directory,string modDirectory){
   configPath=Path.Combine(directory,"audio.json");
   try{if(File.Exists(configPath))Settings=JsonConvert.DeserializeObject<PersonalAudioSettings>(File.ReadAllText(configPath))??new PersonalAudioSettings();if(Settings.sound=="")Settings.sound=DefaultSound;Validate(Settings);}
   catch(Exception e){Debug.LogWarning("[SoulsAgain] 个人音效设置无效，使用默认音效："+e.Message);Settings=new PersonalAudioSettings();}
   if(!File.Exists(configPath))ParryRuntime.WriteSettings(configPath,Settings);
   source=gameObject.AddComponent<AudioSource>();source.playOnAwake=false;source.spatialBlend=0;
   var folder=Path.Combine(directory,"SuccessSounds");Directory.CreateDirectory(folder);StartCoroutine(Load(folder,Path.Combine(modDirectory,"Audio","Voices")));
  }
  static void Validate(PersonalAudioSettings s){if(s==null||s.sound==null||float.IsNaN(s.volume)||float.IsInfinity(s.volume)||s.volume<0||s.volume>1||(!Voices.Any(v=>v.key==s.sound)&&s.sound!=Path.GetFileName(s.sound)))throw new ArgumentException("音效设置无效");}
  IEnumerator Load(string folder,string bundled){
   foreach(var voice in Voices){
    var file=Path.Combine(bundled,voice.key.Substring("voice/".Length)+".mp3");
    yield return LoadClip(file,voice.key,AudioType.MPEG);
   }
   foreach(var file in Directory.GetFiles(folder).OrderBy(p=>p,StringComparer.Ordinal)){
    var extension=Path.GetExtension(file).ToLowerInvariant();
    if(extension!=".ogg"&&extension!=".wav"&&extension!=".mp3")continue;
    if(new FileInfo(file).Length>5*1024*1024){Debug.LogWarning("[SoulsAgain] 跳过超过 5 MB 的音效："+Path.GetFileName(file));continue;}
    yield return LoadClip(file,Path.GetFileName(file),extension==".ogg"?AudioType.OGGVORBIS:extension==".wav"?AudioType.WAV:AudioType.MPEG);
   }
   Ready=true;
  }
  IEnumerator LoadClip(string file,string key,AudioType type){
    using(var request=UnityWebRequestMultimedia.GetAudioClip(new Uri(file).AbsoluteUri,type)){
     yield return request.SendWebRequest();
     if(request.result!=UnityWebRequest.Result.Success){Debug.LogWarning("[SoulsAgain] 音效读取失败："+Path.GetFileName(file));yield break;}
     var clip=DownloadHandlerAudioClip.GetContent(request);
     if(clip==null)yield break;
     if(clip.length<=0||clip.length>8){Debug.LogWarning("[SoulsAgain] 音效需不超过 8 秒："+Path.GetFileName(file));Destroy(clip);yield break;}
     clips[key]=clip;
    }
  }
  public bool Save(PersonalAudioSettings proposed){
   try{Validate(proposed);if(proposed.sound!=Metal&&proposed.sound!=Silent&&!clips.ContainsKey(proposed.sound)&&proposed.sound!=Settings.sound){ParryRuntime.Notify("音效尚未载入，请重新选择");return false;}
    ParryRuntime.WriteSettings(configPath,proposed);Settings=proposed.Copy();return true;
   }catch(Exception e){Debug.LogWarning("[SoulsAgain] 音效设置未保存："+e.Message);ParryRuntime.Notify("音效设置未保存");return false;}
  }
  public bool PlaySelected(){if(Settings.sound==Silent){source.Stop();return true;}if(!clips.TryGetValue(Settings.sound,out var clip))return false;Play(clip,Settings.volume);return true;}
  public void Preview(PersonalAudioSettings draft,AudioClip fallback){if(draft.sound==Silent){source.Stop();return;}Play(clips.TryGetValue(draft.sound,out var clip)?clip:fallback,draft.volume);}
  void Play(AudioClip clip,float volume){if(clip==null)return;source.Stop();source.clip=clip;source.volume=volume;source.Play();}
  public void StopPreview(){source?.Stop();}
  void OnDestroy(){foreach(var clip in clips.Values)if(clip!=null)Destroy(clip);}
 }
}
