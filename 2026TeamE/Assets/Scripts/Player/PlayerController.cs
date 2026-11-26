using System.Collections;
using System.Linq;
using Unity.VisualScripting;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;

public class PlayerController : MonoBehaviour
{
    Rigidbody rb;
    Animator animator;

    private bool CanMove = false;

    [Header("操作解禁の保険")]
    [Tooltip("導入演出が何らかの理由で終わらなかった場合に、強制的に操作を解禁するまでの秒数。0以下で無効。")]
    [SerializeField] private float controlEnableTimeout = 20f;

    public enum PlayerState
    {
        Normal,
        TakingDamage,
        GameOver,
        GameClear
    }
    public PlayerState currentState = PlayerState.Normal;

    [Header("ダメージ演出")]
    [SerializeField] private Renderer[] characterRenderers;
    [SerializeField] private float blinkInterval = 0.1f;
    [SerializeField] private Transform dropPoint;
    [SerializeField] private float dropForce = 5f;

    public GameObject sonar;

    [Header("プレイヤーパラメータ")]
    [SerializeField] float Speed = 5f;
    [SerializeField] float normalSpeed = 5f;
    [SerializeField] float dashSpeed = 10f;

    [Header("ジャンプ")]
    [Tooltip("ボタンを押し続けたときの最高到達点の高さ（ワールド単位）")]
    [SerializeField] float jumpHeight = 5f;
    [Tooltip("押し続けたとき、最高到達点に着くまでの時間（秒）。小さいほど速く鋭いジャンプになる")]
    [SerializeField] float jumpRiseTime = 0.4f;
    [Tooltip("足場から離れた直後でも、この時間（秒）以内ならジャンプできる")]
    [SerializeField] float coyoteTime = 0.1f;
    [Tooltip("着地の少し前に押しても、この時間（秒）以内に着地すればジャンプする")]
    [SerializeField] float jumpBufferTime = 0.12f;

    [Header("重力パラメータ")]
    [Tooltip("落下中の重力の倍率")]
    [SerializeField] float fallMultiplier = 4f;
    [Tooltip("上昇中にボタンを離したときの重力の倍率（小ジャンプ）")]
    [SerializeField] float lowJumpMultiplier = 3f;

    [Header("接地判定")]
    [SerializeField] LayerMask landLayer;
    [SerializeField] bool isGround = true;
    [SerializeField] Vector3 groundBoxExtents = new Vector3(0.35f, 0.15f, 0.35f);
    [SerializeField] Vector3 groundBoxOffset = new Vector3(0, 0.1f, 0);

    [Header("ドリルアクション")]
    [SerializeField] bool drillFlag = false;
    [SerializeField] float DrillDistance;
    [SerializeField] float DrillCD;
    [SerializeField] Transform miningZoneRoot;
    [SerializeField] private Transform drillPivot;
    [SerializeField] private float maxRotationAngle = 60f;
    [SerializeField] int drillLevel = 1;
    private float drillCDstarttime;

    [Header("Dash Settings")]
    [SerializeField] private int dashPower = 5;
    [SerializeField] private float dashCooldown = 1.0f;
    [SerializeField] private float dashDistance = 10.0f;
    [SerializeField] private float dashDuration = 0.3f;
    private float lastDashTime = -100f;
    private float dashEndTime = -100f;
    private Vector3 dashDirection;
    private bool wasDashing = false;

    [Header("ライト")]
    [SerializeField] Transform targetLight;

    [Header("バッテリー")]
    [SerializeField] float maxBattery = 1000f;
    [SerializeField] public float currentBattery = 1000f;
    [SerializeField] float drillConsumption = 1f;
    [SerializeField] float SonarConsuption = 200f;

    public int DrillLevel => drillLevel;
    public void UpgradeDrill() => drillLevel++;

    public static PlayerController Instance { get; private set; }

