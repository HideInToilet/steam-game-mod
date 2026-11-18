using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace SoulsAgain {
 // The native popup owns cursor capture, modal input and back navigation.
 public sealed class NativeParrySettingsUi {
  readonly ParryRuntime mod;
  UICommonPopupView view;
  GameObject panel,previousSelection;
  readonly List<GameObject> hidden=new List<GameObject>();
  readonly List<Action> refresh=new List<Action>();
  ParrySettings draft;
  PersonalAudioSettings audioDraft;
  bool opening;
  int generation,page;
  public bool IsOpen=>opening||view!=null;
  public NativeParrySettingsUi(ParryRuntime owner){mod=owner;}
  public void Tick(){
   if(view!=null&&ParryRuntime.Local==null)Close();
   if(!Application.isFocused||!Input.GetKeyDown(KeyCode.F5))return;
   if(IsOpen){Close();return;}
   if(ParryRuntime.Local==null||GestureMenu.IsChoosing||!MonoSingletonT<InputManager>.Instance.CanReadGameplayInput)return;
   Open();
  }
  public async void Open(){
   if(IsOpen||GestureMenu.IsChoosing||ParryRuntime.Local==null||SingletonT<UIManager>.Instance.IsUIOpen(EUIWindowType.CommonPopup))return;
   opening=true;int token=++generation;
   try{
    var window=await SingletonT<UIManager>.Instance.ShowUI(EUIWindowType.CommonPopup);
    if(token!=generation||ParryRuntime.Local==null){window?.CloseWindow();return;}
    view=window as UICommonPopupView;if(view==null)return;
    draft=mod.Settings.Copy();audioDraft=mod.SuccessAudio.Settings.Copy();
    if(mod.SuccessAudio.Ready&&Array.IndexOf(mod.SuccessAudio.Choices,audioDraft.sound)<0)audioDraft.sound=SuccessAudio.DefaultSound;
    page=0;view.SetInfo("",null,null,null,null);view.UnregisterAction();previousSelection=view.defaultSelectedObject;
    foreach(Transform child in view.transform)if(child.gameObject.activeSelf){hidden.Add(child.gameObject);child.gameObject.SetActive(false);}
    Build();view.Closed+=Cleanup;
   }catch(Exception e){Debug.LogWarning("[SoulsAgain] 设置界面打开失败："+e);Close();}
   finally{opening=false;}
  }
  public void RefreshFromHost(){if(view==null)return;draft=mod.Settings.Copy();foreach(var update in refresh)update();}
  void Build(){
   if(panel!=null){panel.SetActive(false);UnityEngine.Object.Destroy(panel);}refresh.Clear();
   var background=UnityEngine.Object.Instantiate(view.bg,view.transform,false);
   panel=background.gameObject;panel.name="ParrySettings";panel.SetActive(true);
   foreach(Transform child in panel.transform)child.gameObject.SetActive(false);
   var rect=(RectTransform)panel.transform;rect.localScale=Vector3.one;Place(rect,Vector2.zero,new Vector2(1080,900));
   Label("Title","又是类魂？ · 招架设置",new Vector2(0,382),new Vector2(940,65),42);
   Label("Subtitle",mod.CanEditSettings?"招架规则由房主调整 · 个人音效仅自己听到":"房主规则仅供查看 · 个人音效可以自由选择",new Vector2(0,324),new Vector2(940,42),25);
   Button("RulesTab",(page==0?"● ":"")+"招架规则",new Vector2(-220,254),new Vector2(400,62),()=>{page=0;Build();});
   Button("ReturnTab",(page==1?"● ":"")+"反弹与音效",new Vector2(220,254),new Vector2(400,62),()=>{page=1;Build();});
   if(page==0){
    Row(0,"精确格挡窗口",()=>Seconds(draft.perfectWindow),d=>{draft.perfectWindow=Step(draft.perfectWindow,d,.01,.05,.5);draft.rearmSeconds=Math.Max(draft.rearmSeconds,draft.perfectWindow);});
    Row(1,"再次招架间隔",()=>Seconds(draft.rearmSeconds),d=>draft.rearmSeconds=Step(draft.rearmSeconds,d,.05,Math.Max(.2,draft.perfectWindow),3));
    Row(2,"招架移动速度",()=>Percent(draft.guardSpeedMultiplier),d=>draft.guardSpeedMultiplier=(float)Step(draft.guardSpeedMultiplier,d,.05,.1,.95));
    Row(3,"失误后移动速度",()=>Percent(draft.failedSpeedMultiplier),d=>draft.failedSpeedMultiplier=(float)Step(draft.failedSpeedMultiplier,d,.05,.1,.95));
    Row(4,"失误减速时间",()=>Seconds(draft.failedSlowSeconds),d=>draft.failedSlowSeconds=Step(draft.failedSlowSeconds,d,.1,.1,5));
    Label("Hint","速度为正常移速的百分比。\n失误减速从原版眩晕结束后开始计算。",new Vector2(0,-254),new Vector2(940,84),24);
   }else{
    Row(0,"反弹给老师",()=>draft.reflectAttacks?"开启":"关闭",d=>draft.reflectAttacks=!draft.reflectAttacks);
    Row(1,"老师眩晕时间",()=>draft.reflectAttacks?Seconds(draft.teacherStunSeconds):"反弹关闭",d=>draft.teacherStunSeconds=(float)Step(draft.teacherStunSeconds,d,.1,.1,3),false,()=>draft.reflectAttacks);
    Row(2,"松手收招时间",()=>Seconds(draft.releaseRecoverySeconds),d=>draft.releaseRecoverySeconds=Step(draft.releaseRecoverySeconds,d,.05,.05,2));
    Row(3,"成功收招时间",()=>Seconds(draft.perfectRecoverySeconds),d=>draft.perfectRecoverySeconds=Step(draft.perfectRecoverySeconds,d,.05,.1,3));
    Row(4,"成功音效 · 个人",()=>SuccessAudio.Name(audioDraft.sound),d=>{var choices=mod.SuccessAudio.Choices;int index=Math.Max(0,Array.IndexOf(choices,audioDraft.sound));audioDraft.sound=choices[(index+d+choices.Length)%choices.Length];},true);
    Row(5,"成功音量 · 个人",()=>Percent(audioDraft.volume),d=>audioDraft.volume=(float)Step(audioDraft.volume,d,.05,0,1),true);
    Label("Hint","关闭反弹仍能精确格挡，老师不会因此眩晕。\n语音只在自己弹反成功时播放，连续成功不会叠音。",new Vector2(0,-254),new Vector2(940,84),24);
   }
   var save=Button("Save","保存设置",new Vector2(-300,-371),new Vector2(260,78),()=>{
    if(mod.CanEditSettings&&!mod.SaveSettings(draft))return;
    if(mod.SuccessAudio.Save(audioDraft)){ParryRuntime.Notify("设置已保存");Close();}
   });
   var preview=Button("Preview","试听音效",new Vector2(0,-371),new Vector2(250,78),()=>mod.SuccessAudio.Preview(audioDraft,mod.Presentation.PreviewClip));preview.gameObject.SetActive(page==1);
   Button("Close","关闭 · F5 / Esc",new Vector2(300,-371),new Vector2(280,78),Close);
   view.defaultSelectedObject=save.gameObject;foreach(var update in refresh)update();
  }
  static string Seconds(double value)=>value.ToString("0.##")+" 秒";
  static string Percent(float value)=>(value*100).ToString("0")+"%";
  static double Step(double value,int direction,double step,double min,double max)=>Math.Max(min,Math.Min(max,Math.Round(value+direction*step,2)));
  void Row(int index,string name,Func<string> value,Action<int> change,bool personal=false,Func<bool> enabled=null){
   float y=167-index*64;
   Label("Label"+index,name,new Vector2(-272,y),new Vector2(370,54),29,TextAnchor.MiddleLeft);
   var caption=Label("Value"+index,"",new Vector2(191,y),new Vector2(380,54),28);
   caption.resizeTextMinSize=20;
   void Adjust(int direction){if(!(personal||mod.CanEditSettings)||(enabled!=null&&!enabled()))return;change(direction);foreach(var update in refresh)update();}
   var left=Button("Previous"+index,"‹",new Vector2(-42,y),new Vector2(72,54),()=>Adjust(-1));
   var right=Button("Next"+index,"›",new Vector2(424,y),new Vector2(72,54),()=>Adjust(1));
   refresh.Add(()=>{caption.text=value();left.interactable=right.interactable=(personal||mod.CanEditSettings)&&(enabled==null||enabled());left.gameObject.SetActive(personal||mod.CanEditSettings);right.gameObject.SetActive(personal||mod.CanEditSettings);});
  }
  Text Label(string name,string text,Vector2 position,Vector2 size,int fontSize,TextAnchor align=TextAnchor.MiddleCenter){
   var obj=new GameObject(name,typeof(RectTransform),typeof(Text));obj.transform.SetParent(panel.transform,false);
   var label=obj.GetComponent<Text>();label.text=text;label.font=view.contentTxt.font;label.fontSize=fontSize;label.resizeTextForBestFit=true;label.resizeTextMinSize=fontSize-3;label.resizeTextMaxSize=fontSize;label.color=view.contentTxt.color;label.alignment=align;label.supportRichText=false;label.raycastTarget=false;Place(label.rectTransform,position,size);return label;
  }
  Button Button(string name,string text,Vector2 position,Vector2 size,Action action){
   var button=UnityEngine.Object.Instantiate(view.confirmBtn,panel.transform,false);button.name=name;button.gameObject.SetActive(true);button.transform.localScale=Vector3.one;
   var original=button.GetComponentInChildren<Text>(true);foreach(Transform child in button.transform)child.gameObject.SetActive(false);Place((RectTransform)button.transform,position,size);
   var obj=new GameObject("Caption",typeof(RectTransform),typeof(Text));obj.transform.SetParent(button.transform,false);var label=obj.GetComponent<Text>();label.text=text;label.font=original.font;label.color=original.color;label.fontSize=28;label.alignment=TextAnchor.MiddleCenter;label.raycastTarget=false;label.rectTransform.anchorMin=Vector2.zero;label.rectTransform.anchorMax=Vector2.one;label.rectTransform.offsetMin=label.rectTransform.offsetMax=Vector2.zero;
   button.onClick=new Button.ButtonClickedEvent();button.onClick.AddListener(()=>action());button.navigation=new Navigation{mode=Navigation.Mode.None};return button;
  }
  static void Place(RectTransform rect,Vector2 position,Vector2 size){rect.anchorMin=rect.anchorMax=rect.pivot=new Vector2(.5f,.5f);rect.anchoredPosition=position;rect.sizeDelta=size;}
  public void Close(){++generation;var old=view;Cleanup();if(old!=null)old.CloseWindow();}
  void Cleanup(){
   mod.SuccessAudio.StopPreview();if(view!=null){view.Closed-=Cleanup;view.defaultSelectedObject=previousSelection;}
   if(panel!=null){panel.SetActive(false);UnityEngine.Object.Destroy(panel);}
   foreach(var child in hidden)if(child!=null)child.SetActive(true);hidden.Clear();refresh.Clear();view=null;panel=null;
  }
 }
}
