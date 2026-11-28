using UnityEngine;
using TMPro;

public class TimerManager : MonoBehaviour
{
    public static TimerManager Instance { get; private set; }

    [SerializeField] private TextMeshProUGUI timerText;

    [SerializeField]private float totalTime = 120f;
    public float TotalTime => totalTime;
    private bool isTimerEnded = false;
    private bool isTimerRunning = false;

    /// <summary>Inspectorで設定された初期値。リセット時の基準になる。</summary>
    private float initialTime;

    private void Awake()
    {
        if (Instance == null)
        {
            Instance = this;
            // 実機プレイ用モードは、説明で手が止まっても時間切れにならないよう長めにする
            if (DemoMode.IsActive) totalTime = DemoMode.TimeLimit;
            initialTime = totalTime;
        }
        else
        {
            Destroy(gameObject);
        }
    }

    /// <summary>
    /// 制限時間を初期値まで戻す。扉に入って換金所へ移動したときに呼ぶ。
    /// </summary>
    public void ResetTimer()
    {
        totalTime = initialTime;
        isTimerEnded = false;

        nextHeartbeatTime = 0f;

        if (timerText != null)
        {
            timerText.transform.localScale = Vector3.one;
            // 実機プレイで時間を止めている間は、止まっていると分かる色のままにする
            timerText.color = IsPaused ? pausedTimerColor : Color.white;
        }

        DisplayTime(totalTime);
    }

    [Header("演出用コンポーネント")]
    [SerializeField] private Animator canvasAnimator;
    [SerializeField] private Animator PlayerAnimator;

    [Header("タイマー強調設定")]
    [SerializeField] private float animationSpeed = 5f;
    [SerializeField] private float maxScale = 1.3f;
    [Tooltip("残り時間がこの秒数を切ったら警告状態に入る")]
    [SerializeField] private float warningThreshold = 30f;

    [Header("残り時間の警告（鼓動）")]
    [Tooltip("鼓動1回あたりの振動の強さ。0にすると振動なし")]
    [Range(0f, 1f)]
    [SerializeField] private float heartbeatRumble = 0.35f;
    [SerializeField] private float heartbeatDuration = 0.1f;
    [Tooltip("警告に入った直後の鼓動の間隔（秒）")]
    [SerializeField] private float heartbeatIntervalStart = 1.0f;
    [Tooltip("残り0秒に近づいた時の鼓動の間隔（秒）")]
    [SerializeField] private float heartbeatIntervalEnd = 0.35f;
    [Tooltip("鼓動のSE（空なら鳴らさない）")]
    [SerializeField] private string heartbeatSeName = "HeartBeat";

    private float nextHeartbeatTime;

    private static bool firstLoad = true;

    private void Start()
    {
        if (firstLoad)
        {
            firstLoad = false;
        }
        else
        {
            StartTimer();
        }
    }

    public void StartTimer()
    {
        isTimerEnded = false;
        isTimerRunning = true;

        timerText.transform.localScale = Vector3.one;
        timerText.color = Color.white;
    }

    public void StopTimer()
    {
        isTimerRunning = false;
    }

    /// <summary>実機プレイ用モードで、残り時間の減りを止めているか。</summary>
    public bool IsPaused { get; private set; }

    [Header("実機プレイ用：時間を止める")]
    [Tooltip("止めている間の残り時間の文字色")]
    [SerializeField] private Color pausedTimerColor = new Color(0.45f, 0.85f, 1f, 1f);

    /// <summary>
    /// 残り時間の減りを止める・動かす。説明している間だけ時間を止めるための、実機プレイ用の機能。
    /// </summary>
    /// <remarks>
    /// StopTimer はゲームの流れ（クリアや時間切れ）で使うので、それとは別に持つ。
    /// 扉に入って時間が戻っても、止めた状態はそのまま続く。
    /// </remarks>
    public void SetPaused(bool paused)
    {
        IsPaused = paused;
        if (timerText != null)
        {
            timerText.transform.localScale = Vector3.one;
            timerText.color = paused ? pausedTimerColor : Color.white;
        }
        GameLogger.Event("TimerPaused", $"paused={paused} timeLeft={totalTime:F1}");
    }

    /// <summary>実機プレイ用モードのときだけ、数字キーの 1 で時間を止める・動かす。</summary>
    private void HandleDemoPauseKey()
    {
        if (!DemoMode.IsActive || isTimerEnded) return;

        UnityEngine.InputSystem.Keyboard kb = UnityEngine.InputSystem.Keyboard.current;
        if (kb == null) return;

        if (kb.digit1Key.wasPressedThisFrame || kb.numpad1Key.wasPressedThisFrame)
        {
            SetPaused(!IsPaused);
        }
    }

