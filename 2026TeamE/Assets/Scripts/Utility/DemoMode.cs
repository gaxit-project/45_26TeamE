using System;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

/// <summary>
/// 発表後の実機プレイ用モード。
/// </summary>
/// <remarks>
/// 発表者が約4分で「掘る → 探す → 強化 → 深い層 → ジュエル」まで見せられるよう、
/// ・シードを固定して毎回同じ地形にする（事前にルートを練習できる）
/// ・各層の高さを縮めて、短い時間で最下層まで届くようにする
/// ・制限時間を長めにする（説明で手が止まっても時間切れにならない）
/// ・最初からドリル1回分のお金を持たせる（最初の扉ですぐ強化を見せられる）
/// を行う。普段のゲームには影響しない。
///
/// 入り方：タイトル画面で F6 を押して始める（もう一度押すと解除）。
/// ビルド版は起動オプション -demo でも入れる。
/// 下の値を変えれば、地形や時間を調整できる。
/// </remarks>
public static class DemoMode
{
    /// <summary>固定する地形のシード。練習したルートと同じ地形にするため、本番まで変えないこと。</summary>
    public const int Seed = 2026;

    /// <summary>各層の高さの倍率（0.5 で半分）。宝箱と爆弾の数も同じ倍率で減らす。</summary>
    public const float StageHeightScale = 0.5f;

    /// <summary>制限時間（秒）。扉に入って時間が戻るときも、この値まで戻る。</summary>
    public const float TimeLimit = 120f;

    /// <summary>最初に持たせるお金。ドリル強化1回分。</summary>
    public const int StartMoney = 50000;

    private const Key ToggleKey = Key.F6;
    private const string TitleScene = "01_Title";
    private const string MainScene = "02_Main";

    public static bool IsActive { get; private set; }

    /// <summary>このプレイで、最初のお金をもう渡したか。タイトルに戻るたびに戻す。</summary>
    private static bool startMoneyGiven;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Initialize()
    {
        IsActive = Array.Exists(Environment.GetCommandLineArgs(),
            a => string.Equals(a, "-demo", StringComparison.OrdinalIgnoreCase));
        startMoneyGiven = false;

        var go = new GameObject("[DemoMode]");
        go.hideFlags = HideFlags.HideInHierarchy;
        UnityEngine.Object.DontDestroyOnLoad(go);
        go.AddComponent<DemoModeRunner>();

        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (scene.name == TitleScene)
        {
            startMoneyGiven = false;
        }
    }

    public static void Toggle()
    {
        IsActive = !IsActive;
        GameLogger.Event("DemoMode", $"active={IsActive}");
    }

    /// <summary>メインシーンで、まだなら最初のお金を渡す。MoneyManager が出来るのを待ってから呼ぶ。</summary>
    internal static void TryGiveStartMoney()
    {
        if (!IsActive || startMoneyGiven) return;
        if (SceneManager.GetActiveScene().name != MainScene) return;
        if (MoneyManager.Instance == null) return;

        startMoneyGiven = true;
        MoneyManager.Instance.MoneyOnHandIncrease(StartMoney);
    }

    internal static bool IsTitleScene => SceneManager.GetActiveScene().name == TitleScene;
    internal static Key Key => ToggleKey;
}

/// <summary>DemoMode のキー入力と表示を受け持つ。起動時に自動で作られる。</summary>
public sealed class DemoModeRunner : MonoBehaviour
{
    private GUIStyle style;

    private void Update()
    {
        if (DemoMode.IsTitleScene)
        {
            Keyboard kb = Keyboard.current;
            if (kb != null && kb[DemoMode.Key].wasPressedThisFrame)
            {
                DemoMode.Toggle();
            }
        }

        DemoMode.TryGiveStartMoney();
    }

    /// <summary>入っているかをタイトル画面でだけ表示する（実機プレイ中の画面には出さない）。</summary>
    private void OnGUI()
    {
        if (!DemoMode.IsActive || !DemoMode.IsTitleScene) return;

        float s = Screen.height / 1080f;
        if (style == null || style.fontSize != Mathf.RoundToInt(28 * s))
        {
            style = new GUIStyle(GUI.skin.label)
            {
                fontSize = Mathf.RoundToInt(28 * s),
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.LowerRight,
            };
            style.normal.textColor = new Color(1f, 0.85f, 0.3f, 1f);
        }

        var rect = new Rect(0, 0, Screen.width - 24 * s, Screen.height - 20 * s);
        GUI.Label(rect, "実機プレイ用モード（F6 で解除）", style);
    }
}