    /// <summary>
    /// 操作対象のプレイヤーの GameObject を返す。
    /// </summary>
    /// <remarks>
    /// メインシーンにはショップ用の展示モデル（shopPlayer）にも Player タグが付いているため、
    /// FindWithTag("Player") ではどちらが返るか保証されない。Instance を優先して使う。
    /// </remarks>
    public static GameObject FindPlayerObject()
    {
        if (Instance != null) return Instance.gameObject;

        PlayerController found = FindFirstObjectByType<PlayerController>();
        return found != null ? found.gameObject : null;
    }

    public float MaxBattery => maxBattery;

    public bool IsDrilling => IsControlEnabled && drillFlag;

    /// <summary>プレイヤーの操作が解禁されており、かつ行動可能な状態か。ムービー中や被弾・ポーズ中はfalse。</summary>
    public bool IsControlEnabled => CanMove && currentState == PlayerState.Normal && (poseManager == null || !poseManager.IsInputBlocked) && Time.timeScale > 0f && !TimelineManager.IsPlaying;
    public bool HasBattery => currentBattery > 0f;

    /// <summary>
    /// バッテリーを満タンに戻す。換金所・強化画面から戻ったときに呼ぶ。
    /// </summary>
    public void RefillBattery()
    {
        currentBattery = maxBattery;
    }
    public bool IsDashing => Time.time < dashEndTime;

    // 人の操作を記録して自動プレイのお手本にするため（HumanRouteRecorder）に、入力の状態を読み取り専用で公開する
    /// <summary>いまのスティック（移動）入力。</summary>
    public Vector2 MoveInput => moveInput;
    /// <summary>ドリルのボタンを押しているか。</summary>
    public bool IsDrillHeld => drillFlag;
    /// <summary>ジャンプ（ジェットパック）のボタンを押しているか。</summary>
    public bool IsJumpHeld => isJumpPressed;
    /// <summary>このシーンでソナーを使った回数。</summary>
    public int SonarUseCount { get; private set; }

    private Vector2 moveInput;
    private Vector3 moveDirection;
    private bool isJumpPressed;

    private PoseManager poseManager;
    private DrillTip drillTip;
    private bool isRumbling = false;

    void Awake()
    {
        Instance = this;
        Application.targetFrameRate = 60;
    }

    private void OnDestroy()
    {
        if (Instance == this)
        {
            Instance = null;
        }
    }

    private void OnDisable()
    {
        drillFlag = false;
        if (isRumbling && HapticsManager.Instance != null)
        {
            HapticsManager.Instance.Stop();
            isRumbling = false;
        }
        if (SoundManager.Instance != null)
        {
            SoundManager.Instance.StopLoopSE();
        }
    }

    private void UpdateRumbleState()
    {
        if (HapticsManager.Instance == null) return;

        bool contacting = drillTip != null && drillTip.IsContactingDiggableSurface;
        bool shouldRumble = IsControlEnabled && drillFlag && contacting;

        if (shouldRumble)
        {
            if (!isRumbling)
            {
                HapticsManager.Instance.PlayContinuous(0.2f, 0.4f);
                isRumbling = true;
            }
        }
        else
        {
            if (isRumbling)
            {
                HapticsManager.Instance.Stop();
                isRumbling = false;
            }
        }
    }

    /// <summary>
    /// 導入演出が終わらず操作が解禁されないまま進行不能になるのを防ぐための保険。
    /// 一定時間が過ぎても操作できない場合は強制的に解禁する。
    /// </summary>
    private IEnumerator ControlEnableWatchdog()
    {
        if (controlEnableTimeout <= 0f) yield break;

        float elapsed = 0f;
        while (!CanMove && elapsed < controlEnableTimeout)
        {
            // ロード中はtimeScaleが0になるため、実時間で計測する
            elapsed += Time.unscaledDeltaTime;
            yield return null;
        }

        if (!CanMove)
        {
            Debug.LogWarning($"[PlayerController] {controlEnableTimeout}秒経っても操作が解禁されなかったため、強制的に解禁しました。導入演出の設定を確認してください。");
            EnablePlayerControl();
        }
    }

