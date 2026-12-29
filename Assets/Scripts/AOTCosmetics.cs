using System;
using System.Collections.Generic;
using UnityEngine;

public enum AOTCosmeticCategory
{
    GasTrail = 0,
    BladeTrail = 1
}

public enum AOTCosmeticRarity
{
    Common = 0,
    Rare = 1,
    Epic = 2,
    Legendary = 3
}

public enum AOTCrateType
{
    GasTrailCrate = 0,
    BladeTrailCrate = 1
}

public sealed class AOTCosmeticItem
{
    public string id;
    public string displayName;
    public string description;
    public AOTCosmeticCategory category;
    public AOTCosmeticRarity rarity;
    public Color primaryColor;
    public Color secondaryColor;
    public float emissionIntensity;
    public bool isDefault;
    public int duplicateRefund;
}

public sealed class AOTCrateDefinition
{
    public AOTCrateType type;
    public string displayName;
    public string description;
    public AOTCosmeticCategory category;
    public int price;
    public Color accentColor;
}

/// <summary>
/// Manages cosmetic items (ODM Gas Trails & Blade Glow/Trails), owned crates in Inventory,
/// unowned-first rarity-based crate rolling, ownership persistence, and equipped state.
/// </summary>
public static class AOTCosmetics
{
    public static event Action OnCosmeticsChanged;

    private const string OwnedKeyPrefix = "AOT_Cosmetic_Owned_";
    private const string CrateCountKeyPrefix = "AOT_Cosmetic_CrateCount_";
    private const string EquipGasKey = "AOT_Cosmetic_Equip_GasTrail";
    private const string EquipBladeKey = "AOT_Cosmetic_Equip_BladeTrail";
    private const string OrderKey = "AOT_Cosmetic_Order";

    // Crate drop odds across unlockable (non-default) items only.
    public const float ChanceRare = 0.60f;
    public const float ChanceEpic = 0.28f;
    public const float ChanceLegendary = 0.12f;

