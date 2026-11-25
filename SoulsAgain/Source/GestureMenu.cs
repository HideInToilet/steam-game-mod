using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;
using cfg;

namespace SoulsAgain {
 public sealed class GestureMenu:MonoBehaviour {
  sealed class MenuParam:IUIParam {}
  sealed class Layout {
   public Vector3[] positions;
   public bool nextVisible;
   public GameObject hint,footer;
  }
  const string Preference="soulsagain.parry.gesture";
  public static readonly string[] Names={"普通招架","以下犯上","双手交叉","双手鄙视"};
  public static byte Selected {get;private set;}
  public static bool IsChoosing=>opening!=null;
  static CancellationTokenSource opening;
  static UIExpressionView view;
  static readonly Dictionary<UIExpressionView,Layout> owned=new Dictionary<UIExpressionView,Layout>();
  static readonly int[] expressionIds={0,3001,1003,1002};
  public static bool Valid(byte value)=>value<Names.Length;
  public static Expression Expression(byte value)=>Valid(value)&&value>0?Tables.TbExpression?.GetOrDefault(expressionIds[value]):null;
  void Awake(){Selected=(byte)Mathf.Clamp(PlayerPrefs.GetInt(Preference,0),0,3);}
  public static void Select(byte value){if(!Valid(value))return;Selected=value;PlayerPrefs.SetInt(Preference,value);PlayerPrefs.Save();}
  public static bool ResolveExpressions(){
   if(Tables.TbExpression==null)return false;
   return expressionIds.Skip(1).All(id=>Tables.TbExpression.GetOrDefault(id)!=null);
  }
  void Update(){
   if(ParryRuntime.Instance?.Enabled!=true){if(IsChoosing)Close(false);return;}
   if(opening!=null){
    if(!Application.isFocused||!ParryRuntime.Eligible(ParryRuntime.Local)||Input.GetKeyDown(KeyCode.Escape)){Close(false);return;}
    if(!Input.GetKey(KeyCode.F2))Close(true);
    return;
   }
   if(Input.GetKeyDown(KeyCode.F2)&&ParryRuntime.Eligible(ParryRuntime.Local)&&ParryRuntime.Local.GetComponent<StudentExpressionComponent>()?.CanOpenWheel()==true&&SingletonT<UIManager>.Instance.GetOpenUI(EUIWindowType.Expression)==null)Open();
  }
  public static async void Open(){
   if(ParryRuntime.Instance?.Enabled!=true||opening!=null||ParryRuntime.Instance?.SettingsUi?.IsOpen==true)return;
   if(!ResolveExpressions()){ParryRuntime.Notify("暂时无法载入原版手势");return;}
   var token=new CancellationTokenSource();opening=token;
   try{
    var mouth=ParryRuntime.Local?.GetComponent<MouthItemUseComponent>();
    if(mouth!=null)AccessTools.Method(typeof(MouthItemUseComponent),"FinishBalloonForUI").Invoke(mouth,null);
    var result=await SingletonT<UIManager>.Instance.ShowUI(EUIWindowType.Expression,new MenuParam(),token.Token);
    if(opening==token)view=result as UIExpressionView;
   }catch(OperationCanceledException){}catch(Exception e){Debug.LogError("[SoulsAgain] gesture menu: "+e);Close(false);}
  }
  public static void Close(bool confirm){
   var current=view;
   if(current!=null&&!current.IsClosing){if(confirm)current.ConfirmSelectionAndClose();else current.CloseWindow();}
   var token=opening;opening=null;view=null;token?.Cancel();token?.Dispose();
  }
  void OnDestroy(){Close(false);}
  static bool Owns(UIExpressionView v)=>owned.ContainsKey(v);
  [HarmonyPatch(typeof(UIExpressionView),"OnActive")]
  static class Activate {
   static void Prefix(UIExpressionView __instance,IUIParam param,List<ExpressionItem> ___mExpressionItems,Button ___mNextPageBtn){
    if(!(param is MenuParam))return;
    view=__instance;owned[__instance]=new Layout{positions=___mExpressionItems.Select(i=>i.transform.localPosition).ToArray(),nextVisible=___mNextPageBtn!=null&&___mNextPageBtn.gameObject.activeSelf};
   }
  }
  [HarmonyPatch(typeof(UIExpressionView),"RefreshPage")]
  static class Page {
   static bool Prefix(UIExpressionView __instance,List<ExpressionItem> ___mExpressionItems,Button ___mNextPageBtn,Text ___mCurSelectedNameTxt){
    if(!Owns(__instance))return true;
    var items=___mExpressionItems;var state=owned[__instance];
    var center=state.positions.Aggregate(Vector3.zero,(a,b)=>a+b)/state.positions.Length;
    float radius=state.positions.Max(p=>(p-center).magnitude);
    for(int i=0;i<items.Count;i++){
     items[i].gameObject.SetActive(i<4);
     if(i>=4){items[i].SetData(null);continue;}
     items[i].SetData(i==0?Tables.TbExpression.GetOrDefault(1004):Expression((byte)i));items[i].SetAvailable(true);
     float angle=(90-i*90)*Mathf.Deg2Rad;items[i].transform.localPosition=center+new Vector3(Mathf.Cos(angle),Mathf.Sin(angle),0)*radius;
    }
    if(___mNextPageBtn!=null)___mNextPageBtn.gameObject.SetActive(false);
    if(___mCurSelectedNameTxt!=null){
     ___mCurSelectedNameTxt.text="当前："+Names[Selected];
     var hint=UnityEngine.Object.Instantiate(___mCurSelectedNameTxt,___mCurSelectedNameTxt.transform.parent);
     state.hint=hint.gameObject;hint.name="Parry gesture title";hint.text="格挡手势";hint.raycastTarget=false;
     hint.rectTransform.localPosition=___mCurSelectedNameTxt.rectTransform.localPosition+Vector3.up*(radius+180);hint.rectTransform.sizeDelta=new Vector2(600,60);
     var footer=UnityEngine.Object.Instantiate(___mCurSelectedNameTxt,___mCurSelectedNameTxt.transform.parent);
     state.footer=footer.gameObject;footer.name="Parry gesture instructions";footer.text="按住 F2 选择 · 松开确认 · Esc 取消";footer.raycastTarget=false;
     footer.rectTransform.localPosition=___mCurSelectedNameTxt.rectTransform.localPosition-Vector3.up*(radius+150);footer.rectTransform.sizeDelta=new Vector2(900,60);
    }
    return false;
   }
  }
  [HarmonyPatch(typeof(UIExpressionView),"RefreshAvailability")]
  static class Availability {static bool Prefix(UIExpressionView __instance)=>!Owns(__instance);}
  [HarmonyPatch(typeof(UIExpressionView),"UpdateSelection")]
  static class Selection {
   static bool Prefix(UIExpressionView __instance,List<ExpressionItem> ___mExpressionItems){
    if(!Owns(__instance))return true;
    var canvas=__instance.GetComponent<Canvas>();var camera=canvas.renderMode==RenderMode.ScreenSpaceOverlay?null:canvas.worldCamera;
    var active=___mExpressionItems.Take(4).ToArray();
    Vector2 Center(ExpressionItem item){var rect=(RectTransform)item.transform;return RectTransformUtility.WorldToScreenPoint(camera,rect.TransformPoint(rect.rect.center));}
    var center=active.Aggregate(Vector2.zero,(sum,item)=>sum+Center(item))/active.Length;
    var direction=(Vector2)Input.mousePosition-center;
    var selected=direction.sqrMagnitude<35*35?null:active.OrderByDescending(item=>Vector2.Dot(direction.normalized,(Center(item)-center).normalized)).First();
    AccessTools.Method(typeof(UIExpressionView),"SelectItem").Invoke(__instance,new object[]{selected});return false;
   }
  }
  [HarmonyPatch(typeof(UIExpressionView),"SelectItem")]
  static class Label {
   static void Postfix(UIExpressionView __instance,ExpressionItem item,List<ExpressionItem> ___mExpressionItems,Text ___mCurSelectedNameTxt){
    if(!Owns(__instance)||___mCurSelectedNameTxt==null)return;
    int index=___mExpressionItems.IndexOf(item);___mCurSelectedNameTxt.text=index>=0&&index<4?Names[index]:"当前："+Names[Selected];
   }
  }
  [HarmonyPatch(typeof(UIExpressionView),"ConfirmSelectionAndClose")]
  static class Confirm {
   static bool Prefix(UIExpressionView __instance,ExpressionItem ___mSelectedItem,List<ExpressionItem> ___mExpressionItems){
    if(!Owns(__instance))return true;
    int index=___mExpressionItems.IndexOf(___mSelectedItem);
    if(index>=0&&index<4){Select((byte)index);ParryRuntime.Notify("格挡手势："+Names[index]);}
    __instance.CloseWindow();return false;
   }
  }
  [HarmonyPatch(typeof(UIExpressionView),"OnPassive")]
  static class Passive {
   static void Postfix(UIExpressionView __instance,List<ExpressionItem> ___mExpressionItems,Button ___mNextPageBtn){
    if(!owned.TryGetValue(__instance,out var state))return;
    for(int i=0;i<___mExpressionItems.Count;i++)___mExpressionItems[i].transform.localPosition=state.positions[i];
    if(___mNextPageBtn!=null)___mNextPageBtn.gameObject.SetActive(state.nextVisible);
    if(state.hint!=null)UnityEngine.Object.Destroy(state.hint);
    if(state.footer!=null)UnityEngine.Object.Destroy(state.footer);
    owned.Remove(__instance);if(view==__instance){view=null;Close(false);}
   }
  }
  [HarmonyPatch(typeof(InputComponent),"HandleExpressionInput")]
  static class NativeKey {static bool Prefix()=>!IsChoosing;}
 }
}
