using HarmonyLib;
using Mirror;
using UnityEngine;

namespace AttentiveClass
{
    [HarmonyPatch(typeof(LevelInteractionSetting), "get_blackboardHoldTime")]
    internal static class WritingDurationPatch
    {
        static void Postfix(ref float __result)
        {
            var mod = ClassroomMod.Instance;
            if (ClassroomMod.InLesson && mod?.CurrentWord != null)
                __result = mod.Settings.writingSeconds;
        }
    }

    [HarmonyPatch(typeof(RoomSettingsMessageHandler), "OnRoomRuleSettingsResponse")]
    internal static class HostManifestPatch
    {
        static void Postfix(RoomRuleSettings_S2C response)
        {
            if (!NetworkServer.active && response.NetworkModManifest != null)
                ClassroomMod.Instance?.InspectHostManifest(response.NetworkModManifest);
        }
    }

    [HarmonyPatch(typeof(SkillMessageHandler), nameof(SkillMessageHandler.RegisterServerMessageHandlers))]
    internal static class ServerRegistrationPatch { static void Postfix() => ClassNetwork.RegisterServer(); }

    [HarmonyPatch(typeof(SkillMessageHandler), nameof(SkillMessageHandler.RegisterClientMessageHandlers))]
    internal static class ClientRegistrationPatch { static void Postfix() => ClassNetwork.RegisterClient(); }

    [HarmonyPatch(typeof(BlackBoardComponent), "SetUsing")]
    internal static class WritingStartPatch
    {
        static bool Prefix(bool use) => !use || !(ClassroomMod.Instance?.Asking(ClassroomMod.Local?.UID ?? 0) ?? false);
    }

    [HarmonyPatch(typeof(BlackBoardComponent), nameof(BlackBoardComponent.Interect))]
    internal static class WritingInteractionPatch
    {
        static bool Prefix(eClickType eClickType)
        {
            if (eClickType == global::eClickType.Release || !(ClassroomMod.Instance?.Asking(ClassroomMod.Local?.UID ?? 0) ?? false)) return true;
            ClassroomMod.Instance.Notify("提问期间无法写板书恢复体力"); return false;
        }
    }

    [HarmonyPatch(typeof(BlackBoardComponent), "TryApplyWriting")]
    internal static class WritingAuthorityPatch
    {
        static bool Prefix(Unit teacher, BlackboardWritingRequest_C2S request, ref bool __result)
        {
            if (!request.writing || teacher == null || !(ClassroomMod.Instance?.ServerAsking(teacher.UID) ?? false)) return true;
            __result = false; return false;
        }

        static void Postfix(BlackBoardComponent __instance, Unit teacher, BlackboardWritingRequest_C2S request, bool __result)
        {
            if (__result && teacher != null)
                ClassroomMod.Instance?.RecordWriting(teacher.UID, __instance.owner.UID, request.session, request.progress);
        }
    }

    [HarmonyPatch(typeof(BlackBoardComponent), nameof(BlackBoardComponent.OnUpdate))]
    internal static class WritingRecoveryPatch
    {
        private static readonly System.Reflection.MethodInfo recoveryMultiplier =
            AccessTools.Method(AccessTools.TypeByName("LevelBalanceConfig"), "GetBlackboardRecoveryRateMultiplier", new[] { typeof(Unit) });
        private static float Multiplier(Unit teacher) => recoveryMultiplier != null ? (float)recoveryMultiplier.Invoke(null, new object[] { teacher }) : 1f;

