using System.Collections.Generic;
using UnityEngine;

/// <summary>Runtime execution and HUD for Active Skills, Cooldowns, Weak Point Sense, and Titan Sense outlines.</summary>
public sealed class AOTSkillEffects : MonoBehaviour
{
    private sealed class TitanOutlineEntry
    {
        public TitanHealth titan;
        public readonly AOTTitanOutlineFeature.TitanOutlineGroup group = new AOTTitanOutlineFeature.TitanOutlineGroup();
    }

    private TitanPlayerController player;
    private AOTNetworkPlayer networkPlayer;
    private Material outlineMaterial;
    private float nextTitanScanTime;
    private float skillFeedbackExpiresAt;
    private string skillFeedbackText = string.Empty;
    private readonly Dictionary<TitanHealth, TitanOutlineEntry> outlineEntries = new Dictionary<TitanHealth, TitanOutlineEntry>();
    private readonly List<AOTTitanOutlineFeature.TitanOutlineGroup> activeOutlineGroups = new List<AOTTitanOutlineFeature.TitanOutlineGroup>();
    private readonly List<TitanHealth> staleTitans = new List<TitanHealth>();
    private static readonly KeyCode[] SlotKeys = { KeyCode.Alpha1, KeyCode.Alpha2, KeyCode.Alpha3, KeyCode.Alpha4, KeyCode.Alpha5 };
    private GUIStyle slotNumberStyle, slotLabelStyle, slotCooldownStyle, napeStyle, feedbackStyle;
    private Texture2D darkSlotTex, goldTex, activeTex, cooldownTex;

    void Awake()
    {
        player = GetComponent<TitanPlayerController>();
        networkPlayer = GetComponent<AOTNetworkPlayer>();
        BuildTextures();
        EnsureOutlineMaterial();
    }

    void OnDisable()
    {
        ClearAllOutlines();
    }

    void OnDestroy()
    {
        ClearAllOutlines();
        if (outlineMaterial != null) Destroy(outlineMaterial);
        if (darkSlotTex != null) Destroy(darkSlotTex);
        if (goldTex != null) Destroy(goldTex);
        if (activeTex != null) Destroy(activeTex);
        if (cooldownTex != null) Destroy(cooldownTex);
    }

    void EnsureOutlineMaterial()
    {
        if (outlineMaterial != null) return;
        Shader shader = Shader.Find("Hidden/AOT/TitanOutline");
        if (shader == null) return;
        outlineMaterial = new Material(shader)
        {
            hideFlags = HideFlags.HideAndDontSave
        };
        outlineMaterial.SetColor("_OutlineColor", new Color(1f, 1f, 1f, 0.95f));
        outlineMaterial.SetFloat("_OutlineWidth", 2.5f);
    }

    void Update()
    {
        if (player == null) player = GetComponent<TitanPlayerController>();
        if (networkPlayer == null) networkPlayer = GetComponent<AOTNetworkPlayer>();

        // In multiplayer, only the local owning player controls skills and Titan Sense outlines.
        if (AOTMultiplayer.IsConnected && networkPlayer != null && !networkPlayer.IsOwner)
            return;

        bool isLocalActive = player != null && !AOTGameRuntime.IsMenuOpen && AOTProgression.MissionActive;
        if (!isLocalActive)
        {
            ClearAllOutlines();
            return;
        }

        if (!TitanPauseMenu.IsLocalPaused && Time.timeScale > 0f)
        {
            AOTSkillSystem.TickCooldowns(Time.deltaTime);

            if (!player.isDead && !player.IsDowned && !player.IsReviving)
                HandleSlotHotkeys();
        }

        UpdateTitanSenseOutlines();
    }

    void HandleSlotHotkeys()
    {
        for (int i = 0; i < AOTSkillSystem.ActiveSlotCount; i++)
        {
            if (Input.GetKeyDown(SlotKeys[i]))
                TryActivateSlot(i);
        }
    }

