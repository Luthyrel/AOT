using UnityEngine;

/// <summary>
/// Shared desktop key bindings. Mobile controls use the touch HUD instead.
/// The lowercase aliases preserve compatibility with older project scripts.
/// </summary>
public static class TitanKeybinds
{
    public enum Action
    {
        Forward,
        Backward,
        Left,
        Right,
        Jump,
        LeftHook,
        RightHook,
        Attack,
        Reload
    }

    private static readonly KeyCode[] defaults =
    {
        KeyCode.W,
        KeyCode.S,
        KeyCode.A,
        KeyCode.D,
        KeyCode.Space,
        KeyCode.Q,
        KeyCode.E,
        KeyCode.Mouse0,
        KeyCode.R
    };

    private static readonly string[] names =
    {
        "Forward", "Backward", "Left", "Right",
        "Jump", "LeftHook", "RightHook", "Attack", "Reload"
    };

    private static readonly KeyCode[] keys = new KeyCode[9];
    private static bool loaded;

    // Compatibility aliases used by existing movement/ODM code.
    public static KeyCode forward => Get(Action.Forward);
    public static KeyCode backward => Get(Action.Backward);
    public static KeyCode left => Get(Action.Left);
    public static KeyCode right => Get(Action.Right);
    public static KeyCode jump => Get(Action.Jump);
    public static KeyCode leftHook => Get(Action.LeftHook);
    public static KeyCode rightHook => Get(Action.RightHook);
    public static KeyCode attack => Get(Action.Attack);

    public static void Load()
    {
        for (int i = 0; i < keys.Length; i++)
            keys[i] = (KeyCode)PlayerPrefs.GetInt("TitanKey_" + names[i], (int)defaults[i]);

        // If old saved preferences contain duplicate assignments, safely reset them.
        for (int i = 0; i < keys.Length; i++)
        {
            for (int j = 0; j < i; j++)
            {
                if (keys[i] != keys[j]) continue;
                for (int k = 0; k < keys.Length; k++)
                    keys[k] = defaults[k];
                i = keys.Length;
                break;
            }
        }

        loaded = true;
    }

    public static KeyCode Get(Action action)
    {
        EnsureLoaded();
        return keys[(int)action];
    }

    public static void Set(Action action, KeyCode newKey)
    {
        EnsureLoaded();
        if (newKey == KeyCode.None || newKey == KeyCode.Escape)
            return;

        int targetIndex = (int)action;
        KeyCode oldKey = keys[targetIndex];
        if (oldKey == newKey)
            return;

        // If another action already uses the selected key, swap the assignments.
        for (int i = 0; i < keys.Length; i++)
        {
            if (i == targetIndex || keys[i] != newKey)
                continue;

            keys[i] = oldKey;
            PlayerPrefs.SetInt("TitanKey_" + names[i], (int)oldKey);
            break;
        }

        keys[targetIndex] = newKey;
        PlayerPrefs.SetInt("TitanKey_" + names[targetIndex], (int)newKey);
        PlayerPrefs.Save();
    }

    public static bool GetKeyDown(Action action)
    {
        KeyCode key = Get(action);
        if (IsMouseKey(key))
            return Input.GetMouseButtonDown((int)key - (int)KeyCode.Mouse0);
        return Input.GetKeyDown(key);
    }

    public static bool GetKeyUp(Action action)
    {
        KeyCode key = Get(action);
        if (IsMouseKey(key))
            return Input.GetMouseButtonUp((int)key - (int)KeyCode.Mouse0);
        return Input.GetKeyUp(key);
    }

    public static bool GetKey(Action action)
    {
        KeyCode key = Get(action);
        if (IsMouseKey(key))
            return Input.GetMouseButton((int)key - (int)KeyCode.Mouse0);
        return Input.GetKey(key);
    }

    private static bool IsMouseKey(KeyCode key)
    {
        return key >= KeyCode.Mouse0 && key <= KeyCode.Mouse6;
    }

    private static void EnsureLoaded()
    {
        if (!loaded)
            Load();
    }
}
