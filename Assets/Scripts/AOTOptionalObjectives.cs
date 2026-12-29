using System;
using System.Collections.Generic;
using UnityEngine;

public enum AOTObjectiveId
{
    KillAllTitans = 0,   // Zorunlu: Haritadaki görev kapsamında bulunan bütün Titanları öldür
    NoDamage = 1,        // Bireysel: Görev boyunca hasar alma
    NoSupplyStation = 2, // Bireysel: Görev boyunca ikmal istasyonu kullanma
    TopKiller = 3        // Multiplayer özel (bireysel): En çok kişisel Titan öldüren oyuncu
}

public enum AOTObjectiveState
{
    InProgress,
    Completed,
    Failed
}

/// <summary>
/// AOTR tarzı yan görev (Optional Objectives) sistemi.
/// Tekil kaynak olarak görev seçimini, takip durumunu, ödül hesabını ve tek seferlik ödemeyi yönetir.
/// </summary>
public static class AOTOptionalObjectives
{
    public const int AllObjectiveCount = 4;

    private static readonly List<AOTObjectiveId> activeObjectives = new List<AOTObjectiveId>(4);
    private static int activeMask;
    private static int totalMissionTitans;
    private static bool initializedForMission;
    private static bool rewardsGranted;
    private static bool localTookDamage;
    private static bool localUsedSupply;
    private static bool topKillerWon;
    private static int completedMask;
    private static int failedMask;
    private static int lastBonusXp;
    private static int lastBonusCredits;

    public static IReadOnlyList<AOTObjectiveId> ActiveObjectives => activeObjectives;
    public static int ActiveMask => activeMask;
    public static int TotalMissionTitans => totalMissionTitans > 0 ? totalMissionTitans : AOTProgression.MissionTitanTarget;
    public static bool RewardsGranted => rewardsGranted;
    public static bool LocalTookDamage => localTookDamage;
    public static bool LocalUsedSupply => localUsedSupply;
    public static int LastBonusXp => lastBonusXp;
    public static int LastBonusCredits => lastBonusCredits;
    public static bool HasActiveObjectives => activeObjectives.Count > 0;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatic()
    {
        Clear();
    }

    public static void Clear()
    {
        activeObjectives.Clear();
        activeMask = 0;
        totalMissionTitans = 0;
        initializedForMission = false;
        rewardsGranted = false;
        localTookDamage = false;
        localUsedSupply = false;
        topKillerWon = false;
        completedMask = 0;
        failedMask = 0;
        lastBonusXp = 0;
        lastBonusCredits = 0;
    }

    public static void ResetProgressOnly()
    {
        rewardsGranted = false;
        localTookDamage = false;
        localUsedSupply = false;
        topKillerWon = false;
        completedMask = 0;
        failedMask = 0;
        lastBonusXp = 0;
        lastBonusCredits = 0;
    }

    public static bool HasObjective(AOTObjectiveId id)
    {
        return (activeMask & (1 << (int)id)) != 0;
    }

    public static void SyncTotalTitansOnMap(int totalCount)
    {
        if (totalCount > 0)
            totalMissionTitans = totalCount;
    }

    /// <summary>
    /// Görev başında hedefleri yalnızca bir kez oluşturur.
    /// Zorunlu ortak hedef "Tüm Titanları Öldür"; kalan yan hedefler bireysel olarak rastgele seçilir.
    /// </summary>
    public static int GenerateForMission(AOTMissionRank rank, bool isMultiplayer, int availableMapTitans = -1)
    {
        if (initializedForMission && activeObjectives.Count > 0)
            return activeMask;

        ResetProgressOnly();
        activeObjectives.Clear();
        activeMask = 0;

        int targetTitans = (AOTProgression.MissionActive && AOTProgression.MissionTitanTarget > 0)
            ? AOTProgression.MissionTitanTarget
            : AOTProgression.GetTitanCount(rank);
        int effectiveMapTitans = availableMapTitans > 0 ? availableMapTitans : targetTitans;
        totalMissionTitans = Mathf.Max(targetTitans, effectiveMapTitans);

        // 1. Tek ortak zorunlu hedef: her görevde bulunur.
        AddObjective(AOTObjectiveId.KillAllTitans);

        // 2. Bireysel rastgele yan hedef havuzu.
        var pool = new List<AOTObjectiveId>
        {
            AOTObjectiveId.NoDamage,
            AOTObjectiveId.NoSupplyStation
        };

        // En Çok Titan Öldüren Oyuncu yalnızca multiplayer görevlerde seçilebilir.
        if (isMultiplayer)
            pool.Add(AOTObjectiveId.TopKiller);

        // Havuzu karıştır ve 1-2 bireysel yan hedef seç.
        for (int i = pool.Count - 1; i > 0; i--)
        {
            int j = UnityEngine.Random.Range(0, i + 1);
            (pool[i], pool[j]) = (pool[j], pool[i]);
        }

        int pickCount = Mathf.Min(pool.Count, isMultiplayer ? 2 : UnityEngine.Random.Range(1, 3));
        for (int i = 0; i < pickCount; i++)
            AddObjective(pool[i]);

        initializedForMission = true;
        return activeMask;
    }

