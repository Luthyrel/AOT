using UnityEngine;

/// <summary>
/// Manages a player being held by a Titan's mouth or hand grab.
/// During an arm grab, displays a random-position black square WASD QTE ONLY on the local grabbed player's screen.
/// Completing the QTE escapes and disables the grabbing arm via the existing TitanHealth.TryTriggerArmDisable system.
/// </summary>
[DefaultExecutionOrder(40)]
[DisallowMultipleComponent]
public sealed class TitanGrabController : MonoBehaviour
{
    static readonly KeyCode[] QteKeys = { KeyCode.W, KeyCode.A, KeyCode.S, KeyCode.D };
    static readonly string[] QteLabels = { "W", "A", "S", "D" };

    public bool IsGrabbed { get; private set; }
    public bool IsArmGrabQteActive { get; private set; }
    public TitanHealth GrabbingTitan { get; private set; }
    public byte GrabArmSide { get; private set; } // 1 = Left, 2 = Right (0 = Mouth)

    private TitanPlayerController playerController;
    private CharacterController characterController;
    private TitanAttackIK cachedAttackIk;
    private Transform grabAnchor;
    private bool isMouthGrab;
    private bool isLocalControlled;
    private bool disabledCharacterController;
    private float qteExpiresAt;
    private float qteDuration;
    private int qteRequiredPresses;
    private int qteProgress;
    private int currentKeyIndex;
    private Vector2 currentBoxNormalizedPos; // [0..1]
    private bool qteResolved;
    private float wrongKeyFlashUntil;

    private static Texture2D blackBoxTexture;
    private static Texture2D borderTexture;
    private static GUIStyle keyLabelStyle;
    private static GUIStyle progressLabelStyle;

    void Awake()
    {
        playerController = GetComponent<TitanPlayerController>();
        characterController = GetComponent<CharacterController>();
    }

    void OnDisable()
    {
        RestoreCharacterController();
    }

    void RestoreCharacterController()
    {
        if (disabledCharacterController && characterController != null)
        {
            characterController.enabled = true;
            disabledCharacterController = false;
        }
    }

    public void BeginGrab(
        TitanHealth titan,
        Transform anchorTransform,
        bool mouthGrab,
        byte armSide,
        bool localPlayer,
        int requiredPresses,
        float duration)
    {
        if (titan == null) return;

        GrabbingTitan = titan;
        cachedAttackIk = titan.GetComponentInChildren<TitanAttackIK>();
        grabAnchor = anchorTransform;
        isMouthGrab = mouthGrab;
        GrabArmSide = mouthGrab ? (byte)0 : armSide;
        isLocalControlled = localPlayer;
        IsGrabbed = true;
        qteResolved = false;

        qteRequiredPresses = Mathf.Max(1, requiredPresses);
        qteDuration = Mathf.Max(1f, duration);
        qteExpiresAt = Time.time + qteDuration;
        qteProgress = 0;
        IsArmGrabQteActive = !mouthGrab && localPlayer;

        if (characterController == null)
            characterController = GetComponent<CharacterController>();
        if (characterController != null && characterController.enabled)
        {
            characterController.enabled = false;
            disabledCharacterController = true;
        }

        if (playerController != null)
            playerController.SetGrabbedState(true);

        if (IsArmGrabQteActive)
            PickNextQteKey();

        SnapToGrabAnchor();
    }

    public void EndGrab(Vector3? throwVelocity = null)
    {
        IsGrabbed = false;
        IsArmGrabQteActive = false;
        GrabbingTitan = null;
        cachedAttackIk = null;
        grabAnchor = null;
        GrabArmSide = 0;
        qteResolved = false;

        RestoreCharacterController();

        if (playerController != null)
        {
            playerController.SetGrabbedState(false);
            if (throwVelocity.HasValue)
                playerController.ApplyExternalThrowImpulse(throwVelocity.Value);
        }
    }

    void LateUpdate()
    {
        if (!IsGrabbed) return;

        if (GrabbingTitan == null || GrabbingTitan.IsDead)
        {
            EndGrab(Vector3.up * 4f);
            return;
        }

        SnapToGrabAnchor();
    }

