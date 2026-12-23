using System;
using System.Collections.Generic;
using UnityEngine;

public enum AOTFamilyTier
{
    Common,
    Uncommon,
    Rare,
    Epic,
    Legendary,
    Mythic
}

public enum AOTFamilyId
{
    None = 0,

    // Common (25%)
    Springer = 1,
    Kirstein = 2,
    Blouse = 3,

    // Uncommon (25%)
    Grice = 4,
    Galliard = 5,

    // Rare (20%)
    Arlert = 6,
    Smith = 7,

    // Epic (15%)
    Leonhart = 8,
    Braun = 9,
    Tybur = 10,

    // Legendary (10%)
    Ackerman = 11,
    Reiss = 12,

    // Mythic (5%)
    Yeager = 13
}

public sealed class AOTFamilyDefinition
{
    public AOTFamilyId Id;
    public AOTFamilyTier Tier;
    public string Name;
    public string UpperName;
    public string PassiveTitle;
    public string PassiveDescription;
}

/// <summary>Persistent AOTR-style Family collection, Spin odds, tier colors, and passive helpers.</summary>
public static class AOTFamilySystem
{
    private const string SpinsKey = "AOT_Family_Spins";
    private const string SelectedKey = "AOT_Family_Selected";
    private const string OwnedPrefix = "AOT_Family_Owned_";
    private const string FirstClearPrefix = "AOT_Family_FirstClear_";

    // Tier probabilities strictly sum to 100% (35 + 25 + 18 + 12 + 7 + 3 = 100).
    private static readonly float[] TierWeights = { 35f, 25f, 18f, 12f, 7f, 3f };

