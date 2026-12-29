using System;
using System.Collections.Generic;
using UnityEngine;

public enum AOTSkillBranch
{
    Passive,
    Active
}

public enum AOTSkillId
{
    // Passive Skills
    FastReload = 0,
    Savior = 1,
    GasSaver = 2,
    TitanSense = 3,
    AutoNapeLock = 4,
    StrongPreparation = 5,
    AutoReload = 6,
    SupplyHeal = 7,
    Ghost = 8,

    // Active Skills
    WeakPointSense = 100,
    EmergencyBladeSwap = 101,
    InstantRevive = 102,
    SharpReflex = 103,
    DeadlyStrike = 104,
    LastGas = 105,
    LifeSupport = 106
}

public sealed class AOTSkillDefinition
{
    public AOTSkillId Id;
    public AOTSkillBranch Branch;
    public string Name;
    public string ShortLabel;
    public string Description;
    public int Cost;
    public float CooldownSeconds;
    public float DurationSeconds;
    public int Tier;
    public int Column;
    public AOTSkillId[] Prerequisites;
}

/// <summary>Persistent Level, XP, Skill Point, Skill Tree, Active Slots and Reset system.</summary>
public static class AOTSkillSystem
{
    public const int ActiveSlotCount = 5;
    public const int SkillResetCost = 250;
    public const float MaxAllowedCooldown = 30f;
    // TEMPORARY TEST FLAG: set to false to restore normal Level, SP and Credits progression.
    public static bool TemporaryTestUnlimited = false;

    public const float FastReloadDurationMultiplier = 0.65f; // -35% reload time
    public const float SaviorReviveDurationMultiplier = 0.60f; // -40% revive time
    public const float GasSaverConsumptionMultiplier = 0.75f; // -25% gas consumption
    public const float StrongPrepMinMultiplier = 1f;
    public const float StrongPrepMaxMultiplier = 1.65f;
    public const float SupplyHealPercent = 0.25f;
    public const float WeakPointSenseRange = 45f;
    public const float WeakPointSenseDuration = 8f;
    public const float WeakPointSenseDamageMultiplier = 2f;
    public const float SharpReflexDuration = 6f;
    public const float SharpReflexCooldown = 25f;
    public const float SharpReflexSpeedMultiplier = 0.60f; // -40% windup & recovery time
    public const float DeadlyStrikeCooldown = 25f;
    public const float DeadlyStrikeDamageMultiplier = 2f;
    public const float LastGasCooldown = 25f;
    public const float LastGasDuration = 5f;
    public const float LastGasRestorePercent = 0.05f;
    public const float LastGasSpeedMultiplier = 1.15f;
    public const float LifeSupportCooldown = 25f;
    public const float LifeSupportHealPercent = 0.30f;

    private const string LevelKey = "AOT_PlayerLevel";
    private const string XpKey = "AOT_PlayerXP";
    private const string SkillPointsKey = "AOT_SkillPoints";
    private const string SkillUnlockedPrefix = "AOT_Skill_";
    private const string ActiveSlotPrefix = "AOT_ActiveSlot_";

    // Balanced per-mission required player levels
    private static readonly int[] MinimumMissionLevels = { 1, 3, 6, 10, 15 };

    // Per-Titan individual kill rewards (no mission completion bonus)
    private static readonly int[] XpPerTitan = { 50, 75, 105, 140, 185 };
    private static readonly int[] CreditsPerTitan = { 45, 65, 90, 120, 155 };

