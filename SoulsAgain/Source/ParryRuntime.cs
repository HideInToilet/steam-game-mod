using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using Newtonsoft.Json;
using HarmonyLib;
using Mirror;
using Steamworks;
using UnityEngine;
using Unity.Sync.Relay.Transport.Mirror;
using WorstClassEver.ModAPI;

namespace SoulsAgain {
 public sealed class Entry:IMod {
  public void OnLoad(ModContext ctx) {
   if(ParryRuntime.Instance!=null)return;
   ParryNetwork.Initialize();
   var go=new GameObject("SoulsAgain");UnityEngine.Object.DontDestroyOnLoad(go);
   go.AddComponent<ParryRuntime>().Initialize(ctx);
   new Harmony("soulsagain.parry").PatchAll(typeof(Entry).Assembly);
   ParryNetwork.RegisterServer();ParryNetwork.RegisterClient();
   var hotkey=ParryRuntime.Instance.Hotkey.Current;
   ctx.Log("又是类魂？"+ParryNetwork.Version+" 已加载：右键精确格挡，"+(hotkey==KeyCode.None?"Esc 菜单设置":hotkey+" / Esc 菜单设置")+"，公开房需全员启用同版模组。");
  }
 }
 public sealed class ParryRuntime:MonoBehaviour {
  public static ParryRuntime Instance;
  public static Unit Local=>MonoSingletonT<UnitManager>.IsSingletonActive()?MonoSingletonT<UnitManager>.Instance.localPlayer:null;
  public static Unit Find(ulong id)=>MonoSingletonT<UnitManager>.IsSingletonActive()?MonoSingletonT<UnitManager>.Instance.GetUnitByUID(id):null;
  public static double Now=>NetworkTime.time;
  NetworkConnectionToServer grantedBy,settingsFrom,advertisedBy,sessionConnection;
  bool roomAllowed;
  public bool HostReady=>NetworkClient.isConnected&&grantedBy!=null&&ReferenceEquals(grantedBy,NetworkClient.connection);
  readonly Dictionary<ulong,StaminaPool> stamina=new Dictionary<ulong,StaminaPool>();
  public ParrySettings Settings {get;private set;}=new ParrySettings();
  ParrySettings localSettings=new ParrySettings();
  string configPath;
  public SettingsHotkey Hotkey {get;private set;}
  public NativeParrySettingsUi SettingsUi {get;private set;}
  public SuccessAudio SuccessAudio {get;private set;}
  public bool CanEditSettings=>ParrySettings.MayEdit(NetworkServer.active,NetworkClient.isConnected);
  public readonly Dictionary<ulong,GuardState> Guards=new Dictionary<ulong,GuardState>();
  readonly Dictionary<ulong,Vector3> facing=new Dictionary<ulong,Vector3>();
  readonly Dictionary<int,NetworkConnectionToClient> peers=new Dictionary<int,NetworkConnectionToClient>();
  readonly HashSet<ulong> failed=new HashSet<ulong>();
  readonly Dictionary<ulong,double> slows=new Dictionary<ulong,double>();
  readonly HashSet<ulong> holding=new HashSet<ulong>();
  readonly Dictionary<ulong,double> guardUntil=new Dictionary<ulong,double>();
  public ParryPresentation Presentation;
  readonly Dictionary<ulong,byte> sharedVoices=new Dictionary<ulong,byte>();
  readonly Dictionary<ulong,byte> gestures=new Dictionary<ulong,byte>();
  public byte GestureFor(ulong id)=>gestures.TryGetValue(id,out var gesture)?gesture:(byte)0;
  bool wasConnected,wasServer,pressed;
  ulong lastLocal;
  uint inputSequence;
  double nextDiscovery,nextHeartbeat,lastHello,nextPublish,nextDiagnostic;
  string lastDiscoveryStatus;
  double connectedAt;
  bool missingHostNotice;
  double Clock=>Time.unscaledTimeAsDouble;
  void Status(string value){if(lastDiscoveryStatus==value)return;lastDiscoveryStatus=value;Debug.Log("[SoulsAgain] "+value);}
  public static ulong AttackTeacher;
  public static byte AttackVisual=1;
  public ReturnProjectiles Returns;
  public bool Enabled=>NetworkServer.active?RoomAllowsParry():HostReady;
  bool RoomAllowsParry(){
   if(!MonoSingletonT<RoomManager>.IsSingletonActive()||MonoSingletonT<RoomManager>.Instance.CurrentRoom==null||!MonoSingletonT<NetManager>.IsSingletonActive())return false;
   if(MonoSingletonT<NetManager>.Instance.IsPrivateRoom)return true;
   foreach(var pair in NetworkServer.connections){
    if(pair.Value==NetworkServer.localConnection)continue;
    if(!peers.TryGetValue(pair.Key,out var peer)||!ReferenceEquals(peer,pair.Value))return false;
   }
   return true;
  }
  void RefreshRoomAccess(){
   bool allowed=RoomAllowsParry();
   if(roomAllowed==allowed)return;
   roomAllowed=allowed;
   if(!allowed)ClearGameplay();
   foreach(var peer in peers.Values)if(IsCurrent(peer))SendAccess(peer);
  }
  static bool IsCurrent(NetworkConnectionToClient peer)=>peer!=null&&peer!=NetworkServer.localConnection&&NetworkServer.connections.TryGetValue(peer.connectionId,out var live)&&ReferenceEquals(peer,live);
  void SendAccess(NetworkConnectionToClient peer)=>peer.Send(new ParryEvent{kind=roomAllowed?(byte)0:(byte)5});
  void TrackClientSession(){
   if(NetworkServer.active||!NetworkClient.isConnected)return;
   var current=NetworkClient.connection;
   if(sessionConnection!=null&&!ReferenceEquals(current,sessionConnection))ResetSession();
   sessionConnection=current;
  }
  public void AdvertisedByCurrentHost(){if(!NetworkServer.active&&NetworkClient.isConnected){TrackClientSession();advertisedBy=NetworkClient.connection;nextDiscovery=0;}}
  StaminaPool Pool(ulong id)=>stamina.TryGetValue(id,out var pool)?pool:new StaminaPool(Settings.staminaMaximum,Now);
  public double AvailableStamina(ulong id)=>Pool(id).Available(Now,Settings.staminaMaximum);
  public void ApplyEnergy(ParryEnergy m){
   if(Enabled&&Settings.staminaEnabled&&m.student!=0&&!double.IsNaN(m.value)&&m.value>=0&&m.value<=Settings.staminaMaximum&&!double.IsNaN(m.regenFrom)&&!double.IsInfinity(m.regenFrom))stamina[m.student]=new StaminaPool(m.value,m.regenFrom);
  }
  void SyncEnergy(NetworkConnectionToClient peer,ulong id){
   if(id==0||!IsCurrent(peer)||!stamina.TryGetValue(id,out var pool))return;
   peer.Send(new ParryEnergy{student=id,value=pool.Value,regenFrom=pool.RegenFrom});
  }
  public static bool Eligible(Unit u)=>u!=null&&u.isActived&&u.IsStudent&&!u.IsDead&&!u.IsStun&&!u.IsBeControlled()&&!(u.GetComponent<InputComponent>()?.IsControlLocked??false);
  public void Initialize(ModContext ctx) {
   Instance=this;Directory.CreateDirectory(ctx.ConfigDirectory);configPath=Path.Combine(ctx.ConfigDirectory,"settings.json");
   try{if(File.Exists(configPath))Settings=JsonConvert.DeserializeObject<ParrySettings>(File.ReadAllText(configPath))??throw new InvalidDataException("设置不能为空");Settings.Validate();}
   catch(Exception e){Debug.LogWarning("[SoulsAgain] 无法读取设置，使用默认值，原文件保留："+e.Message);Settings=new ParrySettings();}
   localSettings=Settings.Copy();if(!File.Exists(configPath))WriteSettings(configPath,Settings);
   SuccessAudio=gameObject.AddComponent<SuccessAudio>();SuccessAudio.Initialize(ctx.ConfigDirectory,ctx.ModDirectory);
   Hotkey=new SettingsHotkey(ctx.ConfigDirectory);
   SettingsUi=new NativeParrySettingsUi(this);
   Presentation=gameObject.AddComponent<ParryPresentation>();Presentation.Initialize(ctx.ModDirectory);Returns=gameObject.AddComponent<ReturnProjectiles>();gameObject.AddComponent<StaminaHud>();gameObject.AddComponent<GestureMenu>();
  }
  public static void WriteSettings(string path,object value){
   File.WriteAllText(path+".tmp",JsonConvert.SerializeObject(value,Formatting.Indented));
   if(File.Exists(path))File.Replace(path+".tmp",path,null);else File.Move(path+".tmp",path);
  }
  public bool SaveSettings(ParrySettings proposed){
   if(!CanEditSettings){Notify("招架规则由房主调整");return false;}
   try{
    var next=proposed.Copy();next.Validate();
    if(JsonConvert.SerializeObject(next)==JsonConvert.SerializeObject(Settings))return true;
    var old=Settings;
    var sameCombat=old.Copy();sameCombat.staminaEnabled=next.staminaEnabled;sameCombat.staminaMaximum=next.staminaMaximum;
    bool combatChanged=JsonConvert.SerializeObject(sameCombat)!=JsonConvert.SerializeObject(next);
    if(combatChanged&&(holding.Count>0||failed.Count>0||slows.Values.Any(t=>t>Now)||guardUntil.Values.Any(t=>t>Now)||Guards.Values.Any(g=>g.Held||Now<g.RearmAt||Now<g.PressedAt+GuardState.AttemptDuration)||Returns.ActiveCount>0||
       (MonoSingletonT<UnitManager>.IsSingletonActive()&&MonoSingletonT<UnitManager>.Instance.unitsDict.Values.Any(u=>u!=null&&u.IsTeacher&&u.GetComponent<TeacherStunComponent>()?.IsStunned==true)))){
     Notify("请等本次招架和眩晕结束后再修改规则");return false;
    }
    WriteSettings(configPath,next);localSettings=next.Copy();Settings=next;
    if(combatChanged){Guards.Clear();facing.Clear();}
    if(!next.staminaEnabled||!old.staminaEnabled)stamina.Clear();
    else if(old.staminaMaximum!=next.staminaMaximum)
     foreach(var id in stamina.Keys.ToArray())stamina[id]=stamina[id].Resize(Now,old.staminaMaximum,next.staminaMaximum);
    foreach(var peer in peers.Values)if(IsCurrent(peer)){peer.Send(new ParrySettingsMessage{settings=Settings});if(next.staminaEnabled)SyncEnergy(peer,Sender(peer));}
    Notify("招架设置已保存并同步");return true;
   }catch(Exception e){Debug.LogWarning("[SoulsAgain] 保存设置失败："+e);Notify("设置未保存："+e.Message);return false;}
  }
  public void ApplySettings(ParrySettings received){
   if(NetworkServer.active)return;
   TrackClientSession();
   try{var next=received?.Copy()??throw new ArgumentException("房主设置为空");next.Validate();if(!next.staminaEnabled||next.staminaMaximum!=Settings.staminaMaximum)stamina.Clear();Settings=next;settingsFrom=NetworkClient.connection;SettingsUi?.RefreshFromHost();}
   catch(Exception e){Debug.LogWarning("[SoulsAgain] 忽略无效房主设置："+e.Message);}
  }
  // The game routes a seated page turn before item input, even outside drawing mode.
  static readonly Func<TableConfig,DoodleBoardComponent> drawingBoard =
   (Func<TableConfig,DoodleBoardComponent>)AccessTools.PropertyGetter(typeof(TableConfig),"DrawingBoard")?.CreateDelegate(typeof(Func<TableConfig,DoodleBoardComponent>));
  static readonly Func<DoodleBoardComponent,Unit,bool> canInteract =
   (Func<DoodleBoardComponent,Unit,bool>)AccessTools.Method(typeof(DoodleBoardComponent),"CanInteract",new[]{typeof(Unit)})?.CreateDelegate(typeof(Func<DoodleBoardComponent,Unit,bool>));
  internal static bool CanTurnPage(Unit student) {
   if(!student.IsSitting)return false;
   var table=student.currentSitUnit?.GetComponent<ChairComponent>()?.config;
   var board=table==null?null:drawingBoard?.Invoke(table);
   return board!=null && canInteract?.Invoke(board,student)==true;
  }
  void Update() {
   bool connected=NetworkClient.isConnected || NetworkServer.active;
   if((wasConnected&&!connected)||wasServer!=NetworkServer.active){ResetSession();}
   if(connected&&!wasConnected)connectedAt=Clock;
   wasConnected=connected;wasServer=NetworkServer.active;
   TrackClientSession();SettingsUi?.Tick();
   if(!connected)return;
   if(NetworkServer.active)RefreshRoomAccess();
   if(Clock>=nextDiscovery){nextDiscovery=Clock+1;Discover();}
   var local=Local;
   if(local==null)return;
   if(lastLocal!=local.UID){pressed=false;inputSequence=0;lastLocal=local.UID;}
   bool can=Enabled&&!GestureMenu.IsChoosing&&SettingsUi?.IsOpen!=true&&Eligible(local)&&Cursor.lockState==CursorLockMode.Locked&&MonoSingletonT<InputManager>.Instance.CanUseItemInput;
   if(can && UnityEngine.Input.GetMouseButtonDown(1) && !pressed && !CanTurnPage(local)){pressed=true;SendInput(true);}
   if(pressed && (!can || !UnityEngine.Input.GetMouseButton(1))){pressed=false;SendInput(false);}
   if(pressed&&Now>=nextHeartbeat){nextHeartbeat=Now+.5;SendInput(true);}
   if(NetworkServer.active) {
    foreach(var key in peers.Keys.ToArray()) if(!NetworkServer.connections.TryGetValue(key,out var c)||c!=peers[key])peers.Remove(key);
    foreach(var pair in Guards) if(!Eligible(Find(pair.Key))||Now-pair.Value.LastReceived>1.5){if(holding.Contains(pair.Key))Broadcast(new ParryEvent{kind=1,student=pair.Key,held=false});pair.Value.Cancel();}
   }
  }
  void Discover() {
   string advertised=null;
   string route=GameRoot.Inst.NetworkType.ToString();
   if(Transport.active is RelayTransportMirror relay&&relay.Room!=null){
    var room=relay.Room;advertised=ParryCapability.Read(room.CustomProperties,room.MasterClientID);
    if(NetworkServer.active&&relay.Player!=null&&room.MasterClientID==relay.Player.TransportId&&room.MasterClientID!=0){
     if(advertised!=ParryNetwork.Version&&Clock>=nextPublish){
      nextPublish=Clock+5;
      try{relay.UpdateRoomCustomProperties(ParryCapability.Publish(room.CustomProperties,ParryNetwork.Version,room.MasterClientID));Status("Publishing host capability via "+route);}
      catch(Exception e){Debug.LogWarning("[SoulsAgain] room capability publication failed: "+e.Message);}
     }else if(advertised==ParryNetwork.Version)Status("Host capability confirmed via "+route+" version="+advertised);
     return;
    }
   }else if(GameRoot.Inst.NetworkType==ENetworkType.Steam&&SteamManager.Initialized&&MonoSingletonT<SteamLobbyManager>.IsSingletonActive()){
    var lobby=MonoSingletonT<SteamLobbyManager>.Instance.LobbyID;
    if(lobby.IsValid()){
     advertised=SteamMatchmaking.GetLobbyData(lobby,ParryNetwork.LobbyKey);
     if(NetworkServer.active&&SteamMatchmaking.GetLobbyOwner(lobby)==SteamUser.GetSteamID()){
      if(advertised!=ParryNetwork.Version)SteamMatchmaking.SetLobbyData(lobby,ParryNetwork.LobbyKey,ParryNetwork.Version);
      Status("Host capability published via Steam version="+ParryNetwork.Version);return;
     }
    }
   }
   if(NetworkServer.active)return;
   if(advertised==ParryNetwork.Version||(advertisedBy!=null&&ReferenceEquals(advertisedBy,NetworkClient.connection))){
    if(NetworkClient.ready&&Clock-lastHello>=(HostReady?10:2)){
     lastHello=Clock;NetworkClient.Send(new ParryHello{version=ParryNetwork.Version});Status("Checking host capability via "+route+" version="+advertised);
    }
   }else{
    Status("Waiting for compatible host via "+route+" advertised="+(advertised??"none"));
    if(!missingHostNotice&&Local!=null&&MonoSingletonT<NetManager>.Instance.IsPrivateRoom&&Clock-connectedAt>8){
     missingHostNotice=true;
     Notify(string.IsNullOrEmpty(advertised)?"又是类魂？尚未识别房主模组，请确认房主已更新并启用":"又是类魂？版本不一致，请和房主一起更新到 "+ParryNetwork.Version);
    }
   }
  }
  ulong Sender(NetworkConnectionToClient c)=>c==null||c==NetworkServer.localConnection?Local?.UID??0:MonoSingletonT<RoomManager>.Instance.GetPlayerUIDByConnection(c);
  public void Hello(NetworkConnectionToClient c,ParryHello m) {
   if(!NetworkServer.active||!IsCurrent(c)||m.version!=ParryNetwork.Version)return;
   bool first=!peers.TryGetValue(c.connectionId,out var previous)||previous!=c;
   peers[c.connectionId]=c;c.Send(new ParrySettingsMessage{settings=Settings});
   bool wasAllowed=roomAllowed;RefreshRoomAccess();if(wasAllowed==roomAllowed)SendAccess(c);
   if(roomAllowed&&Settings.staminaEnabled)SyncEnergy(c,Sender(c));
   if(first){Debug.Log("[SoulsAgain] Peer ready connection="+c.connectionId+" version="+m.version);if(roomAllowed)foreach(var id in holding)c.Send(new ParryEvent{kind=1,student=id,held=true,gesture=GestureFor(id)});}
  }
  public void SendInput(bool held) {
   if(!Enabled||Local==null)return;
   var camera=MonoSingletonT<SceneManager>.IsSingletonActive()?MonoSingletonT<SceneManager>.Instance.MainCamera:null;
   var msg=new ParryInput{sequence=++inputSequence,held=held,time=NetworkTime.predictedTime,gesture=GestureMenu.Selected,sharedVoice=SuccessAudio.SharedVoice(),forward=camera!=null?camera.transform.forward:Local.transform.forward};
   if(NetworkServer.active)Input(NetworkServer.localConnection,msg);else if(HostReady)NetworkClient.Send(msg);
   if(!NetworkServer.active&&!Settings.staminaEnabled)Apply(new ParryEvent{kind=1,student=Local.UID,held=held,gesture=GestureMenu.Selected});
  }
  public void Input(NetworkConnectionToClient c,ParryInput m) {
   if(!NetworkServer.active || !Enabled || (c!=null&&c!=NetworkServer.localConnection&&(!peers.TryGetValue(c.connectionId,out var peer)||peer!=c)))return;
   if(!GestureMenu.Valid(m.gesture))return;
   ulong id=Sender(c);var u=Find(id);
   if(!Eligible(u)){if(Guards.TryGetValue(id,out var old))old.Cancel();return;}
   if(!Guards.TryGetValue(id,out var state))Guards[id]=state=new GuardState(Settings);
   if(float.IsNaN(m.forward.sqrMagnitude)||float.IsInfinity(m.forward.sqrMagnitude)||m.forward.sqrMagnitude<.5f||m.forward.sqrMagnitude>1.5f)return;
   double now=Now,previousPress=state.PressedAt;
   var pool=Pool(id);
   bool canPay=!Settings.staminaEnabled||pool.Available(now,Settings.staminaMaximum)>=StaminaPool.Cost;
   bool accepted=state.Receive(m.sequence,m.held,m.time,now,canPay);
   if(Settings.staminaEnabled&&accepted&&state.PressedAt!=previousPress){
    stamina[id]=pool.Spend(now,Settings.staminaMaximum);SyncEnergy(c,id);
   }
   if(!m.held&&!holding.Contains(id))return;
   facing[id]=m.forward.normalized;
   if(accepted){if(m.held)sharedVoices[id]=SoulsAgain.SuccessAudio.ValidSharedVoice(m.sharedVoice)?m.sharedVoice:(byte)0;Broadcast(new ParryEvent{kind=1,student=id,held=m.held,gesture=m.gesture});if(m.held)Debug.Log("[SoulsAgain] Guard accepted student="+id+" ageMs="+Math.Round((Now-m.time)*1000));}
   else if(m.sequence>state.Sequence&&Clock>=nextDiagnostic){nextDiagnostic=Clock+3;Debug.LogWarning("[SoulsAgain] Guard rejected student="+id+" ageMs="+Math.Round((Now-m.time)*1000));}
  }
  public bool Intercept(Unit student,EStunType attack) {
   if(!NetworkServer.active||!Enabled||!Eligible(student)||(attack!=EStunType.Chalk&&attack!=EStunType.Sword)||!Guards.TryGetValue(student.UID,out var guard))return false;
   var teacher=Find(AttackTeacher);
   if(teacher==null||!teacher.IsTeacher)return false;
   var direction=teacher.Position-student.Position;direction.y=0;
   var forward=facing.TryGetValue(student.UID,out var value)?value:student.transform.forward;forward.y=0;
   bool faces=direction.sqrMagnitude<.01f||Vector3.Dot(forward.normalized,direction.normalized)>=.0f;
   var outcome=guard.Hit(Now,faces);
   if(outcome==GuardOutcome.Perfect){Broadcast(new ParryEvent{kind=2,student=student.UID,attack=(byte)attack,sharedVoice=sharedVoices.TryGetValue(student.UID,out var voice)?voice:(byte)0});Returns.Reflect(student,teacher,attack==EStunType.Chalk?(byte)0:AttackVisual);return true;}
   if(outcome==GuardOutcome.Failed){failed.Add(student.UID);Broadcast(new ParryEvent{kind=3,student=student.UID,attack=(byte)attack});}
   guard.Cancel();return false;
  }
  public void Recovered(Unit student) {
   if(Enabled&&student!=null&&failed.Remove(student.UID)&&student.isActived&&!student.IsDead){slows[student.UID]=Now+Settings.failedSlowSeconds; if(NetworkServer.active)Broadcast(new ParryEvent{kind=4,student=student.UID});}
  }
  public bool Slowed(ulong id)=>Enabled&&slows.TryGetValue(id,out var until)&&Now<until;
  public bool IsHolding(ulong id)=>Enabled&&holding.Contains(id);
  public bool IsGuardSlowed(ulong id)=>Enabled&&(holding.Contains(id)||(guardUntil.TryGetValue(id,out var end)&&Now<end));
  public float MovementMultiplier(ulong id)=>IsGuardSlowed(id)?Settings.guardSpeedMultiplier:Slowed(id)?Settings.failedSpeedMultiplier:1f;
  public void InterruptUnit(ulong id){
   if(Guards.TryGetValue(id,out var guard))guard.Cancel();
   sharedVoices.Remove(id);gestures.Remove(id);facing.Remove(id);failed.Remove(id);slows.Remove(id);holding.Remove(id);guardUntil.Remove(id);Presentation?.Release(id);
  }
  public void ClearUnit(ulong id){stamina.Remove(id);Guards.Remove(id);InterruptUnit(id);}
  public void BroadcastReturn(ParryReturn m){if(!Enabled)return;Returns.Apply(m);foreach(var peer in peers.Values)if(peer!=NetworkServer.localConnection&&peer.isReady)peer.Send(m);}
  void Broadcast(ParryEvent m) {if(!Enabled)return;Apply(m);foreach(var peer in peers.Values)if(peer!=NetworkServer.localConnection&&peer.isReady)peer.Send(m);}
  public void Apply(ParryEvent m) {
   if(m.kind==5){if(grantedBy!=null){grantedBy=null;ClearGameplay();}return;}
   if(m.kind==0){
    if(!HostReady&&settingsFrom!=null&&ReferenceEquals(settingsFrom,NetworkClient.connection)){grantedBy=settingsFrom;Status("Host handshake confirmed");Notify("又是类魂？已启用 · F2 手势 · "+(Hotkey.Current==KeyCode.None?"Esc 菜单设置":Hotkey.Current+" / Esc 设置"));}
    return;
   }
   if(!Enabled)return;
   var u=Find(m.student);
   switch(m.kind){
    case 1:if(m.held){if(!GestureMenu.Valid(m.gesture))return;gestures[m.student]=m.gesture;holding.Add(m.student);Presentation.Pose(u,true,false,0,m.gesture);}else{holding.Remove(m.student);guardUntil[m.student]=Math.Max(guardUntil.TryGetValue(m.student,out var oldEnd)?oldEnd:0,Now+Settings.releaseRecoverySeconds);Presentation.Release(m.student);}break;
    case 2:guardUntil[m.student]=Now+Settings.perfectRecoverySeconds;Presentation.Pose(u,false,true,m.attack,GestureFor(m.student),m.sharedVoice);if(u?.isLocalPlayer==true)Notify("精确格挡！");break;
    case 3:holding.Remove(m.student);guardUntil.Remove(m.student);failed.Add(m.student);Presentation.Failure(u);break;
    case 4:if(!failed.Contains(m.student))slows[m.student]=Now+Settings.failedSlowSeconds;break;
   }
  }
  void ClearGameplay(){
   GestureMenu.Close(false);Returns?.Clear();Guards.Clear();sharedVoices.Clear();gestures.Clear();facing.Clear();failed.Clear();slows.Clear();holding.Clear();guardUntil.Clear();stamina.Clear();pressed=false;Presentation?.Clear();SuccessAudio?.StopPreview();
  }
  public void ResetSession(){
   SettingsUi?.Close();ClearGameplay();roomAllowed=false;sessionConnection=null;grantedBy=null;settingsFrom=null;advertisedBy=null;Settings=localSettings.Copy();peers.Clear();inputSequence=0;lastLocal=0;nextDiscovery=0;nextPublish=0;nextDiagnostic=0;missingHostNotice=false;lastDiscoveryStatus=null;lastHello=double.NegativeInfinity;
  }
  public static void Notify(string text){if(MonoSingletonT<GameNotifyManager>.IsSingletonActive())MonoSingletonT<GameNotifyManager>.Instance.ShowCommonNotify(text,null,1.3f);}
 }
}
