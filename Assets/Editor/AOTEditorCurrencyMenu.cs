#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;

public static class AOTEditorCurrencyMenu
{
    private const string CurrencyKey = "AOT_Credits";

    [MenuItem("Tools/AOT/Credits/+1.000 CR")]
    public static void Add1000Credits()
    {
        AddCredits(1000);
    }

    [MenuItem("Tools/AOT/Credits/+10.000 CR")]
    public static void Add10000Credits()
    {
        AddCredits(10000);
    }

    [MenuItem("Tools/AOT/Credits/Sıfırla (0 CR)")]
    public static void ResetCredits()
    {
        PlayerPrefs.SetInt(CurrencyKey, 0);
        PlayerPrefs.Save();
        Debug.Log("[AOT Editor] Kredi sıfırlandı: 0 CR");
    }

    private static void AddCredits(int amount)
    {
        int current = PlayerPrefs.GetInt(CurrencyKey, 0);
        int updated = Mathf.Max(0, current + amount);
        PlayerPrefs.SetInt(CurrencyKey, updated);
        PlayerPrefs.Save();
        Debug.Log($"[AOT Editor] +{amount} CR eklendi. Yeni bakiye: {updated} CR");
    }
}
#endif