    void Start()
    {
        currentState = PlayerState.Normal;
        StartCoroutine(ControlEnableWatchdog());

        // メインシーンに入るたびにバッテリーを満タンにする。
        // これまではシーン再読込でSerializeFieldの初期値に戻るという副作用に頼っていたため、
        // 読み込み方や初期値の変更で簡単に壊れる状態だった。
        currentBattery = maxBattery;

        if (characterRenderers == null || characterRenderers.Length == 0)
        {
            characterRenderers = GetComponentsInChildren<Renderer>()
                .Where(r => !(r is ParticleSystemRenderer) && r.enabled)
                .ToArray();
        }

        bool isLoading = SceneLoader.Instance != null && SceneLoader.Instance.IsLoading;
        if (!isLoading)
        {
            Time.timeScale = 1f;
        }

        Speed = normalSpeed;
        rb = GetComponent<Rigidbody>();
        rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
        animator = GetComponent<Animator>();
        drillCDstarttime = Time.time;
        poseManager = GetComponent<PoseManager>();

        drillTip = GetComponentInChildren<DrillTip>();
    }

    void FixedUpdate()
    {
        if (!IsControlEnabled) return;

        if (Time.time < dashEndTime)
        {
            wasDashing = true;
            rb.linearVelocity = dashDirection * dashDistance;
        }
        else
        {
            if (wasDashing)
            {
                wasDashing = false;
                rb.linearVelocity = Vector3.zero;
            }

            Vector3 targetVelocity = moveDirection * Speed;
            rb.linearVelocity = new Vector3(targetVelocity.x, rb.linearVelocity.y, targetVelocity.z);

            TryStartJump();
            ApplyCustomGravity();
        }
    }

    /// <summary>ジャンプの初速。押し続けたとき jumpRiseTime 秒で jumpHeight に届く速さ。</summary>
    private float JumpVelocity => 2f * jumpHeight / Mathf.Max(0.05f, jumpRiseTime);

    /// <summary>押し続けて上昇している間にかける重力の大きさ。</summary>
    private float RiseGravity => 2f * jumpHeight / Mathf.Pow(Mathf.Max(0.05f, jumpRiseTime), 2f);

    /// <summary>
    /// 重力を場面ごとに強める。
    /// </summary>
    /// <remarks>
    /// 以前は押し続けている間は通常の重力（9.81）だけで、上昇に1秒、落下もゆっくりで、
    /// テンポよく掘っている途中のジャンプがふんわり間延びしていた。
    /// 上昇中は jumpRiseTime で頂点に着く強い重力、離したら小ジャンプ用、落下中は押していても速く落とす。
    /// </remarks>
    private void ApplyCustomGravity()
    {
        float vy = rb.linearVelocity.y;
        float baseGravity = Mathf.Abs(Physics.gravity.y);
        if (baseGravity < 0.001f) return;

        float multiplier;
        if (vy > 0f)
        {
            multiplier = isJumpPressed ? RiseGravity / baseGravity : lowJumpMultiplier;
        }
        else if (vy < 0f)
        {
            multiplier = fallMultiplier;
        }
        else
        {
            return;
        }

        rb.linearVelocity += Vector3.up * Physics.gravity.y * (multiplier - 1f) * Time.fixedDeltaTime;
    }

    private const float JumpGroundIgnoreTime = 0.15f;
    private float lastGroundedTime = -999f;
    private float lastJumpPressedTime = -999f;
    private float lastJumpTime = -999f;

    /// <summary>
    /// 先行入力（着地直前の押下）とコヨーテタイム（足場を離れた直後）を許して、ジャンプを始める。
    /// </summary>
    /// <remarks>
    /// 初速は力を加えるのではなく速度を直接設定する。落下中の速度が残っていても、
    /// 毎回同じ高さ・同じ速さで跳べるようにするため。
    /// </remarks>
    private void TryStartJump()
    {
        float now = Time.time;
        if (now - lastJumpPressedTime > jumpBufferTime) return;
        if (now - lastGroundedTime > coyoteTime) return;
        if (now - lastJumpTime < JumpGroundIgnoreTime) return;

        Vector3 v = rb.linearVelocity;
        rb.linearVelocity = new Vector3(v.x, JumpVelocity, v.z);

        lastJumpTime = now;
        lastJumpPressedTime = -999f;
        lastGroundedTime = -999f;
        isGround = false;
    }

