using System.Collections.Generic;
using UnityEngine;

public enum AOTGearStat { ODMdamage, ODMrange, ODMgas, BladeDurability }
public enum AOTMissionRank { Easy, Normal, Hard, Severe, Aberrant }

public struct AOTMissionResultRow
{
    public string nickname;
    public int kills;
    public int revives;
    public int score;
}

public sealed class AOTMissionResultSnapshot
{
    public bool success;
    public float elapsedSeconds;
    public int teamKills;
    public int targetTitans;
    public int teamScore;
    public readonly List<AOTMissionResultRow> players = new List<AOTMissionResultRow>();
}

/// <summary>Single source of truth for persistent gear, ranks, mission rules and rewards.</summary>
public static class AOTProgression
{
    public const int LowestGrade = 0;
    public const int HighestGrade = 15;
    public static AOTMissionResultSnapshot LatestMultiplayerResults { get; private set; }

    public static int CalculateContributionScore(int kills, int revives)
    {
        return Mathf.Max(0, kills) * 100 + Mathf.Max(0, revives) * 50;
    }

    public static void SetLatestMultiplayerResults(AOTMissionResultSnapshot snapshot)
    {
        LatestMultiplayerResults = snapshot;
    }

    public static void ClearLatestMultiplayerResults()
    {
        LatestMultiplayerResults = null;
    }
    private const string CurrencyKey = "AOT_Credits";
    private static readonly string[] GradeNames =
        { "E-", "E", "E+", "D-", "D", "D+", "C-", "C", "C+", "B-", "B", "B+", "A-", "A", "A+", "S-" };
    private static readonly string[] StatKeys =
        { "AOT_Gear_Damage", "AOT_Gear_Range", "AOT_Gear_Gas", "AOT_Gear_Blade" };
    private static readonly int[] MinimumMissionGrades = { 0, 2, 5, 9, 12 };
    private static readonly int[] TitanCounts = { 12, 18, 24, 31, 38 };
    private static readonly int[] TitanCountMins = { 10, 15, 21, 26, 31 };
    private static readonly int[] TitanCountMaxs = { 14, 20, 25, 30, 36 };
    private static readonly int[] StationSupplies = { 10, 8, 6, 4, 3 };
    private static readonly int[] MaximumRewards = { 600, 1100, 1900, 3100, 4700 };
    private static readonly int[] TitanBaseHealth = { 3, 4, 5, 6, 7 };
    private static readonly float[] TitanMoveSpeeds = { 2.7f, 2.9f, 3.1f, 3.3f, 3.5f };
    private static readonly int[] TitanCloseDamages = { 12, 15, 18, 22, 25 };

    public static AOTMissionRank SelectedMission { get; private set; }
    public static int MissionTitanKills { get; private set; }
    public static int MissionPersonalTitanKills { get; private set; }
    public static int MissionDamageTaken { get; private set; }
    public static int MissionOdmDamage { get; private set; }
    public static int CurrentKillStreak { get; private set; }
    public static int MissionBestKillStreak { get; private set; }
    public static string MissionCloudReportId { get; private set; }
    public static float MissionElapsed { get; private set; }
    public static int MissionTitanTarget { get; private set; }
    public static int MissionSuppliesRemaining { get; private set; }
    public static int MissionReloadsRemaining { get; private set; }
    public static int MissionBladeUsesRemaining { get; private set; }
    public static bool MissionActive { get; private set; }
    public static int Currency => AOTSkillSystem.TemporaryTestUnlimited ? 99999999 : PlayerPrefs.GetInt(CurrencyKey, 0);

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetTransientMissionState()
    {
        MissionTitanKills = 0;
        MissionPersonalTitanKills = 0;
        MissionDamageTaken = 0;
        MissionOdmDamage = 0;
        CurrentKillStreak = 0;
        MissionBestKillStreak = 0;
        MissionCloudReportId = string.Empty;
        MissionElapsed = 0f;
        MissionTitanTarget = 0;
        MissionSuppliesRemaining = 0;
        MissionReloadsRemaining = 0;
        MissionBladeUsesRemaining = 0;
        MissionActive = false;
        AOTOptionalObjectives.Clear();
    }