    public static readonly AOTCosmeticItem[] AllItems =
    {
        // ODM Gas Trail Colors
        new AOTCosmeticItem
        {
            id = "gas_white",
            displayName = "Beyaz",
            description = "Standart Keşif Birliği gaz izi. Temiz ve dengeli görünüm.",
            category = AOTCosmeticCategory.GasTrail,
            rarity = AOTCosmeticRarity.Common,
            primaryColor = new Color(0.95f, 0.96f, 0.98f, 0.85f),
            secondaryColor = new Color(0.78f, 0.82f, 0.88f, 0.0f),
            emissionIntensity = 0.0f,
            isDefault = true,
            duplicateRefund = 100
        },
        new AOTCosmeticItem
        {
            id = "gas_ice_blue",
            displayName = "Buz Mavisi",
            description = "Soğuk ve parlak buz mavisi ODM gaz izi.",
            category = AOTCosmeticCategory.GasTrail,
            rarity = AOTCosmeticRarity.Rare,
            primaryColor = new Color(0.35f, 0.82f, 1.00f, 0.92f),
            secondaryColor = new Color(0.10f, 0.45f, 0.95f, 0.0f),
            emissionIntensity = 1.2f,
            isDefault = false,
            duplicateRefund = 175
        },
        new AOTCosmeticItem
        {
            id = "gas_emerald",
            displayName = "Zümrüt Yeşili",
            description = "Keskin zümrüt tonlarında yüksek basınçlı gaz izi.",
            category = AOTCosmeticCategory.GasTrail,
            rarity = AOTCosmeticRarity.Rare,
            primaryColor = new Color(0.22f, 0.92f, 0.56f, 0.92f),
            secondaryColor = new Color(0.06f, 0.52f, 0.30f, 0.0f),
            emissionIntensity = 1.2f,
            isDefault = false,
            duplicateRefund = 175
        },
        new AOTCosmeticItem
        {
            id = "gas_purple_crimson",
            displayName = "Mor / Kızıl",
            description = "Mordan kızıla geçen çift renkli nadir gaz izi.",
            category = AOTCosmeticCategory.GasTrail,
            rarity = AOTCosmeticRarity.Epic,
            primaryColor = new Color(0.72f, 0.24f, 0.96f, 0.95f),
            secondaryColor = new Color(0.95f, 0.16f, 0.34f, 0.0f),
            emissionIntensity = 1.6f,
            isDefault = false,
            duplicateRefund = 275
        },
        new AOTCosmeticItem
        {
            id = "gas_gold",
            displayName = "Altın Sarısı",
            description = "Güneş gibi parlayan efsanevi altın ODM gaz izi.",
            category = AOTCosmeticCategory.GasTrail,
            rarity = AOTCosmeticRarity.Legendary,
            primaryColor = new Color(1.00f, 0.84f, 0.24f, 0.98f),
            secondaryColor = new Color(1.00f, 0.54f, 0.10f, 0.0f),
            emissionIntensity = 2.0f,
            isDefault = false,
            duplicateRefund = 450
        },

        // Blade Glow / Trail Colors
        new AOTCosmeticItem
        {
            id = "blade_steel",
            displayName = "Çelik",
            description = "Standart ultra sert çelik kılıç görünümü ve hafif iz.",
            category = AOTCosmeticCategory.BladeTrail,
            rarity = AOTCosmeticRarity.Common,
            primaryColor = new Color(0.86f, 0.90f, 0.95f, 0.85f),
            secondaryColor = new Color(0.60f, 0.66f, 0.75f, 0.0f),
            emissionIntensity = 0.0f,
            isDefault = true,
            duplicateRefund = 120
        },
        new AOTCosmeticItem
        {
            id = "blade_blue_lightning",
            displayName = "Mavi Şimşek",
            description = "Elektrik yüklü mavi kılıç parlaması ve keskin savurma izi.",
            category = AOTCosmeticCategory.BladeTrail,
            rarity = AOTCosmeticRarity.Rare,
            primaryColor = new Color(0.28f, 0.76f, 1.00f, 0.95f),
            secondaryColor = new Color(0.12f, 0.36f, 1.00f, 0.0f),
            emissionIntensity = 2.0f,
            isDefault = false,
            duplicateRefund = 200
        },
        new AOTCosmeticItem
        {
            id = "blade_green_energy",
            displayName = "Yeşil Enerji",
            description = "Canlı yeşil enerji kaplamalı kılıç parlaması ve izi.",
            category = AOTCosmeticCategory.BladeTrail,
            rarity = AOTCosmeticRarity.Rare,
            primaryColor = new Color(0.28f, 0.98f, 0.50f, 0.95f),
            secondaryColor = new Color(0.08f, 0.60f, 0.28f, 0.0f),
            emissionIntensity = 2.0f,
            isDefault = false,
            duplicateRefund = 200
        },
        new AOTCosmeticItem
        {
            id = "blade_crimson_flame",
            displayName = "Kırmızı Alev",
            description = "Alev tonlarında kızıl kılıç parlaması ve yakıcı savurma izi.",
            category = AOTCosmeticCategory.BladeTrail,
            rarity = AOTCosmeticRarity.Epic,
            primaryColor = new Color(1.00f, 0.24f, 0.20f, 0.96f),
            secondaryColor = new Color(1.00f, 0.55f, 0.12f, 0.0f),
            emissionIntensity = 2.4f,
            isDefault = false,
            duplicateRefund = 320
        },
        new AOTCosmeticItem
        {
            id = "blade_gold_light",
            displayName = "Altın Işık",
            description = "Göz alıcı efsanevi altın kılıç parlaması ve ışık izi.",
            category = AOTCosmeticCategory.BladeTrail,
            rarity = AOTCosmeticRarity.Legendary,
            primaryColor = new Color(1.00f, 0.86f, 0.28f, 1.00f),
            secondaryColor = new Color(1.00f, 0.64f, 0.12f, 0.0f),
            emissionIntensity = 2.8f,
            isDefault = false,
            duplicateRefund = 500
        }
    };

    public static readonly AOTCrateDefinition[] AllCrates =
    {
        new AOTCrateDefinition
        {
            type = AOTCrateType.GasTrailCrate,
            displayName = "ODM Gaz İzi Kasası",
            description = "Açtığında sahip olmadığın rastgele bir ODM gaz izi rengi çıkar.",
            category = AOTCosmeticCategory.GasTrail,
            price = 350,
            accentColor = new Color(0.32f, 0.78f, 0.98f, 1f)
        },
        new AOTCrateDefinition
        {
            type = AOTCrateType.BladeTrailCrate,
            displayName = "Kılıç İzi Kasası",
            description = "Açtığında sahip olmadığın rastgele bir kılıç parlama / iz efekti çıkar.",
            category = AOTCosmeticCategory.BladeTrail,
            price = 400,
            accentColor = new Color(1.00f, 0.42f, 0.30f, 1f)
        }
    };

