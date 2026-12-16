using Newtonsoft.Json.Utilities;
using R2API;
using R2API.Networking;
using R2API.Networking.Interfaces;
using RoR2;
using RoR2.Audio;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.Pool;

namespace HedgehogUtils.Voicelines
{
    public class VoicelineManager : MonoBehaviour
    {
        public static VoicelineManager instance;
        public static GameObject prefab;

        private bool[] finalBossStartSaid = new bool[23];
        private bool[] finalBossDefeatSaid = new bool[23];

        // Can I do something with stacks to handle conversation voicelines?
        public delegate void GenericGlobalVoicelineEventHandler(List<NetworkedVoiceline> networkedVoicelines);
        public delegate void StageEventHandler(Stage stage, List<NetworkedVoiceline> networkedVoicelines);
        public delegate void BossEventHandler(BodyIndex boss, List<NetworkedVoiceline> networkedVoicelines);
        public delegate void FinalBossEventHandler(FinalBoss finalBoss, List<NetworkedVoiceline> networkedVoicelines);
        public delegate void RankingEventHandler(Ranking ranking, List<NetworkedVoiceline> networkedVoicelines);
        public delegate void RaceEventHandler(Ranking ranking, CharacterBody winner, List<NetworkedVoiceline> networkedVoicelines);

        public static event StageEventHandler OnStageStart;
        public static event BossEventHandler OnBossStart;
        public static event BossEventHandler OnBossDefeated;
        public static event FinalBossEventHandler OnFinalBossStart;
        public static event FinalBossEventHandler OnFinalBossDefeated;
        public static event RankingEventHandler OnTrialComplete;

        [Tooltip("Normally, if multiple voiceline characters are responding to the same event, their responses will happen one after another. If they are this far away or greater, they won't be.")]
        public const float nearbyMaxDistance = 60f;
        public const float nearbyMaxDistanceSqr = nearbyMaxDistance * nearbyMaxDistance;

        #region Final Boss Body Indices
        public static BodyIndex mithrix1BodyIndex;
        public static BodyIndex mithrix4BodyIndex;
        public static BodyIndex voidlingBigBodyIndex;
        public static BodyIndex voidling1BodyIndex;
        public static BodyIndex voidling2BodyIndex;
        public static BodyIndex voidling3BodyIndex;
        public static BodyIndex falseSon1BodyIndex;
        public static BodyIndex falseSon2BodyIndex;
        public static BodyIndex falseSon3BodyIndex;
        public static BodyIndex solusWingBodyIndex;
        public static BodyIndex solusWingWeakPointBodyIndex;
        public static BodyIndex solusHeartBodyIndex;
        public static BodyIndex[] lunarScavengerIndices;
        public static BodyIndex arraign1EnemiesReturnsBodyIndex;
        public static BodyIndex arraign2EnemiesReturnsBodyIndex;
        public static BodyIndex animaHarvester1BodyIndex;
        public static BodyIndex animaHarvester2BodyIndex;
        public static BodyIndex providence1BodyIndex;
        public static BodyIndex corrodedWurmLaserBodyIndex;
        public static BodyIndex corrodedWurmOrbBodyIndex;
        public static BodyIndex providence3BodyIndex;
        public static BodyIndex providence4BodyIndex;
        #endregion
        public static SceneIndex speedTrialSceneIndex;