    private static readonly AOTFamilyDefinition[] Definitions =
    {
        // COMMON (25%)
        new AOTFamilyDefinition
        {
            Id = AOTFamilyId.Springer,
            Tier = AOTFamilyTier.Common,
            Name = "Springer",
            UpperName = "SPRINGER",
            PassiveTitle = "Acil Gaz Yenileme",
            PassiveDescription = "Gaz tamamen bittiğinde görev başına 1 kez otomatik olarak maksimum gazın %50'sini yeniler."
        },
        new AOTFamilyDefinition
        {
            Id = AOTFamilyId.Kirstein,
            Tier = AOTFamilyTier.Common,
            Name = "Kirstein",
            UpperName = "KIRSTEIN",
            PassiveTitle = "Ekstra Bıçak Seti",
            PassiveDescription = "Görev başlangıcında normal miktara ek olarak +1 tam yedek bıçak seti verir."
        },
        new AOTFamilyDefinition
        {
            Id = AOTFamilyId.Blouse,
            Tier = AOTFamilyTier.Common,
            Name = "Blouse",
            UpperName = "BLOUSE",
            PassiveTitle = "İkmal Desteği",
            PassiveDescription = "İkmal istasyonunu her başarılı kullandığında maksimum canının %50'sini yeniler."
        },

        // UNCOMMON (25%)
        new AOTFamilyDefinition
        {
            Id = AOTFamilyId.Grice,
            Tier = AOTFamilyTier.Uncommon,
            Name = "Grice",
            UpperName = "GRICE",
            PassiveTitle = "Kurtarıcı",
            PassiveDescription = "Bir takım arkadaşını dirilttiğinde kendi canının %35'ini yeniler; dirilen oyuncu %100 canla kalkar."
        },
        new AOTFamilyDefinition
        {
            Id = AOTFamilyId.Galliard,
            Tier = AOTFamilyTier.Uncommon,
            Name = "Galliard",
            UpperName = "GALLIARD",
            PassiveTitle = "Bıçak Yenileme",
            PassiveDescription = "Kendi öldürdüğün her 3 Titan'da bir bıçak setini tamamen yeniler."
        },

        // RARE (20%)
        new AOTFamilyDefinition
        {
            Id = AOTFamilyId.Arlert,
            Tier = AOTFamilyTier.Rare,
            Name = "Arlert",
            UpperName = "ARLERT",
            PassiveTitle = "Takım İkmal Desteği",
            PassiveDescription = "İkmal istasyonunu kullandığında diğer tüm hayatta olan takım arkadaşlarının canını %30 yeniler."
        },
        new AOTFamilyDefinition
        {
            Id = AOTFamilyId.Smith,
            Tier = AOTFamilyTier.Rare,
            Name = "Smith",
            UpperName = "SMITH",
            PassiveTitle = "Son Umut",
            PassiveDescription = "Tüm takım yere düştüğünde görev başarısız olmadan önce 1 kez herkesi %50 canla ayağa kaldırır."
        },

        // EPIC (15%)
        new AOTFamilyDefinition
        {
            Id = AOTFamilyId.Leonhart,
            Tier = AOTFamilyTier.Epic,
            Name = "Leonhart",
            UpperName = "LEONHART",
            PassiveTitle = "Dikenli Savunma",
            PassiveDescription = "Bir Titan'dan hasar aldığında o Titan'ın maksimum canının %10'unu geri yansıtır."
        },
        new AOTFamilyDefinition
        {
            Id = AOTFamilyId.Braun,
            Tier = AOTFamilyTier.Epic,
            Name = "Braun",
            UpperName = "BRAUN",
            PassiveTitle = "Son Direniş",
            PassiveDescription = "Görev başına 1 kez ölümcül hasarı engeller ve %50 canla yere düşmeden hayatta kalırsın."
        },
        new AOTFamilyDefinition
        {
            Id = AOTFamilyId.Tybur,
            Tier = AOTFamilyTier.Epic,
            Name = "Tybur",
            UpperName = "TYBUR",
            PassiveTitle = "Enerji Bariyeri",
            PassiveDescription = "Yere düştüğünde çevrende Titanların giremediği, takım arkadaşlarına açık mavi enerji kalkanı oluşur."
        },

        // LEGENDARY (10%)
        new AOTFamilyDefinition
        {
            Id = AOTFamilyId.Ackerman,
            Tier = AOTFamilyTier.Legendary,
            Name = "Ackerman",
            UpperName = "ACKERMAN",
            PassiveTitle = "Keskin Ustalık",
            PassiveDescription = "Başarılı Titan ense vuruşlarında bıçak dayanıklılığı tüketilmez."
        },
        new AOTFamilyDefinition
        {
            Id = AOTFamilyId.Reiss,
            Tier = AOTFamilyTier.Legendary,
            Name = "Reiss",
            UpperName = "REISS",
            PassiveTitle = "Kraliyet Kanı",
            PassiveDescription = "Can %30–%50 arasındayken alınan hasar %50 azalır; %30 altındayken verilen hasar %50 artar."
        },

        // MYTHIC (5%)
        new AOTFamilyDefinition
        {
            Id = AOTFamilyId.Yeager,
            Tier = AOTFamilyTier.Mythic,
            Name = "Yeager",
            UpperName = "YEAGER",
            PassiveTitle = "Otomatik Diriliş",
            PassiveDescription = "Görev başına 1 kez yere düştüğünde otomatik olarak %100 can, gaz ve bıçakla dirilirsin."
        }
    };

    private static readonly Dictionary<AOTFamilyId, AOTFamilyDefinition> DefinitionMap = BuildMap();
    private static readonly Dictionary<AOTFamilyTier, List<AOTFamilyId>> TierBuckets = BuildTierBuckets();

    // Per-mission passive runtime state (reset cleanly at mission start)
    public static bool SpringerUsedThisMission { get; private set; }
    public static bool SmithUsedThisMission { get; private set; }
    public static bool BraunUsedThisMission { get; private set; }
    public static bool YeagerUsedThisMission { get; private set; }
    public static int GalliardKillsSinceRefill { get; private set; }
    public static int LastMissionSpinsAwarded { get; private set; }
    private static bool missionSpinAwarded;

    public static IReadOnlyList<AOTFamilyDefinition> AllFamilies => Definitions;
    public static int AvailableSpins => Mathf.Max(0, PlayerPrefs.GetInt(SpinsKey, 0));
    public static AOTFamilyId SelectedFamily
    {
        get
        {
            int raw = PlayerPrefs.GetInt(SelectedKey, 0);
            AOTFamilyId id = (AOTFamilyId)raw;
            if (id != AOTFamilyId.None && IsOwned(id)) return id;
            return AOTFamilyId.None;
        }
    }