    public static int GetGrade(AOTGearStat stat) => Mathf.Clamp(PlayerPrefs.GetInt(StatKeys[(int)stat], LowestGrade), LowestGrade, HighestGrade);
    public static int GetOverallGrade() => Mathf.Min(GetGrade(AOTGearStat.ODMdamage), GetGrade(AOTGearStat.ODMrange), GetGrade(AOTGearStat.ODMgas), GetGrade(AOTGearStat.BladeDurability));
    public static string GetGradeName(int grade) => GradeNames[Mathf.Clamp(grade, 0, HighestGrade)];
    public static string OverallGradeName => GetGradeName(GetOverallGrade());
    public static int GetRequiredGrade(AOTMissionRank rank) => MinimumMissionGrades[(int)rank];
    public static int GetTitanCount(AOTMissionRank rank) => TitanCounts[(int)rank];
    public static int GetTitanCountMin(AOTMissionRank rank) => TitanCountMins[(int)rank];
    public static int GetTitanCountMax(AOTMissionRank rank) => TitanCountMaxs[(int)rank];
    public static string GetTitanCountRangeLabel(AOTMissionRank rank) => GetTitanCountMin(rank) + "-" + GetTitanCountMax(rank);
    public static int RollTitanCount(AOTMissionRank rank) => Random.Range(GetTitanCountMin(rank), GetTitanCountMax(rank) + 1);
    public static int GetSupplyCount(AOTMissionRank rank) => StationSupplies[(int)rank];
    public static int GetMaximumReward(AOTMissionRank rank) => MaximumRewards[(int)rank];
    public static int GetTitanHealth(AOTMissionRank rank) => TitanBaseHealth[(int)rank];
    public static float GetTitanMoveSpeed(AOTMissionRank rank) => TitanMoveSpeeds[(int)rank];
    public static int GetTitanCloseDamage(AOTMissionRank rank) => TitanCloseDamages[(int)rank];
    private static readonly float[] PermanentTitanMarkerTimes = { 180f, 240f, 300f, 360f, 420f };

    public static int GetUpgradePrice()
    {
        int rank = GetOverallGrade();
        return 250 + rank * 175 + (rank * rank * 20);
    }

    public static bool CanUpgrade(AOTGearStat stat)
    {
        return GetGrade(stat) == GetOverallGrade() && GetGrade(stat) < HighestGrade && Currency >= GetUpgradePrice();
    }

    public static bool TryUpgrade(AOTGearStat stat)
    {
        if (!CanUpgrade(stat)) return false;
        if (!AOTSkillSystem.TemporaryTestUnlimited)
            PlayerPrefs.SetInt(CurrencyKey, Currency - GetUpgradePrice());
        PlayerPrefs.SetInt(StatKeys[(int)stat], GetGrade(stat) + 1);
        PlayerPrefs.Save();
        return true;
    }

    public static void AddCurrency(int amount)
    {
        if (amount <= 0 || AOTSkillSystem.TemporaryTestUnlimited) return;
        PlayerPrefs.SetInt(CurrencyKey, Currency + amount);
        PlayerPrefs.Save();
    }

    public static bool TrySpendCurrency(int amount)
    {
        if (amount <= 0 || AOTSkillSystem.TemporaryTestUnlimited) return true;
        if (Currency < amount) return false;
        PlayerPrefs.SetInt(CurrencyKey, Currency - amount);
        PlayerPrefs.Save();
        return true;
    }

    public static bool IsMissionUnlocked(AOTMissionRank rank) =>
        GetOverallGrade() >= GetRequiredGrade(rank) &&
        AOTSkillSystem.Level >= AOTSkillSystem.GetRequiredLevel(rank);
    public static float GetDamageMultiplier() => 1f + GetGrade(AOTGearStat.ODMdamage) * 0.08f;
    public static float GetTitanNapeDamage(int baseDamage)
    {
        float damageScale = Mathf.Max(1, baseDamage);
        if (!MissionActive)
            return Mathf.Max(1, Mathf.RoundToInt(baseDamage * GetDamageMultiplier()));

        int titanHealth = GetTitanHealth(SelectedMission);
        if (SelectedMission == AOTMissionRank.Easy)
            return titanHealth * damageScale;

        int requiredDamageGrade = GetRequiredGrade(SelectedMission);
        int damageGrade = GetGrade(AOTGearStat.ODMdamage);
        float requiredHitsForExactNape = damageGrade > requiredDamageGrade ? 1f : 2f;
        return titanHealth / requiredHitsForExactNape * damageScale;
    }
    public static float GetHookRangeMultiplier() => 1f + GetGrade(AOTGearStat.ODMrange) * 0.06f;
    public static float GetGasCapacityMultiplier() => 1f + GetGrade(AOTGearStat.ODMgas) * 0.05f;
    public static int GetBladeDurability() => 9 + GetGrade(AOTGearStat.BladeDurability) * 2;
    public static float GetBoostGasCoefficient() => Mathf.Lerp(0.02f, 0.01f, GetOverallGrade() / (float)HighestGrade);

