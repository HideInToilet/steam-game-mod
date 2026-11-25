using UnityEngine;
using UnityEngine.UI;

namespace SoulsAgain {
 public sealed class StaminaHud:MonoBehaviour {
  RectTransform bar,track;
  Image fill;
  Text count;
  int shown=-1,shownMax=-1;

  void LateUpdate(){
   var mod=ParryRuntime.Instance;
   var student=ParryRuntime.Local;
   if(mod==null||!mod.Settings.staminaEnabled||!mod.Enabled||student==null||!student.IsStudent||!student.isActived||student.IsDead){
    if(bar!=null&&bar.gameObject.activeSelf)bar.gameObject.SetActive(false);
    return;
   }
   var hud=SingletonT<UIManager>.Instance.GetOpenUI(EUIWindowType.BattleMain) as UIBattleMainView;
   if(hud==null||hud.energyFillImage==null||hud.EnergyCountText==null)return;
   if(bar==null||bar.parent!=hud.transform)Build(hud);
   if(!bar.gameObject.activeSelf)bar.gameObject.SetActive(true);
   int maximum=mod.Settings.staminaMaximum;
   if(maximum!=shownMax){
    float height=Mathf.Lerp(115,330,(maximum-25)/175f);
    track.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical,height);
    fill.rectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical,height-12);
   }
   double available=mod.AvailableStamina(student.UID);
   fill.fillAmount=(float)(available/maximum);
   int value=Mathf.FloorToInt((float)available);
   if(value!=shown||maximum!=shownMax){shown=value;shownMax=maximum;count.text="体力 "+value+" / "+maximum;}
  }

  void Build(UIBattleMainView hud){
   if(bar!=null)Destroy(bar.gameObject);
   bar=(RectTransform)new GameObject("Parry stamina",typeof(RectTransform)).transform;
   bar.SetParent(hud.transform,false);bar.gameObject.layer=hud.gameObject.layer;
   Place(bar,new Vector2(18,18),new Vector2(225,330));
   track=Instantiate((RectTransform)hud.energyFillImage.transform.parent,bar,false);
   Place(track,Vector2.zero,new Vector2(26,200));
   fill=track.Find(hud.energyFillImage.name).GetComponent<Image>();
   foreach(var image in track.GetComponentsInChildren<Image>(true))image.raycastTarget=false;
   count=Instantiate(hud.EnergyCountText,bar,false);
   Place(count.rectTransform,new Vector2(37,0),new Vector2(180,45));
   count.alignment=TextAnchor.MiddleLeft;count.resizeTextForBestFit=true;count.raycastTarget=false;
   shown=shownMax=-1;
  }
  static void Place(RectTransform rect,Vector2 position,Vector2 size){
   rect.anchorMin=rect.anchorMax=rect.pivot=Vector2.zero;
   rect.localRotation=Quaternion.identity;rect.localScale=Vector3.one;
   rect.anchoredPosition=position;rect.sizeDelta=size;
  }
  void OnDestroy(){if(bar!=null)Destroy(bar.gameObject);}
 }
}
