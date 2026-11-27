using Mirror;
using UnityEngine;

namespace SoulsAgain {
 public struct ParryEnergy : NetworkMessage { public ulong student; public double value,regenFrom; }
 public struct ParryHello : NetworkMessage { public string version; }
 public struct ParrySettingsMessage : NetworkMessage { public ParrySettings settings; }
 public struct ParryInput : NetworkMessage { public uint sequence; public bool held; public double time; public Vector3 forward; public byte gesture,sharedVoice; }
 public struct ParryEvent : NetworkMessage { public byte kind; public ulong student; public bool held; public byte attack; public byte gesture,sharedVoice; }
 // Mirror frames each message separately. Vanilla reads the normal manifest and ignores the optional trailer.
 [HarmonyLib.HarmonyPatch(typeof(RoomRuleSettingsSerialization),nameof(RoomRuleSettingsSerialization.WriteRoomRuleSettings))]
 static class RoomCapabilityWriter {
  internal const uint Tag=0x59525250;
  static readonly System.Version version=System.Version.Parse(ParryNetwork.Version);
  internal static readonly uint Revision=(uint)(version.Major<<16 | version.Minor<<8 | version.Build);
  static void Postfix(NetworkWriter writer,RoomRuleSettings_S2C response){
   if(NetworkServer.active&&response.NetworkModManifest!=null&&writer.Position+10<=NetworkMessages.MaxMessageSize(Channels.Reliable)){
    writer.WriteUInt(Tag);writer.WriteUInt(Revision);
   }
  }
 }
 [HarmonyLib.HarmonyPatch(typeof(RoomRuleSettingsSerialization),nameof(RoomRuleSettingsSerialization.ReadRoomRuleSettings))]
 static class RoomCapabilityReader {
  static void Postfix(NetworkReader reader,RoomRuleSettings_S2C __result){
   if(!NetworkServer.active&&__result.NetworkModManifest!=null&&reader.Remaining==8){
    int position=reader.Position;
    bool matches=reader.ReadUInt()==RoomCapabilityWriter.Tag&&reader.ReadUInt()==RoomCapabilityWriter.Revision;
    reader.Position=position;
    if(matches)ParryRuntime.Instance?.AdvertisedByCurrentHost();
   }
  }
 }
 public static class ParryNetwork {
  public const string Version="1.3.4", LobbyKey="soulsagain.parry";
  public static void Initialize() {
   Writer<ParrySettingsMessage>.write=(w,m)=>{var s=m.settings;w.WriteDouble(s.perfectWindow);w.WriteDouble(s.rearmSeconds);w.WriteFloat(s.guardSpeedMultiplier);w.WriteFloat(s.failedSpeedMultiplier);w.WriteDouble(s.failedSlowSeconds);w.WriteDouble(s.releaseRecoverySeconds);w.WriteDouble(s.perfectRecoverySeconds);w.WriteFloat(s.teacherStunSeconds);w.WriteBool(s.reflectAttacks);w.WriteBool(s.staminaEnabled);w.WriteInt(s.staminaMaximum);};
   Reader<ParrySettingsMessage>.read=r=>new ParrySettingsMessage{settings=new ParrySettings{perfectWindow=r.ReadDouble(),rearmSeconds=r.ReadDouble(),guardSpeedMultiplier=r.ReadFloat(),failedSpeedMultiplier=r.ReadFloat(),failedSlowSeconds=r.ReadDouble(),releaseRecoverySeconds=r.ReadDouble(),perfectRecoverySeconds=r.ReadDouble(),teacherStunSeconds=r.ReadFloat(),reflectAttacks=r.ReadBool(),staminaEnabled=r.ReadBool(),staminaMaximum=r.ReadInt()}};
   Writer<ParryEnergy>.write=(w,m)=>{w.WriteULong(m.student);w.WriteDouble(m.value);w.WriteDouble(m.regenFrom);};
   Reader<ParryEnergy>.read=r=>new ParryEnergy{student=r.ReadULong(),value=r.ReadDouble(),regenFrom=r.ReadDouble()};
   Writer<ParryReturn>.write=(w,m)=>{w.WriteUInt(m.id);w.WriteByte(m.kind);w.WriteULong(m.student);w.WriteVector3(m.origin);w.WriteVector3(m.direction);w.WriteBool(m.ended);};
   Reader<ParryReturn>.read=r=>new ParryReturn{id=r.ReadUInt(),kind=r.ReadByte(),student=r.ReadULong(),origin=r.ReadVector3(),direction=r.ReadVector3(),ended=r.ReadBool()};
   Writer<ParryHello>.write=(w,m)=>w.WriteString(m.version);
   Reader<ParryHello>.read=r=>new ParryHello{version=r.ReadString()};
   Writer<ParryInput>.write=(w,m)=>{w.WriteUInt(m.sequence);w.WriteBool(m.held);w.WriteDouble(m.time);w.WriteVector3(m.forward);w.WriteByte(m.gesture);w.WriteByte(m.sharedVoice);};
   Reader<ParryInput>.read=r=>new ParryInput{sequence=r.ReadUInt(),held=r.ReadBool(),time=r.ReadDouble(),forward=r.ReadVector3(),gesture=r.ReadByte(),sharedVoice=r.ReadByte()};
   Writer<ParryEvent>.write=(w,m)=>{w.WriteByte(m.kind);w.WriteULong(m.student);w.WriteBool(m.held);w.WriteByte(m.attack);w.WriteByte(m.gesture);w.WriteByte(m.sharedVoice);};
   Reader<ParryEvent>.read=r=>new ParryEvent{kind=r.ReadByte(),student=r.ReadULong(),held=r.ReadBool(),attack=r.ReadByte(),gesture=r.ReadByte(),sharedVoice=r.ReadByte()};
  }
  public static void RegisterServer() {
   NetworkServer.ReplaceHandler<ParryHello>((c,m)=>ParryRuntime.Instance?.Hello(c,m));
   NetworkServer.ReplaceHandler<ParryInput>((c,m)=>ParryRuntime.Instance?.Input(c,m));
  }
  public static void RegisterClient(){NetworkClient.ReplaceHandler<ParryEnergy>(m=>{if(!NetworkServer.active)ParryRuntime.Instance?.ApplyEnergy(m);});NetworkClient.ReplaceHandler<ParrySettingsMessage>(m=>{if(!NetworkServer.active)ParryRuntime.Instance?.ApplySettings(m.settings);});NetworkClient.ReplaceHandler<ParryEvent>(m=> {if(!NetworkServer.active)ParryRuntime.Instance?.Apply(m);});NetworkClient.ReplaceHandler<ParryReturn>(m=>{if(!NetworkServer.active)ParryRuntime.Instance?.Returns?.Apply(m);});}
 }
}