    public static void BeginMission(AOTMissionRank rank)
    {
        SelectedMission = rank;
        MissionTitanKills = 0;
        MissionPersonalTitanKills = 0;
        MissionDamageTaken = 0;
        MissionOdmDamage = 0;
        CurrentKillStreak = 0;
        MissionBestKillStreak = 0;
        MissionElapsed = 0f;
        MissionTitanTarget = RollTitanCount(rank);
        MissionSuppliesRemaining = GetSupplyCount(rank);
        MissionReloadsRemaining = 3 + (AOTFamilySystem.IsActiveFamily(AOTFamilyId.Kirstein) ? 1 : 0);
        MissionBladeUsesRemaining = GetBladeDurability();
        MissionActive = true;
        AOTSkillSystem.ResetMissionTracking();
        AOTFamilySystem.ResetMissionTracking();
        AOTTyburBarrier.ClearAll();
        if (!AOTMultiplayer.IsConnected)
        {
            AOTOptionalObjectives.Clear();
            AOTOptionalObjectives.GenerateForMission(rank, false);
        }
        MissionCloudReportId = System.Guid.NewGuid().ToString("N");
        PlayerPrefs.SetInt("AOT_SelectedMission", (int)rank);
        PlayerPrefs.Save();
        PlayerPrefs.SetInt("AOT_MissionsStarted", PlayerPrefs.GetInt("AOT_MissionsStarted") + 1);
        PlayerPrefs.Save();
    }

    public static void CancelMission()
    {
        MissionActive = false;
        MissionTitanKills = 0;
        MissionPersonalTitanKills = 0;
        MissionDamageTaken = 0;
        MissionOdmDamage = 0;
        CurrentKillStreak = 0;
        MissionBestKillStreak = 0;
        MissionCloudReportId = string.Empty;
        MissionElapsed = 0f;
        MissionTitanTarget = 0;
        MissionSuppliesRemaining = 0;
        MissionReloadsRemaining = 0;
        MissionBladeUsesRemaining = 0;
        AOTOptionalObjectives.Clear();
    }

    public static void ResumeSavedMissionSelection()
    {
        SelectedMission = (AOTMissionRank)Mathf.Clamp(PlayerPrefs.GetInt("AOT_SelectedMission", (int)AOTMissionRank.Easy), 0, 4);
    }

    public static void TickMission(float deltaTime)
    {
        if (MissionActive) MissionElapsed += Mathf.Max(0f, deltaTime);
    }

    public static float GetPermanentTitanMarkerTime(AOTMissionRank rank) =>
        PermanentTitanMarkerTimes[Mathf.Clamp((int)rank, 0, PermanentTitanMarkerTimes.Length - 1)];

    public static bool AreTitanMarkersPermanent =>
        MissionActive && MissionElapsed >= GetPermanentTitanMarkerTime(SelectedMission);

    public static void SyncMissionElapsedFromServer(float serverElapsed)
    {
        if (MissionActive && serverElapsed > MissionElapsed)
            MissionElapsed = serverElapsed;
    }

    public static void RecordTitanKilled()
    {
        if (MissionActive)
        {
            MissionTitanKills++;
            MissionPersonalTitanKills++;
            CurrentKillStreak++;
            MissionBestKillStreak = Mathf.Max(MissionBestKillStreak, CurrentKillStreak);
            AOTSkillSystem.AwardTitanKillRewards(SelectedMission);
            if (AOTFamilySystem.RecordGalliardKill())
                RefillBladesInstant();
        }
        PlayerPrefs.SetInt("AOT_TotalTitanKills", PlayerPrefs.GetInt("AOT_TotalTitanKills") + 1);
        PlayerPrefs.Save();
    }

    public static void RecordMultiplayerPersonalKill()
    {
        if (MissionActive)
        {
            MissionPersonalTitanKills++;
            CurrentKillStreak++;
            MissionBestKillStreak = Mathf.Max(MissionBestKillStreak, CurrentKillStreak);
            AOTSkillSystem.AwardTitanKillRewards(SelectedMission);
            if (AOTFamilySystem.RecordGalliardKill())
                RefillBladesInstant();
        }
        PlayerPrefs.SetInt("AOT_TotalTitanKills", PlayerPrefs.GetInt("AOT_TotalTitanKills") + 1);
        PlayerPrefs.Save();
    }