    void TryActivateSlot(int slotIndex)
    {
        if (!AOTSkillSystem.TryGetSlotSkill(slotIndex, out AOTSkillId skillId))
            return; // Empty or locked slot

        if (AOTSkillSystem.IsOnCooldown(skillId))
        {
            float rem = AOTSkillSystem.GetCooldownRemaining(skillId);
            ShowFeedback("BEKLEME SÜRESİ: " + Mathf.CeilToInt(rem) + "s");
            return;
        }

        switch (skillId)
        {
            case AOTSkillId.WeakPointSense:
                AOTSkillSystem.ActivateWeakPointSense();
                if (AOTMultiplayer.IsConnected && networkPlayer != null && networkPlayer.IsSpawned)
                {
                    networkPlayer.ActivateWeakPointSense();
                    ShowFeedback("ZAYIF NOKTA ALGISI AKTİF (2X HASAR)");
                }
                else
                {
                    int marked = MarkNearbyTitansLocal();
                    ShowFeedback(marked > 0
                        ? $"ZAYIF NOKTA ALGISI: {marked} TİTAN (2X HASAR)"
                        : "MENZİLDE TİTAN YOK");
                }
                break;

            case AOTSkillId.EmergencyBladeSwap:
                int maxBlades = AOTProgression.GetBladeDurability();
                if (AOTProgression.MissionBladeUsesRemaining >= maxBlades)
                {
                    ShowFeedback("KILIÇLAR ZATEN DOLU");
                    return;
                }
                if (player != null)
                {
                    player.TriggerInstantBladeSwap();
                    AOTSkillSystem.StartCooldown(AOTSkillId.EmergencyBladeSwap);
                    ShowFeedback("KILIÇLAR ANINDA YENİLENDİ");
                }
                break;

            case AOTSkillId.InstantRevive:
                if (!AOTMultiplayer.IsConnected || networkPlayer == null)
                {
                    ShowFeedback("SADECE MULTIPLAYER MODDA KULLANILIR");
                    return;
                }
                if (!networkPlayer.TryUseInstantRevive())
                {
                    ShowFeedback("MESAFEDE BAYILMIŞ TAKIM ARKADAŞI YOK");
                    return;
                }
                AOTSkillSystem.StartCooldown(AOTSkillId.InstantRevive);
                ShowFeedback("INSTANT REVIVE KULLANILDI");
                break;

            case AOTSkillId.SharpReflex:
                AOTSkillSystem.ActivateSharpReflex();
                ShowFeedback("KESKİN REFLEKS AKTİF (6s)");
                break;

            case AOTSkillId.DeadlyStrike:
                AOTSkillSystem.ActivateDeadlyStrike();
                if (AOTMultiplayer.IsConnected && networkPlayer != null && networkPlayer.IsSpawned)
                    networkPlayer.ActivateDeadlyStrike();
                ShowFeedback("ÖLÜMCÜL DARBE HAZIR (2X HASAR)");
                break;

            case AOTSkillId.LastGas:
                AOTSkillSystem.ActivateLastGas();
                if (player != null && player.odmController != null)
                    player.odmController.RestoreGasPercent(AOTSkillSystem.LastGasRestorePercent);
                if (AOTMultiplayer.IsConnected && networkPlayer != null && networkPlayer.IsSpawned)
                    networkPlayer.ActivateLastGas();
                ShowFeedback("SON GAZ AKTİF (+%5 GAZ, +%15 HIZ)");
                break;
        }
    }

    void ShowFeedback(string text)
    {
        skillFeedbackText = text;
        skillFeedbackExpiresAt = Time.unscaledTime + 1.8f;
    }