    private static readonly AOTSkillDefinition[] Definitions =
    {
        // PASSIVE SKILLS
        new AOTSkillDefinition
        {
            Id = AOTSkillId.FastReload,
            Branch = AOTSkillBranch.Passive,
            Name = "Hızlı Yeniden Doldurma",
            ShortLabel = "HIZLI\nRELOAD",
            Description = "Kılıçların yeniden doldurulma süresini %35 azaltır.",
            Cost = 1,
            CooldownSeconds = 0f,
            DurationSeconds = 0f,
            Tier = 0,
            Column = 0,
            Prerequisites = new[] { AOTSkillId.StrongPreparation }
        },
        new AOTSkillDefinition
        {
            Id = AOTSkillId.Savior,
            Branch = AOTSkillBranch.Passive,
            Name = "Kurtarıcı",
            ShortLabel = "KURTA-\nRICI",
            Description = "Bayılmış takım arkadaşlarını canlandırma süresini %40 azaltır.",
            Cost = 1,
            CooldownSeconds = 0f,
            DurationSeconds = 0f,
            Tier = 1,
            Column = 0,
            Prerequisites = new[] { AOTSkillId.FastReload }
        },
        new AOTSkillDefinition
        {
            Id = AOTSkillId.GasSaver,
            Branch = AOTSkillBranch.Passive,
            Name = "Gaz Tasarrufu",
            ShortLabel = "GAZ\nTASAR.",
            Description = "ODM gaz tüketimini %25 azaltır.",
            Cost = 1,
            CooldownSeconds = 0f,
            DurationSeconds = 0f,
            Tier = 2,
            Column = 0,
            Prerequisites = new[] { AOTSkillId.Savior }
        },
        new AOTSkillDefinition
        {
            Id = AOTSkillId.TitanSense,
            Branch = AOTSkillBranch.Passive,
            Name = "Titan Sezgisi",
            ShortLabel = "TİTAN\nSEZGİ",
            Description = "Titanların çevresinde her zaman ince beyaz dış çizgi gösterir.",
            Cost = 3,
            CooldownSeconds = 0f,
            DurationSeconds = 0f,
            Tier = 3,
            Column = 0,
            Prerequisites = new[] { AOTSkillId.GasSaver }
        },
        new AOTSkillDefinition
        {
            Id = AOTSkillId.AutoNapeLock,
            Branch = AOTSkillBranch.Passive,
            Name = "Otomatik Ense Hedefleme",
            ShortLabel = "OTO\nENSE",
            Description = "Titan kafasının yakınına nişan alırken kancayı otomatik olarak ense merkezine kilitler.",
            Cost = 2,
            CooldownSeconds = 0f,
            DurationSeconds = 0f,
            Tier = 4,
            Column = 0,
            Prerequisites = new[] { AOTSkillId.TitanSense }
        },
        new AOTSkillDefinition
        {
            Id = AOTSkillId.StrongPreparation,
            Branch = AOTSkillBranch.Passive,
            Name = "Güçlü Hazırlık",
            ShortLabel = "GÜÇLÜ\nHAZIRLIK",
            Description = "Kılıç saldırısını hazırlık/şarj aşamasında ne kadar uzun tutarsan hasar o kadar artar (en fazla +%65). Bu beceri olmadan şarj süresi ekstra hasar vermez.",
            Cost = 1,
            CooldownSeconds = 0f,
            DurationSeconds = 0f,
            Tier = -1,
            Column = 0,
            Prerequisites = Array.Empty<AOTSkillId>()
        },
        new AOTSkillDefinition
        {
            Id = AOTSkillId.AutoReload,
            Branch = AOTSkillBranch.Passive,
            Name = "Otomatik Yenileme",
            ShortLabel = "OTO\nYENİLEME",
            Description = "Kılıç mühimmatı tamamen bittiğinde R tuşuna basmadan normal yenileme animasyonunu ve süresini otomatik başlatır.",
            Cost = 1,
            CooldownSeconds = 0f,
            DurationSeconds = 0f,
            Tier = 5,
            Column = 0,
            Prerequisites = new[] { AOTSkillId.AutoNapeLock }
        },
        new AOTSkillDefinition
        {
            Id = AOTSkillId.SupplyHeal,
            Branch = AOTSkillBranch.Passive,
            Name = "İkmal Tedavisi",
            ShortLabel = "İKMAL\nTEDAVİSİ",
            Description = "İkmal istasyonunda başarılı ikmal yaptığında maksimum canının %25'ini yeniler. Blouse Family bonusuyla birlikte (%75'e kadar) çalışır.",
            Cost = 1,
            CooldownSeconds = 0f,
            DurationSeconds = 0f,
            Tier = 6,
            Column = 0,
            Prerequisites = new[] { AOTSkillId.AutoReload }
        },
        new AOTSkillDefinition
        {
            Id = AOTSkillId.Ghost,
            Branch = AOTSkillBranch.Passive,
            Name = "Hayalet",
            ShortLabel = "HAYALET",
            Description = "Çift basarak attığın tüm boostlarda (Space, S, A, D) Titanların içinden geçmeni sağlar.",
            Cost = 1,
            CooldownSeconds = 0f,
            DurationSeconds = 0f,
            Tier = 7,
            Column = 0,
            Prerequisites = new[] { AOTSkillId.SupplyHeal }
        },

        // ACTIVE SKILLS
        new AOTSkillDefinition
        {
            Id = AOTSkillId.WeakPointSense,
            Branch = AOTSkillBranch.Active,
            Name = "Zayıf Nokta Algısı",
            ShortLabel = "ZAYIF\nNOKTA",
            Description = "Yakındaki Titanların ense noktasını 8 saniye işaretler; işaretli Titanlar 2 kat hasar alır.",
            Cost = 1,
            CooldownSeconds = 18f,
            DurationSeconds = 8f,
            Tier = 0,
            Column = 0,
            Prerequisites = Array.Empty<AOTSkillId>()
        },
        new AOTSkillDefinition
        {
            Id = AOTSkillId.EmergencyBladeSwap,
            Branch = AOTSkillBranch.Active,
            Name = "Acil Bıçak Değişimi",
            ShortLabel = "BIÇAK\nDEĞİŞ.",
            Description = "Bekleme süresi olmadan kılıçlarını anında yeniden doldurur.",
            Cost = 1,
            CooldownSeconds = 20f,
            DurationSeconds = 0f,
            Tier = 1,
            Column = 0,
            Prerequisites = new[] { AOTSkillId.WeakPointSense }
        },
        new AOTSkillDefinition
        {
            Id = AOTSkillId.InstantRevive,
            Branch = AOTSkillBranch.Active,
            Name = "Instant Revive",
            ShortLabel = "INSTANT\nREVIVE",
            Description = "Revive mesafesindeki bayılmış bir takım arkadaşını anında ayağa kaldırır.",
            Cost = 1,
            CooldownSeconds = 25f,
            DurationSeconds = 0f,
            Tier = 2,
            Column = 0,
            Prerequisites = new[] { AOTSkillId.EmergencyBladeSwap }
        },
        new AOTSkillDefinition
        {
            Id = AOTSkillId.SharpReflex,
            Branch = AOTSkillBranch.Active,
            Name = "Keskin Refleks",
            ShortLabel = "KESKİN\nREFLEKS",
            Description = "6 saniye boyunca kılıç saldırılarının hazırlık ve toparlanma süresini %40 azaltır.",
            Cost = 2,
            CooldownSeconds = SharpReflexCooldown,
            DurationSeconds = SharpReflexDuration,
            Tier = 3,
            Column = 0,
            Prerequisites = new[] { AOTSkillId.InstantRevive }
        },
        new AOTSkillDefinition
        {
            Id = AOTSkillId.DeadlyStrike,
            Branch = AOTSkillBranch.Active,
            Name = "Ölümcül Darbe",
            ShortLabel = "ÖLÜMCÜL\nDARBE",
            Description = "Bir sonraki başarılı Titan vuruşu 2 kat hasar verir; ıskalanırsa etkisi kaybolmaz.",
            Cost = 2,
            CooldownSeconds = DeadlyStrikeCooldown,
            DurationSeconds = 0f,
            Tier = 4,
            Column = 0,
            Prerequisites = new[] { AOTSkillId.SharpReflex }
        },
        new AOTSkillDefinition
        {
            Id = AOTSkillId.LastGas,
            Branch = AOTSkillBranch.Active,
            Name = "Son Gaz",
            ShortLabel = "SON\nGAZ",
            Description = "Anında gaz kapasitesinin %5'ini yeniler ve 5 saniye hareket hızını %15 artırır.",
            Cost = 1,
            CooldownSeconds = LastGasCooldown,
            DurationSeconds = LastGasDuration,
            Tier = 5,
            Column = 0,
            Prerequisites = new[] { AOTSkillId.DeadlyStrike }
        },
        new AOTSkillDefinition
        {
            Id = AOTSkillId.LifeSupport,
            Branch = AOTSkillBranch.Active,
            Name = "Yaşam Desteği",
            ShortLabel = "YAŞAM\nDESTEĞİ",
            Description = "Anında maksimum canının %30'unu yeniler (canı maks. sınırı aşmaz; tam canda kullanılamaz). Cooldown: 25 saniye.",
            Cost = 2,
            CooldownSeconds = LifeSupportCooldown,
            DurationSeconds = 0f,
            Tier = 6,
            Column = 0,
            Prerequisites = new[] { AOTSkillId.LastGas }
        }
    };