    public static void SetMultiplayerPartyKills(int kills)
    {
        if (MissionActive)
            MissionTitanKills = Mathf.Max(0, kills);
    }

    public static void SetMultiplayerPlayerStats(int kills, int streak, int lastDeathStreak)
    {
        if (!MissionActive) return;
        MissionPersonalTitanKills = Mathf.Max(0, kills);
        CurrentKillStreak = Mathf.Max(0, streak);
        MissionBestKillStreak = Mathf.Max(MissionBestKillStreak, Mathf.Max(CurrentKillStreak, lastDeathStreak));
    }

    public static void RecordOdmDamage(int amount)
    {
        if (MissionActive) MissionOdmDamage += Mathf.Max(0, amount);
    }

    public static void RecordPlayerDamage(int amount)
    {
        if (MissionActive)
        {
            MissionDamageTaken += Mathf.Max(0, amount);
            if (amount > 0) AOTOptionalObjectives.RecordLocalDamage(amount);
        }
    }

    public static void RecordPlayerDeath()
    {
        CurrentKillStreak = 0;
    }

    public static bool TryUseStationSupply()
    {
        if (!MissionActive || MissionSuppliesRemaining <= 0) return false;
        MissionSuppliesRemaining--;
        AOTOptionalObjectives.RecordLocalSupplyUsed();
        return true;
    }

    public static bool TryUseManualReload()
    {
        if (!MissionActive || MissionReloadsRemaining <= 0) return false;
        MissionReloadsRemaining--;
        MissionBladeUsesRemaining = GetBladeDurability();
        return true;
    }

    public static bool ConsumeBladeUse()
    {
        if (!MissionActive) return true;
        if (MissionBladeUsesRemaining <= 0) return false;
        MissionBladeUsesRemaining--;
        return true;
    }

    public static bool RefillAtStation()
    {
        if (!TryUseStationSupply()) return false;
        MissionBladeUsesRemaining = GetBladeDurability();
        return true;
    }

    public static void RefillBladesInstant()
    {
        if (!MissionActive) return;
        MissionBladeUsesRemaining = GetBladeDurability();
    }

    /// <summary>Rewards are strictly paid per confirmed individual Titan kill; no mission completion bonus.</summary>
    public static int FinishMission(bool success)
    {
        if (!MissionActive) return 0;
        MissionActive = false;
        if (!AOTMultiplayer.IsConnected)
            AOTOptionalObjectives.EvaluateAndAwardSolo(success, SelectedMission);
        int reward = AOTSkillSystem.MissionCreditsEarned;
        PlayerPrefs.SetInt(success ? "AOT_MissionsCompleted" : "AOT_MissionsFailed",
            PlayerPrefs.GetInt(success ? "AOT_MissionsCompleted" : "AOT_MissionsFailed") + 1);
        PlayerPrefs.SetFloat("AOT_TotalPlaySeconds", PlayerPrefs.GetFloat("AOT_TotalPlaySeconds") + MissionElapsed);
        PlayerPrefs.SetInt("AOT_LastReward", reward);
        PlayerPrefs.SetInt("AOT_LastKills", MissionPersonalTitanKills);
        PlayerPrefs.SetInt("AOT_LastDamage", MissionDamageTaken);
        PlayerPrefs.SetFloat("AOT_LastMissionSeconds", MissionElapsed);
        PlayerPrefs.SetInt("AOT_LastMissionRank", (int)SelectedMission);
        PlayerPrefs.SetInt("AOT_LastMissionSuccess", success ? 1 : 0);
        PlayerPrefs.SetInt("AOT_LastGearRank", GetOverallGrade());
        PlayerPrefs.Save();
        if (success)
            AOTFamilySystem.AwardMissionCompletionSpins(SelectedMission);
        AOTTyburBarrier.ClearAll();
        return reward;
    }
}

public static class AOTAudioSettings
{
    public static float Master => Mathf.Clamp01(PlayerPrefs.GetFloat("AOT_MasterVolume", 1f));
    public static float Music => Mathf.Clamp01(PlayerPrefs.GetFloat("AOT_MusicVolume", 0.75f));
    public static float Effects => Mathf.Clamp01(PlayerPrefs.GetFloat("AOT_EffectsVolume", 1f));
    public static float EffectGain => Effects;

    public static void Apply()
    {
        AudioListener.volume = Master;
    }
}