    void UpdateTitanSenseOutlines()
    {
        if (!AOTSkillSystem.HasTitanSense)
        {
            ClearAllOutlines();
            return;
        }

        EnsureOutlineMaterial();
        if (outlineMaterial == null)
        {
            AOTTitanOutlineFeature.ClearState();
            return;
        }

        if (Time.unscaledTime >= nextTitanScanTime)
        {
            nextTitanScanTime = Time.unscaledTime + 0.25f;
            ScanAndRegisterTitans();
        }

        staleTitans.Clear();
        activeOutlineGroups.Clear();
        foreach (var kv in outlineEntries)
        {
            TitanHealth titan = kv.Key;
            TitanOutlineEntry entry = kv.Value;
            if (titan == null || titan.IsDead || !titan.gameObject.activeInHierarchy || entry.group.renderers.Count == 0)
            {
                staleTitans.Add(titan);
                continue;
            }

            activeOutlineGroups.Add(entry.group);
        }

        for (int i = 0; i < staleTitans.Count; i++)
            outlineEntries.Remove(staleTitans[i]);

        AOTTitanOutlineFeature.SetState(activeOutlineGroups.Count > 0, outlineMaterial, activeOutlineGroups);
    }

    void ScanAndRegisterTitans()
    {
        TitanHealth[] titans = FindObjectsByType<TitanHealth>();
        for (int i = 0; i < titans.Length; i++)
        {
            TitanHealth titan = titans[i];
            if (titan == null || titan.IsDead || !titan.gameObject.activeInHierarchy || outlineEntries.ContainsKey(titan))
                continue;
            RegisterOutlineForTitan(titan);
        }
    }

    void RegisterOutlineForTitan(TitanHealth titan)
    {
        var entry = new TitanOutlineEntry { titan = titan };

        SkinnedMeshRenderer[] skinned = titan.GetComponentsInChildren<SkinnedMeshRenderer>(false);
        for (int i = 0; i < skinned.Length; i++)
        {
            SkinnedMeshRenderer smr = skinned[i];
            if (smr == null || smr.sharedMesh == null) continue;
            int submeshes = AOTTitanOutlineFeature.GetSubMeshCount(smr);
            if (submeshes <= 0) continue;
            entry.group.renderers.Add(smr);
            entry.group.submeshCounts.Add(submeshes);
        }

        MeshRenderer[] meshRenderers = titan.GetComponentsInChildren<MeshRenderer>(false);
        for (int i = 0; i < meshRenderers.Length; i++)
        {
            MeshRenderer mr = meshRenderers[i];
            if (mr == null) continue;
            int submeshes = AOTTitanOutlineFeature.GetSubMeshCount(mr);
            if (submeshes <= 0) continue;
            entry.group.renderers.Add(mr);
            entry.group.submeshCounts.Add(submeshes);
        }

        if (entry.group.renderers.Count > 0)
            outlineEntries[titan] = entry;
    }

    void ClearAllOutlines()
    {
        outlineEntries.Clear();
        activeOutlineGroups.Clear();
        AOTTitanOutlineFeature.ClearState();
    }

    void OnGUI()
    {
        if (AOTGameRuntime.IsMenuOpen || !AOTProgression.MissionActive || player == null || player.isDead)
            return;
        if (AOTMultiplayer.IsConnected && networkPlayer != null && !networkPlayer.IsOwner)
            return;

        float scale = Mathf.Clamp(Mathf.Min(Screen.width / 1600f, Screen.height / 900f), 0.55f, 1.25f);
        EnsureStyles(scale);

        DrawWeakPointMarkers(scale);

        DrawActiveSkillSlots(scale);

        if (Time.unscaledTime < skillFeedbackExpiresAt && !string.IsNullOrEmpty(skillFeedbackText))
        {
            float w = Mathf.Min(420f * scale, Screen.width * 0.7f);
            Rect rect = new Rect((Screen.width - w) * 0.5f, Screen.height - 220f * scale, w, 28f * scale);
            GUI.DrawTexture(rect, darkSlotTex);
            GUI.Label(rect, skillFeedbackText, feedbackStyle);
        }
    }

    int MarkNearbyTitansLocal()
    {
        if (player == null) return 0;
        float rangeSqr = AOTSkillSystem.WeakPointSenseRange * AOTSkillSystem.WeakPointSenseRange;
        Vector3 origin = player.transform.position;
        int marked = 0;
        TitanHealth[] titans = FindObjectsByType<TitanHealth>();
        for (int i = 0; i < titans.Length; i++)
        {
            TitanHealth titan = titans[i];
            if (titan == null || titan.IsDead || !titan.gameObject.activeInHierarchy) continue;
            if ((titan.transform.position - origin).sqrMagnitude <= rangeSqr)
            {
                titan.ApplyWeakPointMarkLocal(AOTSkillSystem.WeakPointSenseDuration);
                marked++;
            }
        }
        return marked;
    }