    /// <summary>Host tarafından belirlenen hedef maskesini client'lara uygular.</summary>
    public static void ApplySyncedMask(int mask)
    {
        ResetProgressOnly();
        activeObjectives.Clear();
        activeMask = 0;
        totalMissionTitans = AOTProgression.MissionTitanTarget;

        // Zorunlu ortak hedef her zaman mevcut olmalı.
        AddObjective(AOTObjectiveId.KillAllTitans);

        for (int i = 1; i < AllObjectiveCount; i++)
        {
            if ((mask & (1 << i)) != 0)
                AddObjective((AOTObjectiveId)i);
        }

        initializedForMission = true;
    }

    static void AddObjective(AOTObjectiveId id)
    {
        int bit = 1 << (int)id;
        if ((activeMask & bit) != 0) return;
        activeMask |= bit;
        activeObjectives.Add(id);
    }

    public static void RecordLocalDamage(int amount)
    {
        if (!AOTProgression.MissionActive || amount <= 0) return;
        localTookDamage = true;
        if (HasObjective(AOTObjectiveId.NoDamage))
            failedMask |= 1 << (int)AOTObjectiveId.NoDamage;
    }

    public static void RecordLocalSupplyUsed()
    {
        if (!AOTProgression.MissionActive) return;
        localUsedSupply = true;
        if (HasObjective(AOTObjectiveId.NoSupplyStation))
            failedMask |= 1 << (int)AOTObjectiveId.NoSupplyStation;
    }

    public static string GetTitle(AOTObjectiveId id)
    {
        switch (id)
        {
            case AOTObjectiveId.KillAllTitans: return "Tüm Titanları Öldür";
            case AOTObjectiveId.NoDamage: return "Hasar Almadan Tamamla";
            case AOTObjectiveId.NoSupplyStation: return "İkmal İstasyonu Kullanma";
            case AOTObjectiveId.TopKiller: return "En Çok Titan Öldüren";
            default: return id.ToString();
        }
    }

    public static void GetObjectiveReward(AOTObjectiveId id, AOTMissionRank rank, out int xp, out int credits)
    {
        int baseXp = AOTSkillSystem.GetXpPerTitan(rank);
        int baseCr = AOTSkillSystem.GetCreditsPerTitan(rank);

        switch (id)
        {
            case AOTObjectiveId.KillAllTitans:
                xp = baseXp * 3;
                credits = baseCr * 3;
                break;
            case AOTObjectiveId.NoDamage:
                xp = baseXp * 4;
                credits = baseCr * 4;
                break;
            case AOTObjectiveId.NoSupplyStation:
                xp = baseXp * 3;
                credits = baseCr * 3;
                break;
            case AOTObjectiveId.TopKiller:
                xp = baseXp * 4;
                credits = baseCr * 4;
                break;
            default:
                xp = 0;
                credits = 0;
                break;
        }
    }

    public static AOTObjectiveState GetState(AOTObjectiveId id, int teamKills, int targetTitans,
        int localPersonalKills, int bestPartyKills, bool isMultiplayer, bool missionFinished)
    {
        int bit = 1 << (int)id;
        if (rewardsGranted)
        {
            if ((completedMask & bit) != 0) return AOTObjectiveState.Completed;
            if ((failedMask & bit) != 0) return AOTObjectiveState.Failed;
        }

        switch (id)
        {
            case AOTObjectiveId.KillAllTitans:
                int total = TotalMissionTitans;
                if (teamKills >= total && total > 0) return AOTObjectiveState.Completed;
                return missionFinished ? AOTObjectiveState.Failed : AOTObjectiveState.InProgress;

            case AOTObjectiveId.NoDamage:
                if (localTookDamage || AOTProgression.MissionDamageTaken > 0) return AOTObjectiveState.Failed;
                return missionFinished ? AOTObjectiveState.Completed : AOTObjectiveState.InProgress;

            case AOTObjectiveId.NoSupplyStation:
                if (localUsedSupply) return AOTObjectiveState.Failed;
                return missionFinished ? AOTObjectiveState.Completed : AOTObjectiveState.InProgress;

            case AOTObjectiveId.TopKiller:
                if (!isMultiplayer) return AOTObjectiveState.Failed;
                if (missionFinished)
                    return (topKillerWon || (bestPartyKills > 0 && localPersonalKills == bestPartyKills))
                        ? AOTObjectiveState.Completed
                        : AOTObjectiveState.Failed;
                return (bestPartyKills > 0 && localPersonalKills == bestPartyKills)
                    ? AOTObjectiveState.Completed
                    : AOTObjectiveState.InProgress;

            default:
                return AOTObjectiveState.InProgress;
        }
    }