        public static void Initialize()
        {
            prefab = PrefabAPI.CreateEmptyPrefab("HedgehogUtilsVoicelineManager");
            prefab.AddComponent<VoicelineManager>();
            Stage.onStageStartGlobal += SpawnVoicelineManager;
        }
        private static void SpawnVoicelineManager(Stage stage)
        {
            if (NetworkServer.active)
            {
                GameObject.Instantiate(prefab);
            }
        }
        public void OnEnable()
        {
            SingletonHelper.Assign<VoicelineManager>(ref instance, this);
            BossGroup.onBossGroupStartServer += BossStartVoicelines;
            BossGroup.onBossGroupDefeatedServer += BossDefeatedVoicelines;
            EntityStates.SolusHeart.PhasePreFightCutscene.MissionPreFightCutscene.onCutsceneFinished += SolusHeartStartVoicelines;
            EntityStates.ScavMonster.ExitSit.OnExitSit += LunarScavengerStartVoicelines;
            TrialController.onInstanceDiscovered += SubToTrialController;
            TrialController.onInstanceLost += UnsubToTrialController;
        }
        public void Start()
        {
            StartCoroutine(StageStartVoicelines());
        }
        #region Global Voiceline Events
        public void SendGlobalVoicelineEvent(Delegate voicelineEvent, params object[] args)
        {
            StartCoroutine(PrepareAndSendVoicelineEventCoroutine(voicelineEvent, args));
        }
        private IEnumerator PrepareAndSendVoicelineEventCoroutine(Delegate voicelineEvent, params object[] args)
        {
            yield return RefreshNearby();
            List<VoicelineRequest> voicelineRequests = new List<VoicelineRequest>();
            SendVoicelineEvent(voicelineEvent, voicelineRequests, args);
            for (int i = 0; i < voicelineRequests.Count; i++)
            {
                // remove low priority
            }
            //StaggerVoicelineChunk(voicelineRequests, null);
        }
        private void SendVoicelineEvent(Delegate voicelineEvent, params object[] args)
        {
            if (voicelineEvent != null)
            {
                foreach (Delegate @event in voicelineEvent.GetInvocationList())
                {
                    try
                    {
                        @event.DynamicInvoke(args);
                    }
                    catch (Exception e)
                    {
                        Log.Error(
                            $"Exception thrown by : {@event.Method.DeclaringType.Name}.{@event.Method.Name}:\n{e}");
                    }
                }
            }
        }
        private IEnumerator StageStartVoicelines()
        {
            yield return new WaitForSeconds(3.5f);
            if (Stage.instance && !Stage.instance.usePod)
            {
                List<NetworkedVoiceline> voicelinesToSend = new List<NetworkedVoiceline>();
                SendVoicelineEvent(OnStageStart, Stage.instance, voicelinesToSend);
                StartCoroutine(StaggerVoicelines(voicelinesToSend));
            }
        }
        private void BossStartVoicelines(BossGroup boss)
        {
            BodyIndex bodyIndex = GetBossBodyIndex(boss);
            if (bodyIndex == BodyIndex.None) return;
            FinalBoss finalBoss = GetFinalBoss(bodyIndex);

            if (finalBoss == FinalBoss.SolusHeart1 ||
                finalBoss == FinalBoss.SolusHeart2 ||
                finalBoss == FinalBoss.SolusHeart3 ||
                finalBoss == FinalBoss.LunarScavenger) return;

            if (finalBoss == FinalBoss.None)
            {
                SendBossStartEvent(bodyIndex, boss.barrageOnBossDelayOverride - 2f);
            }
            else
            {
                SendFinalBossStartEvent(finalBoss, boss.barrageOnBossDelayOverride - 2f);
            }
        }
        private void SolusHeartStartVoicelines(SolusWebMissionController solus)
        {
            SendFinalBossStartEvent(FinalBoss.SolusHeart1);
        }
        private void LunarScavengerStartVoicelines(CharacterBody body)
        {
            // Base game uses this to start warbonds on twisted scav except they forget to check if it's specifically twisted scav, so it activates..
            // .. war bonds everytime a scav stands up even if it isn't the boss. Silly base game bugs (this bug has been fixed by the HC patch)
            if (lunarScavengerIndices.Contains(body.bodyIndex))
            {
                SendFinalBossStartEvent(FinalBoss.LunarScavenger);
            }
        }
        public void SendBossStartEvent(BodyIndex bodyIndex, float startDelayOverride = -1f)
        {
            List<NetworkedVoiceline> voicelinesToSend = new List<NetworkedVoiceline>();
            if (OnBossStart != null)
            {
                foreach (BossEventHandler @event in OnBossStart.GetInvocationList().Cast<BossEventHandler>())
                {
                    try
                    {
                        @event(bodyIndex, voicelinesToSend);
                    }
                    catch (Exception e)
                    {
                        Log.Error(
                            $"Exception thrown by : {@event.Method.DeclaringType.Name}.{@event.Method.Name}:\n{e}");
                    }
                }
            }
            StartCoroutine(StaggerVoicelines(voicelinesToSend, startDelayOverride > 0 ? startDelayOverride :2.5f));
        }
        public void SendFinalBossStartEvent(FinalBoss finalBoss, float startDelayOverride = -1f)
        {
            if (finalBossStartSaid[(byte)finalBoss-1]) return;
            finalBossStartSaid[(byte)finalBoss-1] = true;
            List<NetworkedVoiceline> voicelinesToSend = new List<NetworkedVoiceline>();
            if (OnFinalBossStart != null)
            {
                foreach (FinalBossEventHandler @event in OnFinalBossStart.GetInvocationList().Cast<FinalBossEventHandler>())
                {
                    try
                    {
                        @event(finalBoss, voicelinesToSend);
                    }
                    catch (Exception e)
                    {
                        Log.Error(
                            $"Exception thrown by : {@event.Method.DeclaringType.Name}.{@event.Method.Name}:\n{e}");
                    }
                }
            }
            float startDelay = 2.5f;
            switch (finalBoss)
            {
                case FinalBoss.Mithrix1:
                    startDelay = 3.5f;
                    break;
                case FinalBoss.Voidling1:
                    startDelay = 6f;
                    break;
                case FinalBoss.Voidling2:
                    startDelay = 4f;
                    break;
                case FinalBoss.Voidling3:
                    startDelay = 4f;
                    break;
                case FinalBoss.FalseSon1:
                    startDelay = 3.5f;
                    break;
                case FinalBoss.SolusHeart1:
                    startDelay = 1.8f;
                    break;
                case FinalBoss.Arraign1:
                    startDelay = 3.5f;
                    break;
                default:
                    if (startDelayOverride > 0) startDelay = startDelayOverride;
                    break;
            }
            StartCoroutine(StaggerVoicelines(voicelinesToSend, startDelay));
        }
        private void BossDefeatedVoicelines(BossGroup boss)
        {
            BodyIndex bodyIndex = GetBossMemoryBodyIndex(boss);
            if (bodyIndex == BodyIndex.None) return;
            FinalBoss finalBoss = GetFinalBoss(bodyIndex);

            if (finalBoss == FinalBoss.SolusHeart1 ||
                finalBoss == FinalBoss.SolusHeart2 ||
                finalBoss == FinalBoss.SolusHeart3) return;

            if (finalBoss == FinalBoss.None)
            {
                SendBossDefeatedEvent(bodyIndex);
            }
            else
            {
                SendFinalBossDefeatedEvent(finalBoss);
            }
        }
        public void SendBossDefeatedEvent(BodyIndex bodyIndex)
        {
            List<NetworkedVoiceline> voicelinesToSend = new List<NetworkedVoiceline>();
            if (OnBossDefeated != null)
            {
                foreach (BossEventHandler @event in OnBossDefeated.GetInvocationList().Cast<BossEventHandler>())
                {
                    try
                    {
                        @event(bodyIndex, voicelinesToSend);
                    }
                    catch (Exception e)
                    {
                        Log.Error(
                            $"Exception thrown by : {@event.Method.DeclaringType.Name}.{@event.Method.Name}:\n{e}");
                    }
                }
            }
            StartCoroutine(StaggerVoicelines(voicelinesToSend, 1f));
        }
        public void SendFinalBossDefeatedEvent(FinalBoss finalBoss)
        {
            if (finalBossDefeatSaid[(byte)finalBoss-1]) return;
            finalBossDefeatSaid[(byte)finalBoss-1] = true;
            List<NetworkedVoiceline> voicelinesToSend = new List<NetworkedVoiceline>();
            if (OnFinalBossDefeated != null)
            {
                foreach (FinalBossEventHandler @event in OnFinalBossDefeated.GetInvocationList().Cast<FinalBossEventHandler>())
                {
                    try
                    {
                        @event(finalBoss, voicelinesToSend);
                    }
                    catch (Exception e)
                    {
                        Log.Error(
                            $"Exception thrown by : {@event.Method.DeclaringType.Name}.{@event.Method.Name}:\n{e}");
                    }
                }
            }
            StartCoroutine(StaggerVoicelines(voicelinesToSend, 1.6f));
        }
        private float trialStartTimer;
        private void SubToTrialController(TrialController instance)
        {
            instance.onTrialStateChangeGlobal += TrialCompleteVoicelines;
        }
        private void UnsubToTrialController(TrialController instance)
        {
            instance.onTrialStateChangeGlobal -= TrialCompleteVoicelines;
        }
        private void TrialCompleteVoicelines(TrialController.TrialControllerState oldState, TrialController.TrialControllerState newState)
        {
            if (newState == TrialController.TrialControllerState.InMission) trialStartTimer = DLC4ProgressionController.instance.trialSelector.GetRemainingTrialTimeServer();

            if (newState != TrialController.TrialControllerState.MissionComplete || (Stage.instance && Stage.instance.sceneDef.sceneDefIndex == speedTrialSceneIndex)) return;

            float trialDuration = trialStartTimer - DLC4ProgressionController.instance.trialSelector.GetRemainingTrialTimeServer();
            Ranking ranking = GetTrialRanking(trialDuration);
            List<NetworkedVoiceline> voicelinesToSend = new List<NetworkedVoiceline>();
            if (OnTrialComplete != null)
            {
                foreach (RankingEventHandler @event in OnTrialComplete.GetInvocationList().Cast<RankingEventHandler>())
                {
                    try
                    {
                        @event(ranking, voicelinesToSend);
                    }
                    catch (Exception e)
                    {
                        Log.Error(
                            $"Exception thrown by : {@event.Method.DeclaringType.Name}.{@event.Method.Name}:\n{e}");
                    }
                }
            }
            StartCoroutine(StaggerVoicelines(voicelinesToSend, 3f));
        }
        public static Ranking GetTrialRanking(float trialDuration)
        {
            Ranking ranking = Ranking.D;
            if (trialDuration < 25) ranking = Ranking.S;
            else if (trialDuration < 40) ranking = Ranking.A;
            else if (trialDuration < 65) ranking = Ranking.B;
            else if (trialDuration < 90) ranking = Ranking.C;
            return ranking;
        }
        #endregion
        public IEnumerator RefreshNearby()
        {
            List<VoicelineComponent> voices = InstanceTracker.GetInstancesList<VoicelineComponent>();
            for (int i = 0; i < voices.Count; i++)
            {
                voices[i].nearbyVoices.Clear();
                for (int j = 0; j < voices.Count; j++)
                {
                    if (i != j && (voices[i].transform.position - voices[j].transform.position).sqrMagnitude <= nearbyMaxDistanceSqr)
                    {
                        voices[i].nearbyVoices.Add(voices[j]);
                    }
                }
                yield return null;
            }
        }
        public IEnumerator StaggerVoicelines(List<NetworkedVoiceline> voicelines, float startDelay = 0f)
        {
            if (startDelay > 0) yield return new WaitForSeconds(startDelay);

            if (voicelines.Count > 0)
            {
                yield return RefreshNearby();
                yield return StaggerVoicelineChunk(voicelines, null, false);
            }
        }
        private IEnumerator StaggerVoicelineChunk(List<NetworkedVoiceline> voicelines, VoicelineComponent waitOn, bool startDelay = true)
        {
            yield return new WaitUntil(() => !waitOn || !waitOn.isVoicelinePlaying);
            if (startDelay) yield return new WaitForSeconds(0.7f);
            
            List<NetworkedVoiceline> skippedVoices = new List<NetworkedVoiceline>();
            for (int i = 0; i < voicelines.Count; i++)
            {
                VoicelineComponent voicelineComponent = null;
                if (voicelines[i].IsValid())
                {
                    if (skippedVoices.Contains(voicelines[i])) { continue; }
                    voicelineComponent = voicelines[i].voicelineComponent as VoicelineComponent;
                    if (voicelineComponent && voicelineComponent.nearbyVoices.Count > 0)
                    {
                        for (int j = 0; j < voicelines.Count; j++)
                        {
                            if (voicelineComponent.nearbyVoices.Contains(voicelines[j].voicelineComponent))
                            {
                                skippedVoices.Add(voicelines[j]);
                            }
                        }
                    }

                    Log.Message("HedgehogUtils Staggered Voiceline sent", Config.Logs.All);
                    if (voicelineComponent.alive) new NetworkVoiceline(voicelines[i]).Send(NetworkDestination.Clients);
                }
                if (skippedVoices.Count > 0) StartCoroutine(StaggerVoicelineChunk(skippedVoices, voicelineComponent));
                voicelines.RemoveAt(i);
                i--;
            }
        }