    void SnapToGrabAnchor()
    {
        if (GrabbingTitan == null) return;

        if (cachedAttackIk == null)
            cachedAttackIk = GrabbingTitan.GetComponentInChildren<TitanAttackIK>();

        Vector3 anchorPos;
        bool hasGripBasis = false;
        Vector3 gripPalmNormal = Vector3.zero;
        Vector3 gripFingerDir = Vector3.zero;
        bool isLeft = GrabArmSide == 1;

        if (isMouthGrab)
        {
            anchorPos = cachedAttackIk != null
                ? cachedAttackIk.GetMouthAnchorWorldPosition()
                : GrabbingTitan.transform.position + GrabbingTitan.transform.forward * 1.4f + Vector3.up * 6.5f;
        }
        else
        {
            if (cachedAttackIk != null && cachedAttackIk.TryGetGrabGripBasis(isLeft, out Vector3 gripWorldPos, out Vector3 palmNormalWorld, out Vector3 fingerDirWorld))
            {
                anchorPos = gripWorldPos;
                gripPalmNormal = palmNormalWorld;
                gripFingerDir = fingerDirWorld;
                hasGripBasis = true;
            }
            else if (grabAnchor != null)
            {
                anchorPos = grabAnchor.position;
            }
            else if (GrabbingTitan.TryGetArmSegment(isLeft, out _, out Vector3 elbow, out Vector3 segHand))
            {
                Vector3 dir = segHand - elbow;
                float len = dir.magnitude;
                anchorPos = len > 0.001f ? segHand + (dir / len) * (len * 0.16f) : segHand;
            }
            else
            {
                anchorPos = GrabbingTitan.transform.position + GrabbingTitan.transform.forward * 1.8f + Vector3.up * 4.5f;
            }
        }

        // Rotate the visual character model (NOT the camera-carrying root on local player).
        Transform visual = playerController != null && playerController.animator != null && playerController.animator.transform != transform
            ? playerController.animator.transform
            : null;
        if (isMouthGrab)
        {
            // Lay the player sideways horizontally across the Titan's mouth so they shake left/right with the head.
            Vector3 headRight = cachedAttackIk != null && cachedAttackIk.GetHeadBone() != null
                ? cachedAttackIk.GetHeadBone().right
                : GrabbingTitan.transform.right;
            Vector3 headForward = cachedAttackIk != null && cachedAttackIk.GetHeadBone() != null
                ? cachedAttackIk.GetHeadBone().forward
                : GrabbingTitan.transform.forward;
            Vector3 sidewaysUp = headRight.sqrMagnitude > 0.0001f ? headRight.normalized : GrabbingTitan.transform.right;
            Vector3 biteForward = headForward - sidewaysUp * Vector3.Dot(headForward, sidewaysUp);
            if (biteForward.sqrMagnitude < 0.0001f)
                biteForward = Vector3.up;
            else
                biteForward.Normalize();
            Quaternion sidewaysRot = Quaternion.LookRotation(biteForward, sidewaysUp);
            if (visual != null)
                visual.rotation = sidewaysRot;
            else if (!isLocalControlled)
                transform.rotation = sidewaysRot;
        }
        else if (hasGripBasis)
        {
            // Thumb-side axis points roughly UP when holding a player upright inside the fist.
            Vector3 handUp = isLeft
                ? Vector3.Cross(gripPalmNormal, gripFingerDir)
                : Vector3.Cross(gripFingerDir, gripPalmNormal);
            if (handUp.sqrMagnitude < 0.0001f) handUp = Vector3.up;
            else handUp.Normalize();
            if (handUp.y < 0f) handUp = -handUp;

            Vector3 heldUp = Vector3.Slerp(Vector3.up, handUp, 0.55f).normalized;
            Vector3 outwardPalm = -gripPalmNormal;
            Vector3 heldForward = outwardPalm - heldUp * Vector3.Dot(outwardPalm, heldUp);
            if (heldForward.sqrMagnitude < 0.0001f)
                heldForward = -GrabbingTitan.transform.forward;
            else
                heldForward.Normalize();

            Quaternion heldRotation = Quaternion.LookRotation(heldForward, heldUp);
            if (visual != null)
                visual.rotation = heldRotation;
            else if (!isLocalControlled)
                transform.rotation = heldRotation;
        }

        // Snap the player's actual torso/chest bone directly onto the grip point inside the Titan's fist/mouth
        // (computed AFTER rotating visual so the chest stays pinned even when tilted/sideways).
        Vector3 torsoOffset = GetPlayerTorsoWorldOffset();
        transform.position = anchorPos - torsoOffset;
    }

    Vector3 GetPlayerTorsoWorldOffset()
    {
        Animator anim = playerController != null ? playerController.animator : GetComponentInChildren<Animator>();
        if (anim != null && anim.isHuman && anim.avatar != null && anim.avatar.isValid)
        {
            Transform torso = anim.GetBoneTransform(HumanBodyBones.Chest);
            if (torso == null) torso = anim.GetBoneTransform(HumanBodyBones.Spine);
            if (torso == null) torso = anim.GetBoneTransform(HumanBodyBones.Hips);
            if (torso != null)
                return torso.position - transform.position;
        }
        return Vector3.up * (characterController != null ? characterController.height * 0.55f : 0.9f);
    }