    private static bool orderInitialized;
    private static readonly List<string> ownedOrder = new List<string>();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetCache()
    {
        orderInitialized = false;
        ownedOrder.Clear();
    }

    static void EnsureInitialized()
    {
        if (orderInitialized) return;
        orderInitialized = true;
        ownedOrder.Clear();

        string saved = PlayerPrefs.GetString(OrderKey, string.Empty);
        if (!string.IsNullOrEmpty(saved))
        {
            string[] parts = saved.Split(',');
            for (int i = 0; i < parts.Length; i++)
            {
                string id = parts[i].Trim();
                if (!string.IsNullOrEmpty(id) && GetById(id) != null && !ownedOrder.Contains(id))
                    ownedOrder.Add(id);
            }
        }

        bool changed = false;
        for (int i = 0; i < AllItems.Length; i++)
        {
            AOTCosmeticItem item = AllItems[i];
            if (item.isDefault || PlayerPrefs.GetInt(OwnedKeyPrefix + item.id, 0) != 0)
            {
                if (!ownedOrder.Contains(item.id))
                {
                    ownedOrder.Add(item.id);
                    changed = true;
                }
            }
        }

        if (changed)
            SaveOrder();
    }

    static void SaveOrder()
    {
        PlayerPrefs.SetString(OrderKey, string.Join(",", ownedOrder));
    }

    public static AOTCosmeticItem GetById(string id)
    {
        if (string.IsNullOrEmpty(id)) return null;
        for (int i = 0; i < AllItems.Length; i++)
        {
            if (AllItems[i].id == id)
                return AllItems[i];
        }
        return null;
    }

    public static AOTCrateDefinition GetCrate(AOTCrateType type)
    {
        for (int i = 0; i < AllCrates.Length; i++)
        {
            if (AllCrates[i].type == type)
                return AllCrates[i];
        }
        return AllCrates[0];
    }

    public static int GetCrateCount(AOTCrateType type)
    {
        return Mathf.Max(0, PlayerPrefs.GetInt(CrateCountKeyPrefix + type, 0));
    }

    public static int GetTotalCrateCount()
    {
        int total = 0;
        for (int i = 0; i < AllCrates.Length; i++)
            total += GetCrateCount(AllCrates[i].type);
        return total;
    }

    static void SetCrateCount(AOTCrateType type, int count)
    {
        PlayerPrefs.SetInt(CrateCountKeyPrefix + type, Mathf.Max(0, count));
        PlayerPrefs.Save();
    }

    public static bool TryBuyCrate(AOTCrateType type)
    {
        AOTCrateDefinition crate = GetCrate(type);
        if (crate == null) return false;
        if (!AOTProgression.TrySpendCurrency(crate.price)) return false;

        SetCrateCount(type, GetCrateCount(type) + 1);
        OnCosmeticsChanged?.Invoke();
        return true;
    }

    public static bool IsOwned(string id)
    {
        EnsureInitialized();
        AOTCosmeticItem item = GetById(id);
        if (item == null) return false;
        if (item.isDefault) return true;
        return PlayerPrefs.GetInt(OwnedKeyPrefix + item.id, 0) != 0;
    }

    public static List<AOTCosmeticItem> GetOwnedItems()
    {
        EnsureInitialized();
        var result = new List<AOTCosmeticItem>(ownedOrder.Count);
        for (int i = 0; i < ownedOrder.Count; i++)
        {
            AOTCosmeticItem item = GetById(ownedOrder[i]);
            if (item != null && IsOwned(item.id))
                result.Add(item);
        }
        return result;
    }

    public static List<AOTCosmeticItem> GetCratePool(AOTCrateType crateType)
    {
        AOTCrateDefinition crate = GetCrate(crateType);
        var pool = new List<AOTCosmeticItem>();
        for (int i = 0; i < AllItems.Length; i++)
        {
            AOTCosmeticItem item = AllItems[i];
            if (!item.isDefault && item.category == crate.category)
                pool.Add(item);
        }
        return pool;
    }

    public static string GetEquippedId(AOTCosmeticCategory category)
    {
        string key = category == AOTCosmeticCategory.GasTrail ? EquipGasKey : EquipBladeKey;
        string fallback = category == AOTCosmeticCategory.GasTrail ? "gas_white" : "blade_steel";
        string saved = PlayerPrefs.GetString(key, fallback);
        if (GetById(saved) == null || !IsOwned(saved))
            return fallback;
        return saved;
    }

    public static AOTCosmeticItem GetEquippedItem(AOTCosmeticCategory category)
    {
        return GetById(GetEquippedId(category)) ?? GetById(category == AOTCosmeticCategory.GasTrail ? "gas_white" : "blade_steel");
    }