    void Update()
    {
        if (!IsControlEnabled)
        {
            drillFlag = false;
            isJumpPressed = false;
            moveInput = Vector2.zero;
            if (animator != null)
            {
                animator.SetBool("drillFlag", false);
                animator.SetFloat("Move_X", 0f);
            }
            UpdateRumbleState();
            return;
        }
        CheckGround();

        float zMove = moveInput.x;
        moveDirection = new Vector3(0, 0, zMove).normalized;

        if (moveInput.x > 0)
        {
            if (transform.rotation.eulerAngles.y != 0)
            {
                transform.rotation = Quaternion.Euler(0, 0, 0);
                FlipLightX();
            }
        }
        else if (moveInput.x < 0)
        {
            if (transform.rotation.eulerAngles.y != 180)
            {
                transform.rotation = Quaternion.Euler(0, 180, 0);
                FlipLightX();
            }
        }

        if (drillFlag)
        {
            float angle = Mathf.Atan2(moveInput.y, Mathf.Abs(moveInput.x)) * Mathf.Rad2Deg;
            miningZoneRoot.localRotation = Quaternion.Euler(angle, 0, 0);
        }
        else
        {
            miningZoneRoot.localRotation = Quaternion.Euler(0, 0, 0);
        }

        UpdateAnimation();
        HandleDrillRotation();
        UpdateRumbleState();
    }

    private void HandleDrillRotation()
    {
        if (drillPivot == null) return;

        if (drillFlag)
        {
            float targetAngle = moveInput.y * maxRotationAngle;
            drillPivot.localRotation = Quaternion.Euler(-targetAngle, 0, 0);
        }
        else
        {
            drillPivot.localRotation = Quaternion.Slerp(drillPivot.localRotation, Quaternion.identity, Time.deltaTime * 10f);
        }
    }

    private void FlipLightX()
    {
        if (targetLight != null)
        {
            Vector3 pos = targetLight.localPosition;
            pos.x *= -1;
            targetLight.localPosition = pos;
        }
    }

    private void CheckGround()
    {
        Vector3 boxCenter = transform.position + groundBoxOffset;
        isGround = Physics.CheckBox(boxCenter, groundBoxExtents, Quaternion.identity, landLayer);

        // 跳んだ直後は、まだ足元の判定箱が地面に触れていても接地扱いにしない（二段ジャンプ防止）
        if (Time.time - lastJumpTime < JumpGroundIgnoreTime)
        {
            isGround = false;
        }
        if (isGround) lastGroundedTime = Time.time;
    }

    private void PerformDash()
    {
        if (!CanMove) return;
        dashEndTime = Time.time + dashDuration;

        dashDirection = moveInput.magnitude > 0.1f ?
            new Vector3(0, moveInput.y, moveInput.x).normalized : transform.forward;

        rb.linearVelocity = dashDirection * dashDistance;

        Ray ray = new Ray(transform.position + new Vector3(0, 2, 0), dashDirection);
        RaycastHit hit;

        if (Physics.Raycast(ray, out hit, DrillDistance))
        {
            if (hit.collider.CompareTag("Block_dirt"))
            {
                Block_dirt targetBlock = hit.collider.GetComponent<Block_dirt>();
                if (targetBlock != null)
                {
                    targetBlock.TakeDamage(dashPower);
                }
            }
        }
    }

    private void UpdateAnimation()
    {
        animator.SetFloat("Move_X", Mathf.Abs(moveInput.x));
        if (drillFlag)
        {
            animator.SetFloat("Drill_Z", moveInput.x);
            animator.SetFloat("Drill_Y", moveInput.y);
        }
        animator.SetBool("isGround", isGround);
        animator.SetBool("drillFlag", drillFlag);
    }