    static Dictionary<AOTFamilyId, AOTFamilyDefinition> BuildMap()
    {
        var map = new Dictionary<AOTFamilyId, AOTFamilyDefinition>(Definitions.Length);
        for (int i = 0; i < Definitions.Length; i++)
            map[Definitions[i].Id] = Definitions[i];
        return map;
    }

    static Dictionary<AOTFamilyTier, List<AOTFamilyId>> BuildTierBuckets()
    {
        var buckets = new Dictionary<AOTFamilyTier, List<AOTFamilyId>>();
        foreach (AOTFamilyTier tier in Enum.GetValues(typeof(AOTFamilyTier)))
            buckets[tier] = new List<AOTFamilyId>();
        for (int i = 0; i < Definitions.Length; i++)
            buckets[Definitions[i].Tier].Add(Definitions[i].Id);
        return buckets;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStaticState()
    {
        ResetMissionTracking();
    }

    public static void ResetMissionTracking()
    {
        SpringerUsedThisMission = false;
        SmithUsedThisMission = false;
        BraunUsedThisMission = false;
        YeagerUsedThisMission = false;
        GalliardKillsSinceRefill = 0;
        LastMissionSpinsAwarded = 0;
        missionSpinAwarded = false;
    }

    public static void MarkSpringerUsed() => SpringerUsedThisMission = true;
    public static void MarkSmithUsed() => SmithUsedThisMission = true;
    public static void MarkBraunUsed() => BraunUsedThisMission = true;
    public static void MarkYeagerUsed() => YeagerUsedThisMission = true;

    public static bool RecordGalliardKill()
    {
        if (!IsActiveFamily(AOTFamilyId.Galliard)) return false;
        GalliardKillsSinceRefill++;
        if (GalliardKillsSinceRefill < 3) return false;
        GalliardKillsSinceRefill -= 3;
        return true;
    }

    public static AOTFamilyDefinition GetDefinition(AOTFamilyId id)
    {
        return DefinitionMap.TryGetValue(id, out AOTFamilyDefinition def) ? def : null;
    }

    public static bool IsOwned(AOTFamilyId id)
    {
        if (id == AOTFamilyId.None || !DefinitionMap.ContainsKey(id)) return false;
        return PlayerPrefs.GetInt(OwnedPrefix + (int)id, 0) == 1;
    }

    public static int GetOwnedCount()
    {
        int count = 0;
        for (int i = 0; i < Definitions.Length; i++)
            if (IsOwned(Definitions[i].Id)) count++;
        return count;
    }

    public static bool IsActiveFamily(AOTFamilyId id) => SelectedFamily == id;

    public static bool SelectFamily(AOTFamilyId id)
    {
        if (id != AOTFamilyId.None && !IsOwned(id)) return false;
        PlayerPrefs.SetInt(SelectedKey, (int)id);
        PlayerPrefs.Save();
        if (AOTMultiplayer.IsConnected && AOTMultiplayer.LocalPlayer != null)
        {
            AOTNetworkPlayer netPlayer = AOTMultiplayer.LocalPlayer.GetComponent<AOTNetworkPlayer>();
            if (netPlayer != null && netPlayer.IsSpawned && netPlayer.IsOwner)
                netPlayer.SyncSelectedFamily((int)id);
        }
        return true;
    }

    public static float GetTierChancePercent(AOTFamilyTier tier)
    {
        int idx = Mathf.Clamp((int)tier, 0, TierWeights.Length - 1);
        return TierWeights[idx];
    }

    public static string GetTierName(AOTFamilyTier tier)
    {
        switch (tier)
        {
            case AOTFamilyTier.Common: return "COMMON";
            case AOTFamilyTier.Uncommon: return "UNCOMMON";
            case AOTFamilyTier.Rare: return "RARE";
            case AOTFamilyTier.Epic: return "EPIC";
            case AOTFamilyTier.Legendary: return "LEGENDARY";
            case AOTFamilyTier.Mythic: return "MYTHIC";
            default: return "COMMON";
        }
    }

    /// <summary>Single central tier color palette shared by Spin, Collection, and Multiplayer TAB list.</summary>
    public static Color GetTierColor(AOTFamilyTier tier)
    {
        switch (tier)
        {
            case AOTFamilyTier.Common: return new Color(0.76f, 0.78f, 0.80f, 1f);
            case AOTFamilyTier.Uncommon: return new Color(0.36f, 0.82f, 0.48f, 1f);
            case AOTFamilyTier.Rare: return new Color(0.34f, 0.68f, 0.98f, 1f);
            case AOTFamilyTier.Epic: return new Color(0.72f, 0.40f, 0.96f, 1f);
            case AOTFamilyTier.Legendary: return new Color(0.98f, 0.76f, 0.24f, 1f);
            case AOTFamilyTier.Mythic: return new Color(0.98f, 0.28f, 0.34f, 1f);
            default: return new Color(0.76f, 0.78f, 0.80f, 1f);
        }
    }

    public static void AddSpins(int amount)
    {
        if (amount <= 0) return;
        PlayerPrefs.SetInt(SpinsKey, AvailableSpins + amount);
        PlayerPrefs.Save();
    }

    public static bool HasFirstCleared(AOTMissionRank rank) =>
        PlayerPrefs.GetInt(FirstClearPrefix + (int)rank, 0) == 1;

    /// <summary>
    /// Awards spins once per completed mission:
    /// +1 base completion, +1 for Hard or above, +1 first-time completion bonus per rank.
    /// </summary>
    public static int AwardMissionCompletionSpins(AOTMissionRank rank)
    {
        if (missionSpinAwarded) return 0;
        missionSpinAwarded = true;

        int awarded = 1;
        if (rank >= AOTMissionRank.Hard)
            awarded += 1;

        string firstClearKey = FirstClearPrefix + (int)rank;
        if (PlayerPrefs.GetInt(firstClearKey, 0) == 0)
        {
            PlayerPrefs.SetInt(firstClearKey, 1);
            awarded += 1;
        }

        LastMissionSpinsAwarded = awarded;
        AddSpins(awarded);
        return awarded;
    }

    /// <summary>Determines the real winning Family BEFORE spin animation starts and persists it immediately.</summary>
    public static bool TryRollSpin(out AOTFamilyId rolledId, out bool isNew)
    {
        rolledId = AOTFamilyId.None;
        isNew = false;

        int spins = AvailableSpins;
        if (spins <= 0) return false;

        PlayerPrefs.SetInt(SpinsKey, spins - 1);

        // 1. Pick tier by exact weighted probability (sum = 100%).
        float roll = UnityEngine.Random.Range(0f, 100f);
        float cumulative = 0f;
        AOTFamilyTier chosenTier = AOTFamilyTier.Common;
        for (int i = 0; i < TierWeights.Length; i++)
        {
            cumulative += TierWeights[i];
            if (roll <= cumulative)
            {
                chosenTier = (AOTFamilyTier)i;
                break;
            }
        }

        // 2. Pick a Family uniformly at random inside the chosen tier.
        List<AOTFamilyId> bucket = TierBuckets[chosenTier];
        if (bucket == null || bucket.Count == 0)
            bucket = TierBuckets[AOTFamilyTier.Common];

        rolledId = bucket[UnityEngine.Random.Range(0, bucket.Count)];
        isNew = !IsOwned(rolledId);
        if (isNew)
        {
            PlayerPrefs.SetInt(OwnedPrefix + (int)rolledId, 1);
            // Auto-equip if the player had no family selected yet.
            if (SelectedFamily == AOTFamilyId.None)
                PlayerPrefs.SetInt(SelectedKey, (int)rolledId);
        }

        PlayerPrefs.Save();
        return true;
    }

    public static AOTFamilyId GetRandomDisplayFamily()
    {
        if (Definitions.Length == 0) return AOTFamilyId.None;
        return Definitions[UnityEngine.Random.Range(0, Definitions.Length)].Id;
    }
}