    public static bool IsEquipped(string id)
    {
        AOTCosmeticItem item = GetById(id);
        if (item == null) return false;
        return GetEquippedId(item.category) == id;
    }

    public static bool Equip(string id)
    {
        AOTCosmeticItem item = GetById(id);
        if (item == null || !IsOwned(id)) return false;

        string key = item.category == AOTCosmeticCategory.GasTrail ? EquipGasKey : EquipBladeKey;
        PlayerPrefs.SetString(key, item.id);
        PlayerPrefs.Save();
        OnCosmeticsChanged?.Invoke();
        return true;
    }

    public static void GrantOwnership(string id)
    {
        EnsureInitialized();
        AOTCosmeticItem item = GetById(id);
        if (item == null) return;

        PlayerPrefs.SetInt(OwnedKeyPrefix + item.id, 1);
        if (!ownedOrder.Contains(item.id))
        {
            ownedOrder.Add(item.id);
            SaveOrder();
        }
        PlayerPrefs.Save();
    }

    /// <summary>
    /// Consumes 1 owned crate from Inventory and rolls a reward.
    /// Starter/default items never drop, while already-owned unlockable items can drop again
    /// and refund duplicate credits.
    /// </summary>
    public static bool TryOpenOwnedCrate(AOTCrateType crateType, out AOTCosmeticItem rolledItem, out bool wasDuplicate, out int refundCredits)
    {
        rolledItem = null;
        wasDuplicate = false;
        refundCredits = 0;

        int ownedCrates = GetCrateCount(crateType);
        if (ownedCrates <= 0) return false;

        SetCrateCount(crateType, ownedCrates - 1);

        List<AOTCosmeticItem> pool = GetCratePool(crateType);
        rolledItem = RollWeightedFromPool(pool);
        if (rolledItem == null) return false;

        if (IsOwned(rolledItem.id))
        {
            wasDuplicate = true;
            refundCredits = rolledItem.duplicateRefund;
            AOTProgression.AddCurrency(refundCredits);
        }
        else
        {
            GrantOwnership(rolledItem.id);
        }

        OnCosmeticsChanged?.Invoke();
        return true;
    }

    static AOTCosmeticItem RollWeightedFromPool(List<AOTCosmeticItem> pool)
    {
        if (pool == null || pool.Count == 0) return null;

        float totalWeight = 0f;
        for (int i = 0; i < pool.Count; i++)
            totalWeight += GetRarityWeight(pool[i].rarity);

        float pick = UnityEngine.Random.Range(0f, totalWeight);
        float acc = 0f;
        for (int i = 0; i < pool.Count; i++)
        {
            acc += GetRarityWeight(pool[i].rarity);
            if (pick <= acc)
                return pool[i];
        }
        return pool[pool.Count - 1];
    }

    static float GetRarityWeight(AOTCosmeticRarity rarity)
    {
        switch (rarity)
        {
            case AOTCosmeticRarity.Rare: return ChanceRare;
            case AOTCosmeticRarity.Epic: return ChanceEpic;
            case AOTCosmeticRarity.Legendary: return ChanceLegendary;
            default: return 0.50f;
        }
    }

    public static string GetRarityName(AOTCosmeticRarity rarity)
    {
        switch (rarity)
        {
            case AOTCosmeticRarity.Common: return "SIRADAN";
            case AOTCosmeticRarity.Rare: return "NADİR";
            case AOTCosmeticRarity.Epic: return "EPİK";
            case AOTCosmeticRarity.Legendary: return "EFSANEVİ";
            default: return "SIRADAN";
        }
    }

    public static Color GetRarityColor(AOTCosmeticRarity rarity)
    {
        switch (rarity)
        {
            case AOTCosmeticRarity.Common: return new Color(0.70f, 0.74f, 0.78f, 1f);
            case AOTCosmeticRarity.Rare: return new Color(0.28f, 0.68f, 0.98f, 1f);
            case AOTCosmeticRarity.Epic: return new Color(0.78f, 0.36f, 0.98f, 1f);
            case AOTCosmeticRarity.Legendary: return new Color(1.00f, 0.78f, 0.22f, 1f);
            default: return Color.white;
        }
    }

    public static string GetCategoryName(AOTCosmeticCategory category)
    {
        return category == AOTCosmeticCategory.GasTrail ? "ODM Gaz İzi" : "Kılıç Parlama / İzi";
    }
}