    public void OnMove(InputAction.CallbackContext context)
    {
        if (!IsControlEnabled)
        {
            if (context.ReadValue<Vector2>() != Vector2.zero) LogInputBlocked("Move");
            moveInput = Vector2.zero;
            return;
        }
        moveInput = context.ReadValue<Vector2>();

        if (!hasLoggedFirstMove && moveInput != Vector2.zero)
        {
            hasLoggedFirstMove = true;
            GameLogger.Event("FirstMoveInput", $"device={context.control?.device?.displayName}");
        }
    }

    private bool hasLoggedFirstMove;

    /// <summary>
    /// プレイヤーの PlayerInput が、キーボードかコントローラーにつながっているようにする。
    /// </summary>
    /// <remarks>
    /// 入力設定にはタッチ画面（Touch）の操作方法もあり、タッチ画面やタッチ対応のパッドが
    /// 認識されている PC では、起動時に Touch が選ばれて、キーボードの入力が一切届かなくなる。
    /// このゲームはタッチ操作に対応していないので、Touch などになっていたら、
    /// コントローラーがあればコントローラー、なければキーボード＆マウスに切り替える。
    /// 切り替えたあとも、別の機器を触れば PlayerInput の自動切り替えが働く。
    /// </remarks>
    private void EnsureUsableControlScheme()
    {
        PlayerInput playerInput = GetComponent<PlayerInput>();
        if (playerInput == null || !playerInput.isActiveAndEnabled) return;

        string scheme = playerInput.currentControlScheme;
        if (scheme == "Keyboard&Mouse" || scheme == "Gamepad") return;

        if (Gamepad.current != null)
        {
            playerInput.SwitchCurrentControlScheme("Gamepad", Gamepad.current);
        }
        else if (Keyboard.current != null)
        {
            if (Mouse.current != null) playerInput.SwitchCurrentControlScheme("Keyboard&Mouse", Keyboard.current, Mouse.current);
            else playerInput.SwitchCurrentControlScheme("Keyboard&Mouse", Keyboard.current);
        }

        GameLogger.Event("ControlSchemeFixed", $"from={scheme} to={playerInput.currentControlScheme}");
    }

    /// <summary>
    /// どの PlayerInput にどの機器がつながっているかを記録する。
    /// シーンに PlayerInput が複数あると機器の取り合いになり、プレイヤー側に入力が届かないことがあるため。
    /// </summary>
    private static void LogInputPairing()
    {
        foreach (PlayerInput pi in FindObjectsByType<PlayerInput>(FindObjectsInactive.Include))
        {
            string devices = string.Join(",", System.Linq.Enumerable.Select(pi.devices, d => d.displayName));
            GameLogger.Event("InputPairing",
                $"obj={pi.gameObject.name} active={pi.isActiveAndEnabled} inputActive={pi.inputIsActive} map={pi.currentActionMap?.name} scheme={pi.currentControlScheme} devices=[{devices}]");
        }

        string all = string.Join(",", System.Linq.Enumerable.Select(InputSystem.devices, d => $"{d.displayName}({(d.enabled ? "on" : "off")})"));
        GameLogger.Event("InputDevices", all);
    }

    private float nextInputBlockedLogTime;

    /// <summary>
    /// 操作しようとしたのに受け付けなかったとき、どの条件で止まっているかを記録する（1秒に1回まで）。
    /// 「入力が効かない」原因を、遊んだあとのログから特定するため。
    /// </summary>
    private void LogInputBlocked(string action)
    {
        if (Time.unscaledTime < nextInputBlockedLogTime) return;
        nextInputBlockedLogTime = Time.unscaledTime + 1f;

        string pose = poseManager != null ? poseManager.DescribeInputBlock() : "poseManager=null";
        GameLogger.Event("InputBlocked",
            $"action={action} canMove={CanMove} state={currentState} timeScale={Time.timeScale:F2} timelinePlaying={TimelineManager.IsPlaying} {pose}");
    }

    public void OnDrill(InputAction.CallbackContext context)
    {
        if (context.performed)
        {
            if (!IsControlEnabled)
            {
                LogInputBlocked("Drill");
                drillFlag = false;
                return;
            }

            drillFlag = true;

            if (Time.time >= lastDashTime + dashCooldown)
            {
                lastDashTime = Time.time;
                PerformDash();
            }
        }
        else if (context.canceled)
        {
            drillFlag = false;
        }
    }