    void DrawWeakPointMarkers(float scale)
    {
        Camera cam = Camera.main;
        if (cam == null) return;

        TitanHealth[] titans = FindObjectsByType<TitanHealth>();
        float pulse = 0.85f + 0.15f * Mathf.Sin(Time.unscaledTime * 8f);
        Color prev = GUI.color;

        for (int i = 0; i < titans.Length; i++)
        {
            TitanHealth titan = titans[i];
            if (titan == null || titan.IsDead || !titan.IsWeakPointMarked) continue;

            Vector3 nape = titan.NapeWorldPosition;
            Vector3 screen = cam.WorldToScreenPoint(nape);
            if (screen.z <= 0.5f) continue;

            float sx = screen.x;
            float sy = Screen.height - screen.y;
            if (sx < -40f || sx > Screen.width + 40f || sy < -40f || sy > Screen.height + 40f) continue;

            float size = Mathf.Clamp(28f * scale * pulse, 18f, 38f);
            GUI.color = new Color(1f, 0.22f, 0.18f, 0.92f);
            GUI.DrawTexture(new Rect(sx - size * 0.5f, sy - 1.5f, size, 3f), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(sx - 1.5f, sy - size * 0.5f, 3f, size), Texture2D.whiteTexture);

            GUI.color = new Color(1f, 0.85f, 0.35f, 0.95f);
            GUI.DrawTexture(new Rect(sx - 4f, sy - 4f, 8f, 8f), Texture2D.whiteTexture);

            int dist = Mathf.RoundToInt(screen.z);
            GUI.color = Color.white;
            GUI.Label(new Rect(sx - 48f * scale, sy + size * 0.55f, 96f * scale, 18f * scale),
                "2X ENSE " + dist + "m", napeStyle);
        }

        GUI.color = prev;
    }

    void DrawActiveSkillSlots(float scale)
    {
        float slotSize = 58f * scale;
        float gap = 8f * scale;
        float totalW = AOTSkillSystem.ActiveSlotCount * slotSize + (AOTSkillSystem.ActiveSlotCount - 1) * gap;
        float startX = Screen.width - totalW - 22f * scale;
        float startY = Screen.height - slotSize - 22f * scale;

        Color prev = GUI.color;
        for (int i = 0; i < AOTSkillSystem.ActiveSlotCount; i++)
        {
            Rect r = new Rect(startX + i * (slotSize + gap), startY, slotSize, slotSize);
            bool hasSkill = AOTSkillSystem.TryGetSlotSkill(i, out AOTSkillId skillId);
            bool isWeakActive = hasSkill && skillId == AOTSkillId.WeakPointSense && AOTSkillSystem.WeakPointSenseRemaining > 0f;
            bool isReflexActive = hasSkill && skillId == AOTSkillId.SharpReflex && AOTSkillSystem.SharpReflexRemaining > 0f;
            bool isDeadlyReady = hasSkill && skillId == AOTSkillId.DeadlyStrike && AOTSkillSystem.DeadlyStrikeReady;
            bool isLastGasActive = hasSkill && skillId == AOTSkillId.LastGas && AOTSkillSystem.LastGasRemaining > 0f;
            bool isSkillActive = isWeakActive || isReflexActive || isDeadlyReady || isLastGasActive;
            float cooldown = hasSkill ? AOTSkillSystem.GetCooldownRemaining(skillId) : 0f;

            GUI.DrawTexture(r, isSkillActive ? activeTex : darkSlotTex);

            // Border
            float b = Mathf.Max(1f, 1.5f * scale);
            GUI.color = hasSkill ? new Color(0.82f, 0.70f, 0.36f, 0.95f) : new Color(0.45f, 0.45f, 0.48f, 0.5f);
            GUI.DrawTexture(new Rect(r.x, r.y, r.width, b), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(r.x, r.yMax - b, r.width, b), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(r.x, r.y, b, r.height), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(r.xMax - b, r.y, b, r.height), Texture2D.whiteTexture);
            GUI.color = Color.white;

            GUI.Label(new Rect(r.x + 4f * scale, r.y + 2f * scale, 18f * scale, 16f * scale),
                (i + 1).ToString(), slotNumberStyle);

            if (hasSkill)
            {
                AOTSkillDefinition def = AOTSkillSystem.GetDefinition(skillId);
                GUI.Label(new Rect(r.x + 3f * scale, r.y + 12f * scale, r.width - 6f * scale, r.height - 16f * scale),
                    def != null ? def.ShortLabel : string.Empty, slotLabelStyle);

                if (cooldown > 0.01f)
                {
                    float maxCd = def != null && def.CooldownSeconds > 0f ? def.CooldownSeconds : 1f;
                    float fillH = r.height * Mathf.Clamp01(cooldown / maxCd);
                    GUI.DrawTexture(new Rect(r.x, r.yMax - fillH, r.width, fillH), cooldownTex);
                    GUI.Label(r, Mathf.CeilToInt(cooldown) + "s", slotCooldownStyle);
                }
                else if (isSkillActive)
                {
                    string activeText = isDeadlyReady
                        ? "2X" :
                        Mathf.CeilToInt(isWeakActive ? AOTSkillSystem.WeakPointSenseRemaining : (isReflexActive ? AOTSkillSystem.SharpReflexRemaining : AOTSkillSystem.LastGasRemaining)) + "s";
                    GUI.Label(new Rect(r.x, r.yMax - 18f * scale, r.width, 16f * scale),
                        activeText, slotNumberStyle);
                }
            }
        }
        GUI.color = prev;
    }