    private void Update()
    {
        HandleDemoPauseKey();

        if (isTimerRunning && !IsPaused)
        {
            totalTime -= Time.deltaTime;

            if (totalTime <= 0)
            {
                totalTime = 0;
                isTimerRunning = false;

                if (!isTimerEnded)
                {
                    isTimerEnded = true;
                    EndTimer();
                }
            }

            DisplayTime(totalTime);

            if (totalTime > 0 && totalTime <= warningThreshold)
            {
                AnimateTimerText();
                UpdateHeartbeat();
            }
            else
            {
                timerText.transform.localScale = Vector3.one;
                timerText.color = Color.white;
            }
        }
    }

    /// <summary>
    /// 残り時間が少ない間、一定間隔で鼓動のような振動とSEを出す。
    /// 残り時間が減るほど間隔が短くなり、焦りが増していく。
    /// </summary>
    private void UpdateHeartbeat()
    {
        if (PlayerController.Instance != null && !PlayerController.Instance.IsControlEnabled) return;
        if (Time.time < nextHeartbeatTime) return;

        // 残り時間の割合（警告開始時が1、時間切れ間際が0）
        float remainingRatio = Mathf.Clamp01(totalTime / Mathf.Max(0.01f, warningThreshold));
        float interval = Mathf.Lerp(heartbeatIntervalEnd, heartbeatIntervalStart, remainingRatio);

        nextHeartbeatTime = Time.time + interval;

        if (heartbeatRumble > 0f && HapticsManager.Instance != null)
        {
            HapticsManager.Instance.PlayPulse(heartbeatRumble, heartbeatRumble * 0.5f, heartbeatDuration);
        }

        if (!string.IsNullOrEmpty(heartbeatSeName))
        {
            SoundManager.Instance?.PlaySE(heartbeatSeName);
        }
    }

    private int lastDisplayedSeconds = -1;

    private void DisplayTime(float timeToDisplay)
    {
        int totalSecs = Mathf.FloorToInt(timeToDisplay);
        if (totalSecs == lastDisplayedSeconds) return; // 値が変わっていない場合はテキストの再生成・UI更新をスキップ

        lastDisplayedSeconds = totalSecs;
        int minutes = totalSecs / 60;
        int seconds = totalSecs % 60;

        timerText.text = string.Format("{0:00}:{1:00}", minutes, seconds);
    }

    private void AnimateTimerText()
    {
        float wave = (Mathf.Sin(Time.time * animationSpeed) + 1f) / 2f;

        float currentScale = Mathf.Lerp(1f, maxScale, wave);

        timerText.transform.localScale =
            new Vector3(currentScale, currentScale, 1f);

        timerText.color = Color.Lerp(Color.white, Color.red, wave);
    }

    [Header("タイムアップ後の演出待機時間")]
    [SerializeField] private float timeUpToTitleDelay = 2.0f;

    private void EndTimer()
    {
        GameLogger.Event("TimeUp");

        if (canvasAnimator != null)
            canvasAnimator.SetBool("isTimeUp", true);

        if (PlayerAnimator != null)
            PlayerAnimator.SetBool("isTimeUp", true);

        PlayerController player = FindObjectOfType<PlayerController>();
        if (player != null)
        {
            player.DisablePlayerControl();
            player.currentState = PlayerController.PlayerState.GameOver;
            Rigidbody rb = player.GetComponent<Rigidbody>();
            if (rb != null) rb.linearVelocity = Vector3.zero;
        }

        if (HapticsManager.Instance != null)
        {
            HapticsManager.Instance.Stop();
        }
        if (SoundManager.Instance != null)
        {
            SoundManager.Instance.StopLoopSE();
        }

        float zoomDuration = 0f;
        if (CameraController.Instance != null)
        {
            zoomDuration = CameraController.Instance.StartGameOverZoom();
        }

        StartCoroutine(ReturnToTitleAfterTimeUp(zoomDuration));
    }

    private System.Collections.IEnumerator ReturnToTitleAfterTimeUp(float zoomDuration)
    {
        if (SoundManager.Instance != null) SoundManager.Instance.PlaySE("つるはしで掘る1");

        float waitSeconds = Mathf.Max(timeUpToTitleDelay, zoomDuration);
        yield return new WaitForSecondsRealtime(waitSeconds);

        Time.timeScale = 1f;
        UnityEngine.SceneManagement.SceneManager.LoadScene("FinalResult");
    }

    public void AddTime(float seconds)
    {
        if (isTimerEnded) return;

        // 残り時間を増減するだけで、タイマーの開始・再開はしない。
        // ここで動かすと、ゴール後に止めたタイマーが爆発や酸素ボンベで再び動き出してしまう。
        totalTime += seconds;
        GameLogger.Event("TimeAdded", $"{seconds:+0.0;-0.0}s -> {totalTime:F1}");
    }

    public static void ResetFirstLoad()
    {
        firstLoad = true;
    }
}