    public void OnJump(InputAction.CallbackContext context)
    {
        if (context.performed)
        {
            if (!IsControlEnabled)
            {
                isJumpPressed = false;
                return;
            }

            isJumpPressed = true;

            // 実際に跳ぶのは FixedUpdate の TryStartJump。
            // ジェットパック削除前は、空中で押すと落下速度を 0 にしていたため、
            // 着地直前に押すと空中で一瞬止まって「詰まる」原因になっていた。
            lastJumpPressedTime = Time.time;
        }
        else if (context.canceled)
        {
            isJumpPressed = false;
        }
    }

    public void SetDrillLevel(int newLevel)
    {
        drillLevel = newLevel;
    }

    public void OnSonar(InputAction.CallbackContext context)
    {
        if (!IsControlEnabled) return;

        if (context.performed)
        {
            int sonarLevel = UpgradeManager.GetLevel(UpgradeManager.SONAR);
            if (sonarLevel >= 3)
            {
                SonarConsuption = 100;
            }
            else
            {
                SonarConsuption = 200;
            }
            if (currentBattery >= SonarConsuption)
            {
                Instantiate(sonar, transform.position, Quaternion.identity);
                currentBattery -= SonarConsuption;
                SonarUseCount++;
                GameLogger.Event("Sonar", $"battery={currentBattery:F0}");
            }
        }
    }

    private void OnDrawGizmos()
    {
        Gizmos.color = isGround ? new Color(0, 1, 0, 0.3f) : new Color(1, 0, 0, 0.3f);
        Vector3 boxCenter = transform.position + groundBoxOffset;
        Vector3 size = groundBoxExtents * 2f;

        Gizmos.DrawCube(boxCenter, size);

        Gizmos.color = isGround ? Color.green : Color.red;
        Gizmos.DrawWireCube(boxCenter, size);
    }

    public void EnablePlayerControl()
    {
        CanMove = true;
        GameLogger.Event("ControlEnabled");
        EnsureUsableControlScheme();
        LogInputPairing();
        if (TextManager.Instance != null)
        {
            TextManager.Instance.ShowText("お宝を掘り当てて下へ進もう！");
        }
    }

    public void DisablePlayerControl()
    {
        CanMove = false;
        drillFlag = false;
        isJumpPressed = false;
        moveInput = Vector2.zero;
        if (animator != null)
        {
            animator.SetBool("drillFlag", false);
            animator.SetFloat("Move_X", 0f);
        }
        if (isRumbling && HapticsManager.Instance != null)
        {
            HapticsManager.Instance.Stop();
            isRumbling = false;
        }
        if (SoundManager.Instance != null)
        {
            SoundManager.Instance.StopLoopSE();
        }
    }

    /// <summary>
    /// プレイヤーの向きを右向き（Y軸0度）にする。
    /// ダンスアニメーションなどの右向き前提演出で使用。
    /// </summary>
    public void FaceRight()
    {
        if (Mathf.Abs(Mathf.DeltaAngle(transform.rotation.eulerAngles.y, 0f)) > 1f)
        {
            transform.rotation = Quaternion.Euler(0, 0, 0);
            FlipLightX();
        }

        if (miningZoneRoot != null)
        {
            miningZoneRoot.localRotation = Quaternion.Euler(0, 0, 0);
        }
        if (drillPivot != null)
        {
            drillPivot.localRotation = Quaternion.identity;
        }
    }

    private void OnTriggerEnter(Collider other)
    {
        ICollectible collectible = other.GetComponent<ICollectible>();
        if (collectible != null)
        {
            collectible.Collect();
        }
    }

    private void OnTriggerStay(Collider other)
    {
        ICollectible collectible = other.GetComponent<ICollectible>();
        if (collectible != null)
        {
            collectible.Collect();
        }
    }

    // アニメーションイベント用
    public void DamageAnim()
    {
    }