    public static string GetProgressText(AOTObjectiveId id, int teamKills, int targetTitans,
        int localPersonalKills, int bestPartyKills)
    {
        switch (id)
        {
            case AOTObjectiveId.KillAllTitans:
                return teamKills + " / " + TotalMissionTitans;
            case AOTObjectiveId.NoDamage:
                return (localTookDamage || AOTProgression.MissionDamageTaken > 0) ? "ALINDI" : "0 HASAR";
            case AOTObjectiveId.NoSupplyStation:
                return localUsedSupply ? "KULLANILDI" : "0 KULLANIM";
            case AOTObjectiveId.TopKiller:
                return bestPartyKills > 0
                    ? "SEN: " + localPersonalKills + " / EN İYİ: " + bestPartyKills
                    : "SEN: " + localPersonalKills;
            default:
                return string.Empty;
        }
    }

    /// <summary>Solo görev bitişinde hedefleri değerlendirir ve ödülleri yalnızca bir kez verir.</summary>
    public static void EvaluateAndAwardSolo(bool missionSuccess, AOTMissionRank rank)
    {
        if (rewardsGranted) return;
        rewardsGranted = true;
        completedMask = 0;
        failedMask = 0;
        lastBonusXp = 0;
        lastBonusCredits = 0;

        int teamKills = AOTProgression.MissionTitanKills;

        for (int i = 0; i < activeObjectives.Count; i++)
        {
            AOTObjectiveId id = activeObjectives[i];
            int bit = 1 << (int)id;
            bool done = false;

            if (missionSuccess)
            {
                switch (id)
                {
                    case AOTObjectiveId.KillAllTitans:
                        done = TotalMissionTitans > 0 && teamKills >= TotalMissionTitans;
                        break;
                    case AOTObjectiveId.NoDamage:
                        done = !localTookDamage && AOTProgression.MissionDamageTaken <= 0;
                        break;
                    case AOTObjectiveId.NoSupplyStation:
                        done = !localUsedSupply;
                        break;
                }
            }

            if (done)
            {
                completedMask |= bit;
                GetObjectiveReward(id, rank, out int xp, out int cr);
                lastBonusXp += xp;
                lastBonusCredits += cr;
            }
            else
            {
                failedMask |= bit;
            }
        }

        if (lastBonusXp > 0 || lastBonusCredits > 0)
            AOTSkillSystem.AwardBonusRewards(lastBonusXp, lastBonusCredits);
    }

    /// <summary>Multiplayer görev bitişinde server tarafından doğrulanan ödülü bir kez uygular.</summary>
    public static void ApplyServerVerifiedRewards(int xpGain, int creditGain, int serverCompletedMask, int serverFailedMask, bool wonTopKiller)
    {
        if (rewardsGranted) return;
        rewardsGranted = true;
        completedMask = serverCompletedMask;
        failedMask = serverFailedMask;
        topKillerWon = wonTopKiller;
        lastBonusXp = Mathf.Max(0, xpGain);
        lastBonusCredits = Mathf.Max(0, creditGain);

        if (lastBonusXp > 0 || lastBonusCredits > 0)
            AOTSkillSystem.AwardBonusRewards(lastBonusXp, lastBonusCredits);
    }

    /// <summary>Host'un her oyuncu için görev sonu hedef başarı durumunu doğrulaması için kullanılır.</summary>
    public static void EvaluatePlayerOnServer(bool missionSuccess, AOTMissionRank rank,
        int teamKills, int targetTitans, int playerKills, int maxPartyKills,
        bool playerTookDamage, bool playerUsedSupply,
        out int outCompletedMask, out int outFailedMask, out bool outWonTopKiller,
        out int outBonusXp, out int outBonusCredits)
    {
        outCompletedMask = 0;
        outFailedMask = 0;
        outWonTopKiller = false;
        outBonusXp = 0;
        outBonusCredits = 0;

        for (int i = 0; i < activeObjectives.Count; i++)
        {
            AOTObjectiveId id = activeObjectives[i];
            int bit = 1 << (int)id;
            bool done = false;

            if (missionSuccess)
            {
                switch (id)
                {
                    case AOTObjectiveId.KillAllTitans:
                        done = TotalMissionTitans > 0 && teamKills >= TotalMissionTitans;
                        break;
                    case AOTObjectiveId.NoDamage:
                        done = !playerTookDamage;
                        break;
                    case AOTObjectiveId.NoSupplyStation:
                        done = !playerUsedSupply;
                        break;
                    case AOTObjectiveId.TopKiller:
                        done = maxPartyKills > 0 && playerKills == maxPartyKills;
                        if (done) outWonTopKiller = true;
                        break;
                }
            }

            if (done)
            {
                outCompletedMask |= bit;
                GetObjectiveReward(id, rank, out int xp, out int cr);
                outBonusXp += xp;
                outBonusCredits += cr;
            }
            else
            {
                outFailedMask |= bit;
            }
        }
    }
}