        static void Prefix(BlackBoardComponent __instance, float iDt, SprintEnergyAccumulator ___recoveryAccumulator, Unit ___usingTeacher)
        {
            if (__instance.isUsing && (ClassroomMod.Instance?.Asking(ClassroomMod.Local?.UID ?? 0) ?? false))
                AccessTools.Method(typeof(BlackBoardComponent), "SetUsing").Invoke(__instance, new object[] { false });
            if (!__instance.isUsing || __instance.coolDown > 0 || !ClassroomMod.InLesson || ClassroomMod.Instance?.CurrentWord == null) return;
            // The native update already recovers energy for time spent before writing completes.
            float extra = Mathf.Clamp(iDt - Mathf.Max(0, ConfigManager.LevelInteractionSetting.blackboardHoldTime - __instance.useTimeCount), 0, iDt);
            ___recoveryAccumulator.Accumulate(extra, StudentNumBalanceConfig.GetBlackboardEnergyRecoveryPerTick() * Mathf.Clamp(ConfigManager.LevelInteractionSetting.blackboardEnergyTicksPerSecond, 1, 60) * Multiplier(___usingTeacher));
        }
    }

    [HarmonyPatch(typeof(BlackBoardComponent), nameof(BlackBoardComponent.UseSuccess))]
    internal static class ContinuousWritingPatch
    {
        static bool Prefix(BlackBoardComponent __instance)
        {
            if (!ClassroomMod.InLesson || ClassroomMod.Instance?.CurrentWord == null) return true;
            __instance.coolDown = 0;
            MsgCenter.Broadcast(MsgID.OnHoldStateChanged, argument0: true, 1f);
            return false;
        }
    }

    [HarmonyPatch(typeof(BlackBoardComponent), "BeginWriting")]
    internal static class ResumeCompletedWritingPatch
    {
        static void Prefix(float ___writingProgress, out bool __state) => __state = ___writingProgress >= 1f;
        static void Postfix(BlackBoardComponent __instance, bool __state, ref float ___writingProgress,
            ref float ___displayedWritingProgress, ref float ___writingProgressAtPress)
        {
            if (!__state || !ClassroomMod.InLesson || ClassroomMod.Instance?.CurrentWord == null) return;
            ___writingProgress = ___displayedWritingProgress = ___writingProgressAtPress = 1f;
            __instance.config?.ShowWriting(1, 1);
            AccessTools.Method(typeof(BlackBoardComponent), "SendWritingProgress").Invoke(__instance, new object[] { true, false });
        }
    }

    [HarmonyPatch(typeof(BlackboardConfig), nameof(BlackboardConfig.ShowWriting))]
    internal static class BoardDisplayPatch
    {
        static void Prefix(BlackboardConfig __instance, ref float progress, ref float opacity, out object __state)
        {
            __state = null;
            BoardVisual.BeforeShow(__instance, ref progress, ref opacity);
            __state = BoardVisual.BeginLevelOverride(__instance);
        }
        static void Finalizer(BlackboardConfig __instance, object __state) => BoardVisual.EndLevelOverride(__instance, __state);
    }

    [HarmonyPatch(typeof(UIQuestionView), nameof(UIQuestionView.SelectAnswer))]
    internal static class AnswerSelectionPatch
    {
        static bool Prefix(UIQuestionView __instance, int index)
        {
            var ui = ClassroomMod.Instance?.QuizUi;
            if (ui?.Owns(__instance) != true) return true;
            ui.Choose(index); return false;
        }
    }

    // The native answer prefab already has a Button. During quiz creation, let
    // that button own selection and restore the label flag for pooled windows.
    [HarmonyPatch(typeof(UILableCtrl), "Initialize")]
    internal static class AnswerButtonPatch
    {
        static void Prefix(UILableCtrl __instance, out bool __state)
        {
            __state = __instance is UIAnswerItem && __instance.m_CanSelect &&
                ClassroomMod.Instance?.QuizUi?.IsOpening == true &&
                __instance.GetComponent<UnityEngine.UI.Button>() != null;
            if (__state) __instance.m_CanSelect = false;
        }

        static void Finalizer(UILableCtrl __instance, bool __state)
        {
            if (__state) __instance.m_CanSelect = true;
        }
    }

    // Both Back and Submit call FinishQuestion, which sends a native answer.
    [HarmonyPatch(typeof(UIQuestionView), "FinishQuestion")]
    internal static class AnswerSubmitPatch
    {
        static bool Prefix(UIQuestionView __instance) => ClassroomMod.Instance?.QuizUi?.Owns(__instance) != true;
    }
}
