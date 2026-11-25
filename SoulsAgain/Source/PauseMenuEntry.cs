using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;

namespace SoulsAgain {
 static class PauseMenuEntry {
  const string ButtonName="SoulsAgainSettingsBtn";
  const string ButtonLabel="招架设置";
  const float MinBottomY=-445f;
  const float MaxTopY=445f;
  static readonly Dictionary<int,Vector2> basePositions=new Dictionary<int,Vector2>();
  static readonly FieldInfo moveTargetField=AccessTools.Field(typeof(UIAppearAnimation),"moveTarget");
  static readonly FieldInfo originMoveField=AccessTools.Field(typeof(UIAppearAnimation),"m_OriginMove");
  static readonly FieldInfo stepsField=AccessTools.Field(typeof(UIAppearAnimation),"steps");
  static readonly FieldInfo stepPositionsField=AccessTools.Field(typeof(UIAppearAnimation),"m_StepPositions");

  [HarmonyPatch(typeof(UIMenuView),"OnActive",new[]{typeof(IUIParam)})]
  static class Attach {
   static void Postfix(UIMenuView __instance,Button ___mSettingBtn,Button ___mQuitGameBtn){
    try{EnsureButton(__instance,___mSettingBtn,___mQuitGameBtn);}
    catch(Exception ex){Debug.LogWarning("[SoulsAgain] 暂停菜单按钮初始化失败："+ex.Message);}
   }
  }

  static void EnsureButton(UIMenuView menu,Button settingBtn,Button quitBtn){
   if(menu==null||settingBtn==null)return;
   var content=settingBtn.transform.parent as RectTransform;
   if(content==null)return;
   var existing=content.Find(ButtonName)?.GetComponent<Button>();
   if(existing==null){
    existing=UnityEngine.Object.Instantiate(settingBtn,content,false);
    existing.name=ButtonName;
    existing.transform.localScale=Vector3.one;
    existing.transform.localRotation=Quaternion.identity;
    existing.onClick=new Button.ButtonClickedEvent();
    existing.onClick.AddListener(OpenFromMenu);
   }
   foreach(var text in existing.GetComponentsInChildren<Text>(true)){
    if(text is TextEx textEx)textEx.SetKey(string.Empty);
    text.text=ButtonLabel;
   }
   int targetIndex=settingBtn.transform.GetSiblingIndex()+1;
   if(existing.transform.GetSiblingIndex()!=targetIndex)existing.transform.SetSiblingIndex(targetIndex);
   bool visible=ParryRuntime.Instance!=null&&ParryRuntime.Local!=null;
   existing.gameObject.SetActive(visible);
   WireNavigation(settingBtn,existing,quitBtn,visible);
   AdjustContentPosition(menu,content);
  }

  static void WireNavigation(Button settingBtn,Button parryBtn,Button quitBtn,bool visible){
   if(settingBtn==null||parryBtn==null||settingBtn.navigation.mode!=Navigation.Mode.Explicit)return;
   var settingNav=settingBtn.navigation;
   if(visible){
    var next=settingNav.selectOnDown==parryBtn?quitBtn:settingNav.selectOnDown;
    settingNav.selectOnDown=parryBtn;
    settingBtn.navigation=settingNav;
    var parryNav=parryBtn.navigation;
    parryNav.mode=Navigation.Mode.Explicit;
    parryNav.selectOnUp=settingBtn;
    parryNav.selectOnDown=next;
    parryBtn.navigation=parryNav;
    if(next is Selectable nextSel&&nextSel.navigation.mode==Navigation.Mode.Explicit){
     var nextNav=nextSel.navigation;
     nextNav.selectOnUp=parryBtn;
     nextSel.navigation=nextNav;
    }
   }else if(settingNav.selectOnDown==parryBtn){
    var next=parryBtn.navigation.selectOnDown;
    settingNav.selectOnDown=next;
    settingBtn.navigation=settingNav;
    if(next is Selectable nextSel&&nextSel.navigation.mode==Navigation.Mode.Explicit){
     var nextNav=nextSel.navigation;
     nextNav.selectOnUp=settingBtn;
     nextSel.navigation=nextNav;
    }
   }
  }

  static void AdjustContentPosition(UIMenuView menu,RectTransform content){
   var vlg=content.GetComponent<VerticalLayoutGroup>();
   if(vlg==null)return;
   int id=content.GetInstanceID();
   if(!basePositions.TryGetValue(id,out var basePos)){
    basePos=content.anchoredPosition;
    basePositions[id]=basePos;
   }
   float totalHeight=vlg.padding.top+vlg.padding.bottom;
   int activeCount=0;
   for(int i=0;i<content.childCount;i++){
    var child=content.GetChild(i) as RectTransform;
    if(child==null||!child.gameObject.activeSelf)continue;
    var le=child.GetComponent<LayoutElement>();
    if(le!=null&&le.ignoreLayout)continue;
    float h=child.rect.height>0f?child.rect.height:child.sizeDelta.y;
    totalHeight+=h;
    activeCount++;
   }
   if(activeCount>1)totalHeight+=vlg.spacing*(activeCount-1);
   float contentHeight=content.rect.height>0f?content.rect.height:content.sizeDelta.y;
   float topFromAnchor=contentHeight*(1f-content.pivot.y);
   float bottomY=basePos.y+topFromAnchor-totalHeight;
   float shiftY=bottomY<MinBottomY?MinBottomY-bottomY:0f;
   float maxShiftY=Mathf.Max(0f,MaxTopY-(basePos.y+topFromAnchor));
   var desired=new Vector2(basePos.x,basePos.y+Mathf.Min(shiftY,maxShiftY));
   content.anchoredPosition=desired;
   SyncAppearOrigin(menu,content,desired);
   LayoutRebuilder.ForceRebuildLayoutImmediate(content);
  }

  static void SyncAppearOrigin(UIMenuView menu,RectTransform content,Vector2 desired){
   var anim=menu.GetComponent<UIAppearAnimation>();
   if(anim==null)return;
   if(moveTargetField?.GetValue(anim) as RectTransform==content&&originMoveField!=null)
    originMoveField.SetValue(anim,desired);
   if(stepsField?.GetValue(anim) is UIAppearAnimation.UIAppearStep[] steps&&stepPositionsField?.GetValue(anim) is Vector2[] positions){
    int count=Math.Min(steps.Length,positions.Length);
    for(int i=0;i<count;i++)
     if(steps[i]?.target==content)positions[i]=desired;
   }
  }

  static void OpenFromMenu(){
   var runtime=ParryRuntime.Instance;
   if(runtime?.SettingsUi==null||runtime.SettingsUi.IsOpen||GestureMenu.IsChoosing||ParryRuntime.Local==null)return;
   if(SingletonT<UIManager>.Instance.IsUIOpen(EUIWindowType.CommonPopup))return;
   SingletonT<UIManager>.Instance.CloseUI(EUIWindowType.Menu);
   runtime.SettingsUi.Open();
  }
 }
}
