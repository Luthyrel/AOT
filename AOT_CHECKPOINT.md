# AOT Çalışan Durum Notu (Checkpoint)
Tarih: 2026-12-20

Bu dosya, kullanıcının oyun mekaniklerini ve animasyonlarını **çalışır durumda onayladığı** referans durumdur. Sonraki değişikliklerde bu ayarlar bozulmamalıdır.

## Korunacak Animasyon ve Mekanik Ayarları

### 1. Boost ve Takla Animasyonları (`TitanPlayerController.cs`, `TitanODMController.cs`, `AOTNetworkPlayer.cs`)
- **Space çift basış (ileri boost):** `SideBoostSpinDirection = 1` (orijinal barrel roll, beğenildi — değiştirilmeyecek).
- **A / D çift basış (yan boost):** `SideBoostSpinDirection = -1 / +1` (360° yan takla).
- **S çift basış (geri boost):** `SideBoostSpinDirection = 2` (360° geri takla, `Vector3.right` ekseninde).
- **Spin pivotu:** `UpdateProceduralVisuals()` içinde dondurulmuş `(hips + chest) * 0.5f` gövde merkezi pivotu; pivot ölçülürken o karede `visual.localPosition` üzerinde bulunan `currentAppliedLift` çıkarılır (çift `flightLift` ve daire çizme hatası önlenir).
- **Kanca atınca yan takla çakışma önlemi:** `sideJumpTimer > 0f` iken kanca tutunursa `playerController.CancelSideBoostSpin()` çağrılır.
- **Multiplayer senkronizasyonu:** `AOTNetworkPlayer.cs` içinde `spinDir == 2 ? 2 : (spinDir < 0 ? -1 : 1)`.

### 2. Zıplama Animasyonu (`Jumping.fbx.meta`, `ErenAnimator.controller`, `AOTJumpAnimatorInstaller.cs`)
- Klip: `Assets/Eren/aotwa-eren-yeager/Animations Eren/Jumping.fbx` (gerçek Mixamo mocap).
- Kırpılmış aralık: `firstFrame: 28`, `lastFrame: 82` (başlangıçtaki çömelme gecikmesi kesildi).
- State hızı: `1.15` (`~0.78 sn`, `CharacterController` havada kalma süresiyle uyumlu).
- Root kilitleri: `lockRootRotation = true`, `lockRootHeightY = true`, `lockRootPositionXZ = true`, `keepOriginalOrientation = false`, `keepOriginalPositionY = false`, `keepOriginalPositionXZ = false`, `heightFromFeet = false`.
- Installer `SessionKey`: `AOT_JumpAnimatorInstalled_v5`.
- Zıplama fiziği `CharacterController` tarafından yönetilir.

### 3. ODM Uçuş Geçişleri (`ErenAnimator.controller`, `AOTODMFlightAnimatorInstaller.cs`, `TitanPlayerController.cs`)
- `AnyState -> ODMFlight` ve `ODMFlight -> Idle`: `m_TransitionDuration: 0.35`, `m_InterruptionSource: 2` (`Destination`).
- `flightPoseTransitionDuration = 0.35f` (dikey kaldırma `flightModelVerticalOffset = 1.35f` ile senkron).

### 4. Kanca Kabloları ve Tutunma Karesi (`TitanODMController.cs`)
- Kablolar: `EffectiveCableWidth = 0.013f`, siyah (`Color.black`), sağ/sol aynı.
- Tutunma karesi: `OnGUI()` üzerinden ekran üstü overlay olarak çizilen küçük beyaz içi boş kare (`DrawHookMarkersOnGUI` / `DrawSingleHookMarker`). Zemin/duvar/Titan içine girse bile kesilmeden tam görünür. Kamera arkasında (`sp.z <= 0f`) çizilmez.

### 5. Titan Yüzey Kanca Algılaması (`TitanODMController.cs`)
- `Assets/Titans/Titan1.fbx.meta` → `animationType: 2` (Generic rig, `mixamorig:*` kemikleri).
- `FindTitanBone(...)` önce Humanoid kemiğini, yoksa `mixamorig:*` kemiğini (`mixamorig:Hips`, `Spine`, `Spine1`, `Spine2`, `Neck`, `Head`, `Left/RightArm`, `ForeArm`, `Hand`, `UpLeg`, `Leg`, `Foot`) kullanır.
- Kanca boş alan yerine gerçek gövde kapsüllerine tutunur ve Titan hareket ettiğinde kemiği takip eder.
- `Titan1.fbx`, Titan animasyonları, `TitanAI`, `TitanHealth`, `TitanCombat` ve ense hedeflemesi değiştirilmedi.

### 6. Kamera Zoom ve Ses/Momentum (`TitanPlayerController.cs`, `TitanODMController.cs`)
- Scroll zoom sabitleri (`private const`): `CameraZoomSpeed = 4.2f`, `CameraMinDistance = 3.3f`, `CameraMaxDistance = 4.9f`, `CameraZoomDamping = 6.5f`.
- Kanca bırakıldığında havada momentum korunur, yere değdiğinde (`isGrounded`) kayma anında durur ve kanca/gaz döngü sesi hemen kesilir.

### 7. Değiştirilmeyen Referans Dosya
- Orijinal `AoTWAErenYeager.blend` dosyasına dokunulmamıştır.
- Git kaydı önerisi: Unity dışındaki bir terminalde/GitHub Desktop'ta bu çalışan hâli `git add -A && git commit -m "Working baseline: ODM animations, jump, hooks, Titan targeting"` ile commit edebilirsiniz.