    public void TakeDamageWithMoney(Sprite dropIcon = null)
    {
        if (currentState == PlayerState.Normal)
        {
            GameLogger.Event("Damage", $"battery={currentBattery:F0}");
            StartCoroutine(DamageRoutine(dropIcon));
        }
    }

    private System.Collections.IEnumerator DamageRoutine(Sprite dropIcon)
    {
        currentState = PlayerState.TakingDamage;

        // 被弾時にすべての入力状態をリセットし、直立（待機）状態に戻す
        drillFlag = false;
        isJumpPressed = false;
        moveInput = Vector2.zero;
        if (isRumbling && HapticsManager.Instance != null)
        {
            HapticsManager.Instance.Stop();
            isRumbling = false;
        }
        if (SoundManager.Instance != null)
        {
            SoundManager.Instance.StopLoopSE();
        }
        UpdateAnimation();

        animator.SetTrigger("Damage");

        // 速度をゼロにして慣性で滑るのを防ぐ
        rb.linearVelocity = Vector3.zero;

        if (dropIcon != null)
        {
            int dropCount = 3; // 演出用に適当な数を散らす
            for (int i = 0; i < dropCount; i++)
            {
                DropVisualItem(dropIcon);
            }
        }

        float duration = 1.0f;
        float elapsed = 0f;

        while (elapsed < duration)
        {
            SetRenderersEnabled(false);
            yield return new WaitForSeconds(blinkInterval);
            elapsed += blinkInterval;

            SetRenderersEnabled(true);
            yield return new WaitForSeconds(blinkInterval);
            elapsed += blinkInterval;
        }

        SetRenderersEnabled(true); // 確実に表示状態に戻す

        // 被弾中にクリア・タイムアップになった場合は、その状態と演出を上書きしない
        if (currentState != PlayerState.TakingDamage) yield break;

        animator.Play("Walk Tree"); // 入力はリセットされているので、Walk Tree内の「待機アニメーション」が再生されます
        currentState = PlayerState.Normal;
    }

    private void SetRenderersEnabled(bool enabled)
    {
        if (characterRenderers == null) return;
        foreach (var r in characterRenderers)
        {
            if (r != null) r.enabled = enabled;
        }
    }

    private void DropVisualItem(Sprite icon)
    {
        if (icon == null) return;

        // 物理計算用の親オブジェクト（コライダーなしで床をすり抜けさせる＝引っかからない）
        GameObject physicsObj = new GameObject("DroppedItemPhysics");
        Vector3 spawnPos = dropPoint != null ? dropPoint.position : transform.position + Vector3.up;
        physicsObj.transform.position = spawnPos;

        Rigidbody rb = physicsObj.AddComponent<Rigidbody>();
        // X座標の固定と、Y,Z回転の固定（X軸周りのみ回転＝画面上でクルクル回る）
        rb.constraints = RigidbodyConstraints.FreezePositionX | RigidbodyConstraints.FreezeRotationY | RigidbodyConstraints.FreezeRotationZ;

        Vector3 randomDirection = new Vector3(0f, 1.0f, Random.Range(-1.0f, 1.0f)).normalized;
        rb.AddForce(randomDirection * dropForce, ForceMode.Impulse);
        rb.AddTorque(new Vector3(Random.Range(-15f, 15f), 0f, 0f), ForceMode.Impulse);

        GameObject visualObj = new GameObject("Visual");
        visualObj.transform.SetParent(physicsObj.transform);
        visualObj.transform.localPosition = Vector3.zero;

        SpriteRenderer sr = visualObj.AddComponent<SpriteRenderer>();
        sr.sprite = icon;

        // カメラの方を向かせる（1回だけ設定し、あとは親の回転に任せる）
        Camera mainCam = Camera.main;
        if (mainCam != null)
        {
            // カメラのforwardと同じ方向を向かせる（SpriteRendererは-Zが表面なので、これでカメラと正対する）
            visualObj.transform.rotation = Quaternion.LookRotation(mainCam.transform.forward, mainCam.transform.up);
        }

        // 2秒後に自動的に消滅（フェイク演出なので拾えない）
        Destroy(physicsObj, 2.0f);
    }
}