        public void OnDisable()
        {
            BossGroup.onBossGroupStartServer -= BossStartVoicelines;
            BossGroup.onBossGroupDefeatedServer -= BossDefeatedVoicelines;
            EntityStates.SolusHeart.PhasePreFightCutscene.MissionPreFightCutscene.onCutsceneFinished -= SolusHeartStartVoicelines;
            EntityStates.ScavMonster.ExitSit.OnExitSit -= LunarScavengerStartVoicelines;
            SingletonHelper.Unassign<VoicelineManager>(ref instance, this);
            TrialController.onInstanceDiscovered -= SubToTrialController;
            TrialController.onInstanceLost -= UnsubToTrialController;
        }

        [SystemInitializer(typeof(BodyCatalog))]
        public static void SaveFinalBossBodyIndices()
        {
            mithrix1BodyIndex = BodyCatalog.FindBodyIndex("BrotherBody");
            mithrix4BodyIndex = BodyCatalog.FindBodyIndex("BrotherHurtBody");
            voidlingBigBodyIndex = BodyCatalog.FindBodyIndex("VoidRaidCrabBody");
            voidling1BodyIndex = BodyCatalog.FindBodyIndex("MiniVoidRaidCrabBodyPhase1");
            voidling2BodyIndex = BodyCatalog.FindBodyIndex("MiniVoidRaidCrabBodyPhase2");
            voidling3BodyIndex = BodyCatalog.FindBodyIndex("MiniVoidRaidCrabBodyPhase3");
            falseSon1BodyIndex = BodyCatalog.FindBodyIndex("FalseSonBossBody");
            falseSon2BodyIndex = BodyCatalog.FindBodyIndex("FalseSonBossBodyLunarShard");
            falseSon3BodyIndex = BodyCatalog.FindBodyIndex("FalseSonBossBodyBrokenLunarShard");
            solusWingBodyIndex = BodyCatalog.FindBodyIndex("SolusWingBody");
            solusWingWeakPointBodyIndex = BodyCatalog.FindBodyIndex("ExhaustPortWeakpointBody");
            solusHeartBodyIndex = BodyCatalog.FindBodyIndex("SolusHeartBody");
            lunarScavengerIndices = [
                BodyCatalog.FindBodyIndex("ScavLunar1Body"),
                BodyCatalog.FindBodyIndex("ScavLunar2Body"),
                BodyCatalog.FindBodyIndex("ScavLunar3Body"),
                BodyCatalog.FindBodyIndex("ScavLunar4Body")];
            arraign1EnemiesReturnsBodyIndex = BodyCatalog.FindBodyIndex("ER_ArraignP1Body");
            arraign2EnemiesReturnsBodyIndex = BodyCatalog.FindBodyIndex("ER_ArraignP2Body");
            animaHarvester1BodyIndex = BodyCatalog.FindBodyIndex("ReaperBossBody");
            animaHarvester2BodyIndex = BodyCatalog.FindBodyIndex("ReaperBossMalachiteBody");
            providence1BodyIndex = BodyCatalog.FindBodyIndex("ProvBody");
            corrodedWurmLaserBodyIndex = BodyCatalog.FindBodyIndex("GildedWurmLaserBody");
            corrodedWurmOrbBodyIndex = BodyCatalog.FindBodyIndex("GildedWurmOrbBody");
            providence3BodyIndex = BodyCatalog.FindBodyIndex("ProvDesperationBody");
            providence4BodyIndex = BodyCatalog.FindBodyIndex("ProvFinalBody");
            //BodyCatalog.FindBodyIndex("ER_ProvidenceP1Body")};
        }
        [SystemInitializer(typeof(SceneCatalog))]
        private static void SaveSceneIndices()
        {
            speedTrialSceneIndex = SceneCatalog.FindSceneIndex("soul1");
        }
        public static BodyIndex GetBossBodyIndex(BossGroup boss)
        {
            if (boss.combatSquad.readOnlyMembersList.Count > 0)
            {
                CharacterMaster master = boss.combatSquad.readOnlyMembersList.FirstOrDefault();
                if (master)
                {
                    CharacterBody body = master.GetBody();
                    if (body)
                    {
                        return body.bodyIndex;
                    }
                    else
                    {
                        return master.backupBodyIndex;
                    }
                }
            }
            return BodyIndex.None;
        }
        public static BodyIndex GetBossMemoryBodyIndex(BossGroup boss)
        {
            if (boss.bossMemoryCount > 0)
            {
                if (boss.bossMemories[0].cachedBody)
                {
                    return boss.bossMemories[0].cachedBody.bodyIndex;
                }
            }
            return BodyIndex.None;
        }