    void Update()
    {
        if (!IsGrabbed || !IsArmGrabQteActive || qteResolved)
            return;

        if (Time.time >= qteExpiresAt)
        {
            qteResolved = true;
            NotifyQteResult(false);
            return;
        }

        if (Input.GetKeyDown(QteKeys[currentKeyIndex]))
        {
            qteProgress++;
            if (qteProgress >= qteRequiredPresses)
            {
                qteResolved = true;
                NotifyQteResult(true);
            }
            else
            {
                PickNextQteKey();
            }
            return;
        }

        // Wrong W/A/S/D press lowers progress by 1 (never below 0) and briefly flashes the box border red.
        for (int i = 0; i < QteKeys.Length; i++)
        {
            if (i == currentKeyIndex) continue;
            if (Input.GetKeyDown(QteKeys[i]))
            {
                qteProgress = Mathf.Max(0, qteProgress - 1);
                qteExpiresAt -= 0.2f;
                wrongKeyFlashUntil = Time.time + 0.22f;
                PickNextQteKey();
                break;
            }
        }
    }

    void NotifyQteResult(bool escaped)
    {
        TitanHealth titan = GrabbingTitan;
        byte armSide = GrabArmSide;

        if (AOTMultiplayer.IsConnected && titan != null)
        {
            AOTNetworkTitan netTitan = titan.GetComponent<AOTNetworkTitan>();
            if (netTitan != null && netTitan.IsSpawned)
            {
                netTitan.ReportArmGrabQteResult(escaped);
                return;
            }
        }

        if (titan != null)
        {
            TitanAI ai = titan.GetComponent<TitanAI>();
            if (ai != null)
            {
                ai.ResolveArmGrabResult(escaped, armSide);
                return;
            }
        }

        // Safe fallback if AI/Titan vanished mid-frame.
        EndGrab(Vector3.up * 5f);
    }

    void PickNextQteKey()
    {
        int nextIdx = Random.Range(0, QteKeys.Length);
        if (QteKeys.Length > 1 && nextIdx == currentKeyIndex)
            nextIdx = (nextIdx + 1) % QteKeys.Length;
        currentKeyIndex = nextIdx;

        // Keep the black square well inside screen margins.
        currentBoxNormalizedPos = new Vector2(
            Random.Range(0.20f, 0.80f),
            Random.Range(0.22f, 0.72f)
        );
    }

    void OnGUI()
    {
        if (!IsGrabbed || !IsArmGrabQteActive || !isLocalControlled || qteResolved)
            return;

        EnsureStyles();

        float scale = Mathf.Clamp(Screen.height / 1080f, 0.75f, 1.35f);
        float boxSize = 92f * scale;
        float cx = currentBoxNormalizedPos.x * Screen.width;
        float cy = currentBoxNormalizedPos.y * Screen.height;
        Rect outerRect = new Rect(cx - boxSize * 0.5f, cy - boxSize * 0.5f, boxSize, boxSize);
        float b = 3f * scale;
        Rect innerRect = new Rect(outerRect.x + b, outerRect.y + b, outerRect.width - b * 2f, outerRect.height - b * 2f);

        Color prevColor = GUI.color;
        if (Time.time < wrongKeyFlashUntil)
            GUI.color = new Color(1f, 0.2f, 0.2f, 1f);
        GUI.DrawTexture(outerRect, borderTexture);
        GUI.color = prevColor;
        GUI.DrawTexture(innerRect, blackBoxTexture);

        keyLabelStyle.fontSize = Mathf.RoundToInt(44f * scale);
        GUI.Label(innerRect, QteLabels[currentKeyIndex], keyLabelStyle);

        float remain = Mathf.Max(0f, qteExpiresAt - Time.time);
        Rect progressRect = new Rect(outerRect.x - 40f * scale, outerRect.yMax + 6f * scale, outerRect.width + 80f * scale, 26f * scale);
        progressLabelStyle.fontSize = Mathf.RoundToInt(17f * scale);
        GUI.Label(progressRect, $"{qteProgress}/{qteRequiredPresses}  •  {remain:0.0}s", progressLabelStyle);
    }

    static void EnsureStyles()
    {
        if (blackBoxTexture == null)
        {
            blackBoxTexture = new Texture2D(1, 1);
            blackBoxTexture.SetPixel(0, 0, Color.black);
            blackBoxTexture.Apply();
        }
        if (borderTexture == null)
        {
            borderTexture = new Texture2D(1, 1);
            borderTexture.SetPixel(0, 0, new Color(0.92f, 0.92f, 0.92f, 1f));
            borderTexture.Apply();
        }
        if (keyLabelStyle == null)
        {
            keyLabelStyle = new GUIStyle(GUI.skin.label)
            {
                alignment = TextAnchor.MiddleCenter,
                fontStyle = FontStyle.Bold,
                normal = { textColor = Color.white }
            };
        }
        if (progressLabelStyle == null)
        {
            progressLabelStyle = new GUIStyle(GUI.skin.label)
            {
                alignment = TextAnchor.MiddleCenter,
                fontStyle = FontStyle.Bold,
                normal = { textColor = new Color(0.95f, 0.85f, 0.55f, 1f) }
            };
        }
    }
}