    void BuildTextures()
    {
        darkSlotTex = MakeTex(new Color(0.05f, 0.06f, 0.08f, 0.85f));
        goldTex = MakeTex(new Color(0.82f, 0.70f, 0.36f, 0.95f));
        activeTex = MakeTex(new Color(0.32f, 0.14f, 0.12f, 0.92f));
        cooldownTex = MakeTex(new Color(0.0f, 0.0f, 0.0f, 0.65f));
    }

    static Texture2D MakeTex(Color c)
    {
        var t = new Texture2D(1, 1, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave };
        t.SetPixel(0, 0, c);
        t.Apply();
        return t;
    }

    void EnsureStyles(float scale)
    {
        if (slotNumberStyle != null)
        {
            slotNumberStyle.fontSize = Mathf.Max(9, Mathf.RoundToInt(11f * scale));
            slotLabelStyle.fontSize = Mathf.Max(8, Mathf.RoundToInt(10f * scale));
            slotCooldownStyle.fontSize = Mathf.Max(11, Mathf.RoundToInt(16f * scale));
            napeStyle.fontSize = Mathf.Max(9, Mathf.RoundToInt(11f * scale));
            feedbackStyle.fontSize = Mathf.Max(10, Mathf.RoundToInt(13f * scale));
            return;
        }
        Font font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        slotNumberStyle = new GUIStyle(GUI.skin.label) { font = font, fontSize = 11, fontStyle = FontStyle.Bold, alignment = TextAnchor.UpperLeft, normal = { textColor = new Color(0.92f, 0.82f, 0.52f) } };
        slotLabelStyle = new GUIStyle(GUI.skin.label) { font = font, fontSize = 10, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter, wordWrap = true, normal = { textColor = Color.white } };
        slotCooldownStyle = new GUIStyle(GUI.skin.label) { font = font, fontSize = 16, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter, normal = { textColor = new Color(1f, 0.88f, 0.62f) } };
        napeStyle = new GUIStyle(GUI.skin.label) { font = font, fontSize = 11, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter, normal = { textColor = new Color(1f, 0.88f, 0.45f) } };
        feedbackStyle = new GUIStyle(GUI.skin.label) { font = font, fontSize = 13, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter, normal = { textColor = new Color(0.95f, 0.86f, 0.62f) } };
    }
}