        public static FinalBoss GetFinalBoss(BossGroup boss)
        {
            return GetFinalBoss(GetBossBodyIndex(boss));
        }

        public static FinalBoss GetFinalBoss(BodyIndex index)
        {
            if (index == BodyIndex.None) return FinalBoss.None;
            if (index == mithrix1BodyIndex)
            {
                if (PhaseCounter.instance && PhaseCounter.instance.phase == 3)
                {
                    return FinalBoss.Mithrix3;
                }
                else
                {
                    return FinalBoss.Mithrix1;
                }
            }
            if (index == mithrix4BodyIndex) { return FinalBoss.Mithrix4; }

            if (index == voidlingBigBodyIndex) // I'd assume Fathomless uses this or something? Might as well keep it in
            { 
                if (VoidRaidGauntletController.instance)
                {
                    switch (VoidRaidGauntletController.instance.gauntletIndex)
                    {
                        case 1:
                            return FinalBoss.Voidling2;
                        case 2:
                            return FinalBoss.Voidling3;
                        default:
                            return FinalBoss.Voidling1;
                    }
                }
                return FinalBoss.Voidling1; 
            }

            if (index == voidling1BodyIndex) { return FinalBoss.Voidling1; }
            if (index == voidling2BodyIndex) { return FinalBoss.Voidling2; }
            if (index == voidling3BodyIndex) { return FinalBoss.Voidling3; }

            if (index == falseSon1BodyIndex) {  return FinalBoss.FalseSon1; }
            if (index == falseSon2BodyIndex) { return FinalBoss.FalseSon2; }
            if (index == falseSon3BodyIndex) { return FinalBoss.FalseSon3; }

            if (index == solusWingBodyIndex) { return FinalBoss.SolusWing; }
            if (index == solusWingWeakPointBodyIndex) { return FinalBoss.SolusWingWeakPoint; }
            if (index == solusHeartBodyIndex) { return FinalBoss.SolusHeart1; }

            if (lunarScavengerIndices.Contains(index)) { return FinalBoss.LunarScavenger; }
            if (index == arraign1EnemiesReturnsBodyIndex) { return FinalBoss.Arraign1; }
            if (index == arraign2EnemiesReturnsBodyIndex) { return FinalBoss.Arraign2; }
            if (index == animaHarvester1BodyIndex) { return FinalBoss.AnimaHarvester1; }
            if (index == animaHarvester2BodyIndex) { return FinalBoss.AnimaHarvester2; }
            if (index == providence1BodyIndex) { return FinalBoss.Providence1; }
            if (index == corrodedWurmLaserBodyIndex || index == corrodedWurmOrbBodyIndex) { return FinalBoss.CorrodedWurms; }
            if (index == providence3BodyIndex) { return FinalBoss.Providence3; }
            if (index == providence4BodyIndex) { return FinalBoss.Providence4; }
            return FinalBoss.None;
        }
        public static bool IsLastPhaseFinalBoss(FinalBoss finalBoss)
        {
            return finalBoss == FinalBoss.Mithrix4 || finalBoss == FinalBoss.Voidling3 || finalBoss == FinalBoss.FalseSon3 || finalBoss == FinalBoss.SolusWing ||
                finalBoss == FinalBoss.SolusHeart3 || finalBoss == FinalBoss.LunarScavenger || finalBoss == FinalBoss.Arraign2 || finalBoss == FinalBoss.AnimaHarvester2 || 
                finalBoss == FinalBoss.Providence4;
        }
    }
    public enum FinalBoss : byte
    {
        None,
        Mithrix1,
        Mithrix3,
        Mithrix4,
        Voidling1,
        Voidling2,
        Voidling3,
        FalseSon1,
        FalseSon2,
        FalseSon3,
        SolusWing,
        SolusWingWeakPoint,
        SolusHeart1,
        SolusHeart2,
        SolusHeart3,
        LunarScavenger,
        Arraign1,
        Arraign2,
        AnimaHarvester1,
        AnimaHarvester2,
        Providence1,
        CorrodedWurms,
        Providence3,
        Providence4
            // if you add more, remember to update said array size
    }
    public enum VoicelinePriority : byte
    {
        Any,
        Skill,
        PrioritySkill,
        Dialogue,
        PriorityDialogue
    }
    public enum Ranking : byte 
    {
        D,
        C,
        B,
        A,
        S
    }
    public struct VoicelineRequest : IComparable<VoicelineRequest>
    {
        public NetworkedVoiceline[] voicelines;
        // voiceline components for other contributors in conversation are set when the voiceline request is made
        // add a way to override delay between lines?
        public int priority;
        public bool cancelIfSpeakerIsMissing = true;

        public VoicelineRequest(NetworkedVoiceline networkedVoiceline, int priority = 0)
        {
            voicelines = [networkedVoiceline];
            this.priority = priority;
        }
        public VoicelineRequest(NetworkedVoiceline[] networkedVoicelines, int priority = 0)
        {
            voicelines = networkedVoicelines;
            this.priority = priority;
        }

        public int CompareTo(VoicelineRequest other)
        {
            return priority.CompareTo(other.priority);
        }

        public static implicit operator VoicelineRequest(NetworkedVoiceline networkedVoiceline) => new(networkedVoiceline);
    }
}