    private static readonly Dictionary<AOTSkillId, AOTSkillDefinition> DefinitionMap = BuildMap();
    private static readonly Dictionary<AOTSkillId, float> CooldownRemaining = new Dictionary<AOTSkillId, float>();

    public static float WeakPointSenseRemaining { get; private set; }
    public static float SharpReflexRemaining { get; private set; }
    public static bool DeadlyStrikeReady { get; private set; }
    public static float LastGasRemaining { get; private set; }
    public static int MissionXpEarned { get; private set; }
    public static int MissionCreditsEarned { get; private set; }
    public static int MissionLevelUps { get; private set; }
    public static int MissionStartLevel { get; private set; } = 1;

    static Dictionary<AOTSkillId, AOTSkillDefinition> BuildMap()
    {
        var map = new Dictionary<AOTSkillId, AOTSkillDefinition>();
        for (int i = 0; i < Definitions.Length; i++)
            map[Definitions[i].Id] = Definitions[i];
        return map;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetRuntimeState()
    {
        CooldownRemaining.Clear();
        WeakPointSenseRemaining = 0f;
        SharpReflexRemaining = 0f;
        DeadlyStrikeReady = false;
        LastGasRemaining = 0f;
        MissionXpEarned = 0;
        MissionCreditsEarned = 0;
        MissionLevelUps = 0;
        MissionStartLevel = Level;
    }

    public static int Level => TemporaryTestUnlimited ? 999 : Mathf.Max(1, PlayerPrefs.GetInt(LevelKey, 1));
    public static int CurrentXp => Mathf.Max(0, PlayerPrefs.GetInt(XpKey, 0));
    public static int SkillPoints => TemporaryTestUnlimited ? 999 : Mathf.Max(0, PlayerPrefs.GetInt(SkillPointsKey, 0));

    public static int GetXpRequiredForNextLevel(int level)
    {
        int safeLevel = Mathf.Max(1, level);
        return Mathf.Max(100, Mathf.RoundToInt(100f * Mathf.Pow(1.18f, safeLevel - 1)));
    }

    public static int XpRequiredForNextLevel => GetXpRequiredForNextLevel(Level);
    public static float LevelProgress01 => Mathf.Clamp01((float)CurrentXp / Mathf.Max(1, XpRequiredForNextLevel));

    public static int GetRequiredLevel(AOTMissionRank rank) => MinimumMissionLevels[Mathf.Clamp((int)rank, 0, MinimumMissionLevels.Length - 1)];
    public static int GetXpPerTitan(AOTMissionRank rank) => XpPerTitan[Mathf.Clamp((int)rank, 0, XpPerTitan.Length - 1)];
    public static int GetCreditsPerTitan(AOTMissionRank rank) => CreditsPerTitan[Mathf.Clamp((int)rank, 0, CreditsPerTitan.Length - 1)];

    public static IReadOnlyList<AOTSkillDefinition> AllSkills => Definitions;

    public static List<AOTSkillDefinition> GetSkillsByBranch(AOTSkillBranch branch)
    {
        var list = new List<AOTSkillDefinition>();
        for (int i = 0; i < Definitions.Length; i++)
            if (Definitions[i].Branch == branch) list.Add(Definitions[i]);
        return list;
    }

    public static AOTSkillDefinition GetDefinition(AOTSkillId id)
    {
        return DefinitionMap.TryGetValue(id, out AOTSkillDefinition def) ? def : null;
    }

    public static void ResetMissionTracking()
    {
        MissionXpEarned = 0;
        MissionCreditsEarned = 0;
        MissionLevelUps = 0;
        MissionStartLevel = Level;
        WeakPointSenseRemaining = 0f;
        SharpReflexRemaining = 0f;
        DeadlyStrikeReady = false;
        LastGasRemaining = 0f;
        CooldownRemaining.Clear();
    }

    /// <summary>Awards individual XP and coin rewards for a single confirmed Titan kill.</summary>
    public static void AwardTitanKillRewards(AOTMissionRank rank)
    {
        int xpGain = GetXpPerTitan(rank);
        int creditGain = GetCreditsPerTitan(rank);

        AddXp(xpGain);
        AOTProgression.AddCurrency(creditGain);

        MissionXpEarned += xpGain;
        MissionCreditsEarned += creditGain;
    }

    /// <summary>Awards bonus XP and coin rewards (e.g. completed optional objectives) without altering Titan kill payouts.</summary>
    public static void AwardBonusRewards(int xpGain, int creditGain)
    {
        int safeXp = Mathf.Max(0, xpGain);
        int safeCredits = Mathf.Max(0, creditGain);
        if (safeXp > 0)
        {
            AddXp(safeXp);
            MissionXpEarned += safeXp;
        }
        if (safeCredits > 0)
        {
            AOTProgression.AddCurrency(safeCredits);
            MissionCreditsEarned += safeCredits;
        }
    }

    public static int AddXp(int amount)
    {
        if (amount <= 0 || TemporaryTestUnlimited) return 0;

        int level = Level;
        int xp = CurrentXp + amount;
        int skillPoints = SkillPoints;
        int leveledUp = 0;

        while (xp >= GetXpRequiredForNextLevel(level))
        {
            xp -= GetXpRequiredForNextLevel(level);
            level++;
            skillPoints++;
            leveledUp++;
        }

        PlayerPrefs.SetInt(LevelKey, level);
        PlayerPrefs.SetInt(XpKey, xp);
        PlayerPrefs.SetInt(SkillPointsKey, skillPoints);
        PlayerPrefs.Save();

        MissionLevelUps += leveledUp;
        return leveledUp;
    }

    public static bool IsUnlocked(AOTSkillId id)
    {
        return PlayerPrefs.GetInt(SkillUnlockedPrefix + (int)id, 0) != 0;
    }

    public static bool ArePrerequisitesMet(AOTSkillId id)
    {
        AOTSkillDefinition def = GetDefinition(id);
        if (def == null || def.Prerequisites == null) return false;
        for (int i = 0; i < def.Prerequisites.Length; i++)
            if (!IsUnlocked(def.Prerequisites[i])) return false;
        return true;
    }

    public static bool CanUnlock(AOTSkillId id)
    {
        AOTSkillDefinition def = GetDefinition(id);
        if (def == null || IsUnlocked(id)) return false;
        if (!ArePrerequisitesMet(id)) return false;
        return SkillPoints >= def.Cost;
    }

    public static bool TryUnlock(AOTSkillId id)
    {
        if (!CanUnlock(id)) return false;
        AOTSkillDefinition def = GetDefinition(id);
        if (!TemporaryTestUnlimited)
            PlayerPrefs.SetInt(SkillPointsKey, Mathf.Max(0, SkillPoints - def.Cost));
        PlayerPrefs.SetInt(SkillUnlockedPrefix + (int)id, 1);
        PlayerPrefs.Save();
        return true;
    }

    public static int GetTotalSpentSkillPoints()
    {
        int total = 0;
        for (int i = 0; i < Definitions.Length; i++)
            if (IsUnlocked(Definitions[i].Id))
                total += Definitions[i].Cost;
        return total;
    }

    public static bool CanResetSkills()
    {
        return GetTotalSpentSkillPoints() > 0 && AOTProgression.Currency >= SkillResetCost;
    }

    public static bool TryResetSkills()
    {
        if (!CanResetSkills()) return false;
        int refund = GetTotalSpentSkillPoints();
        if (!AOTProgression.TrySpendCurrency(SkillResetCost)) return false;

        for (int i = 0; i < Definitions.Length; i++)
            PlayerPrefs.SetInt(SkillUnlockedPrefix + (int)Definitions[i].Id, 0);

        for (int s = 0; s < ActiveSlotCount; s++)
            PlayerPrefs.SetInt(ActiveSlotPrefix + s, -1);

        if (!TemporaryTestUnlimited)
            PlayerPrefs.SetInt(SkillPointsKey, SkillPoints + refund);
        PlayerPrefs.Save();

        CooldownRemaining.Clear();
        WeakPointSenseRemaining = 0f;
        SharpReflexRemaining = 0f;
        DeadlyStrikeReady = false;
        LastGasRemaining = 0f;
        return true;
    }

    public static bool TryGetSlotSkill(int slotIndex, out AOTSkillId skillId)
    {
        skillId = default;
        if (slotIndex < 0 || slotIndex >= ActiveSlotCount) return false;
        int raw = PlayerPrefs.GetInt(ActiveSlotPrefix + slotIndex, -1);
        if (raw < 0) return false;
        AOTSkillId candidate = (AOTSkillId)raw;
        AOTSkillDefinition def = GetDefinition(candidate);
        if (def == null || def.Branch != AOTSkillBranch.Active || !IsUnlocked(candidate))
            return false;
        skillId = candidate;
        return true;
    }

    public static int FindSlotForSkill(AOTSkillId skillId)
    {
        for (int i = 0; i < ActiveSlotCount; i++)
        {
            if (TryGetSlotSkill(i, out AOTSkillId assigned) && assigned == skillId)
                return i;
        }
        return -1;
    }

    public static bool TryAssignSkillToSlot(AOTSkillId skillId, int slotIndex)
    {
        if (slotIndex < 0 || slotIndex >= ActiveSlotCount) return false;
        AOTSkillDefinition def = GetDefinition(skillId);
        if (def == null || def.Branch != AOTSkillBranch.Active || !IsUnlocked(skillId)) return false;

        // Prevent the same skill from occupying multiple slots
        for (int i = 0; i < ActiveSlotCount; i++)
        {
            if (PlayerPrefs.GetInt(ActiveSlotPrefix + i, -1) == (int)skillId)
                PlayerPrefs.SetInt(ActiveSlotPrefix + i, -1);
        }

        PlayerPrefs.SetInt(ActiveSlotPrefix + slotIndex, (int)skillId);
        PlayerPrefs.Save();
        return true;
    }

    public static void ClearSlot(int slotIndex)
    {
        if (slotIndex < 0 || slotIndex >= ActiveSlotCount) return;
        PlayerPrefs.SetInt(ActiveSlotPrefix + slotIndex, -1);
        PlayerPrefs.Save();
    }

    public static void TickCooldowns(float deltaTime)
    {
        if (deltaTime <= 0f) return;

        if (WeakPointSenseRemaining > 0f)
            WeakPointSenseRemaining = Mathf.Max(0f, WeakPointSenseRemaining - deltaTime);

        if (SharpReflexRemaining > 0f)
            SharpReflexRemaining = Mathf.Max(0f, SharpReflexRemaining - deltaTime);

        if (LastGasRemaining > 0f)
            LastGasRemaining = Mathf.Max(0f, LastGasRemaining - deltaTime);

        if (CooldownRemaining.Count == 0) return;
        var keys = new List<AOTSkillId>(CooldownRemaining.Keys);
        for (int i = 0; i < keys.Count; i++)
        {
            AOTSkillId key = keys[i];
            float next = CooldownRemaining[key] - deltaTime;
            if (next <= 0f) CooldownRemaining.Remove(key);
            else CooldownRemaining[key] = next;
        }
    }

    public static float GetCooldownRemaining(AOTSkillId id)
    {
        return CooldownRemaining.TryGetValue(id, out float rem) ? Mathf.Max(0f, rem) : 0f;
    }

    public static bool IsOnCooldown(AOTSkillId id) => GetCooldownRemaining(id) > 0.001f;

    public static void StartCooldown(AOTSkillId id)
    {
        AOTSkillDefinition def = GetDefinition(id);
        if (def == null || def.CooldownSeconds <= 0f) return;
        CooldownRemaining[id] = Mathf.Clamp(def.CooldownSeconds, 0.5f, MaxAllowedCooldown);
    }

    public static void ActivateWeakPointSense()
    {
        AOTSkillDefinition def = GetDefinition(AOTSkillId.WeakPointSense);
        WeakPointSenseRemaining = def != null ? def.DurationSeconds : 8f;
        StartCooldown(AOTSkillId.WeakPointSense);
    }

    public static void ActivateSharpReflex()
    {
        AOTSkillDefinition def = GetDefinition(AOTSkillId.SharpReflex);
        SharpReflexRemaining = def != null ? def.DurationSeconds : SharpReflexDuration;
        StartCooldown(AOTSkillId.SharpReflex);
    }

    public static void ActivateDeadlyStrike()
    {
        DeadlyStrikeReady = true;
        StartCooldown(AOTSkillId.DeadlyStrike);
    }

    public static bool ConsumeDeadlyStrike()
    {
        if (!DeadlyStrikeReady) return false;
        DeadlyStrikeReady = false;
        return true;
    }

    public static void ActivateLastGas()
    {
        AOTSkillDefinition def = GetDefinition(AOTSkillId.LastGas);
        LastGasRemaining = def != null ? def.DurationSeconds : LastGasDuration;
        StartCooldown(AOTSkillId.LastGas);
    }

    // Passive effect getters used directly by existing gameplay scripts
    public static float GetReloadDurationMultiplier() =>
        IsUnlocked(AOTSkillId.FastReload) ? FastReloadDurationMultiplier : 1f;

    public static float GetReviveDurationMultiplier() =>
        IsUnlocked(AOTSkillId.Savior) ? SaviorReviveDurationMultiplier : 1f;

    public static float GetGasConsumptionMultiplier() =>
        IsUnlocked(AOTSkillId.GasSaver) ? GasSaverConsumptionMultiplier : 1f;

    public static float GetAttackSpeedDurationMultiplier() =>
        SharpReflexRemaining > 0f ? SharpReflexSpeedMultiplier : 1f;

    public static float GetMovementSpeedMultiplier() =>
        LastGasRemaining > 0f ? LastGasSpeedMultiplier : 1f;

    public static bool HasTitanSense => IsUnlocked(AOTSkillId.TitanSense);
    public static bool HasSavior => IsUnlocked(AOTSkillId.Savior);
    private const string AutoNapeLockEnabledPrefKey = "AOT_AutoNapeLockEnabled";
    public static bool HasAutoNapeLock => IsUnlocked(AOTSkillId.AutoNapeLock);
    public static bool IsAutoNapeLockEnabled
    {
        get => PlayerPrefs.GetInt(AutoNapeLockEnabledPrefKey, 1) != 0;
        set
        {
            PlayerPrefs.SetInt(AutoNapeLockEnabledPrefKey, value ? 1 : 0);
            PlayerPrefs.Save();
        }
    }
    public static bool IsAutoNapeLockActive => HasAutoNapeLock && IsAutoNapeLockEnabled;
    public static bool HasStrongPreparation => IsUnlocked(AOTSkillId.StrongPreparation);
    public static bool HasAutoReload => IsUnlocked(AOTSkillId.AutoReload);
    public static bool HasSupplyHeal => IsUnlocked(AOTSkillId.SupplyHeal);
    public static bool HasGhost => IsUnlocked(AOTSkillId.Ghost);

    public static float GetChargeDamageMultiplier(float chargeRatio)
    {
        if (!HasStrongPreparation) return 1f;
        return Mathf.Lerp(StrongPrepMinMultiplier, StrongPrepMaxMultiplier, Mathf.Clamp01(chargeRatio));
    }
}
