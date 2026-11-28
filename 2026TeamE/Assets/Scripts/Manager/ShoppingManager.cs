using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using TMPro;
using System.Collections.Generic;
using UnityEngine.Video;
using UnityEngine.InputSystem;

public class ShoppingManager : MonoBehaviour
{
    public static ShoppingManager Instance { get; private set; }

    [System.Serializable]
    public class ShopItem
    {
        public string itemName;
        public Button buyButton;
        public TextMeshProUGUI priceText;
        public int basePrice = 100;
        public int maxLevel = 10;

        [TextArea(2, 4)]
        public List<string> levelDescriptions;

        [Header("個別説明テキスト")]
        public TextMeshProUGUI itemDescriptionText;

        [Header("レベル表示用の星UI")]
        public GameObject[] starImages;

        [Header("説明動画")]
        public VideoClip descriptionVideo;

        [Header("説明画像")]
        public Sprite descriptionSprite;

        [Header("表示先Image")]
        public Image descriptionImage;

        [Header("現在のレベル表示")]
        public TextMeshProUGUI currentLevelText;

        [HideInInspector] public int currentLevel = 1;

        [Header("Drillの見た目設定（itemNameがDrillのときのみ使用）")]
        [Tooltip("Drillのレベルに応じて色とサイズを変更する対象オブジェクト")]
        public GameObject drillTarget;

        [Tooltip("Drillのレベルごとの色。要素0がLv.1、要素1がLv.2です")]
        public Color[] drillLevelColors;

        [Tooltip("ショップ内のキャラなど、同じ見た目変更を適用する追加のDrillオブジェクト（サイズは各オブジェクトの初期サイズ基準）")]
        public GameObject[] extraDrillTargets;

        [Tooltip("Drillの初期サイズ（drillTarget用）")]
        public Vector3 drillBaseScale = Vector3.one;

        [Tooltip("最大レベル時のサイズ倍率。Lv.1→最大レベルで1倍→この倍率まで均等に大きくなる。例：1.5なら最大で1.5倍")]
        [Min(1f)]
        public float drillMaxScaleMultiplier = 1.5f;

        [Tooltip("最大レベル時の発光の強さ（0で発光なし）。レベルに応じて0→この値まで強くなる")]
        [Min(0f)]
        public float drillMaxEmission = 0.6f;

        public int CurrentPrice
        {
            get
            {
                return Mathf.FloorToInt(basePrice * Mathf.Pow(1.5f, currentLevel - 1));
            }
        }
    }

    [Header("ショップ画面ルートパネル（開閉対象）")]
    [Tooltip("ショップUI全体の親オブジェクト。未設定の場合はこのコンポーネント自身のGameObjectが開閉対象になります。")]
    [SerializeField] private GameObject shopPanelRoot;

    [Header("閉じるボタン")]
    [SerializeField] private Button closeButton;

    [Header("初期フォーカスボタン（コントローラー用）")]
    [SerializeField] private GameObject firstSelectedButton;

    [Header("所持金表示（任意）")]
    [SerializeField] private TextMeshProUGUI totalMoneyText;

    [Header("カメラ切り替え設定")]
    [Tooltip("普段のゲームプレイ用カメラ（未設定の場合は Camera.main を自動検索）")]
    [SerializeField] private Camera mainCamera;

    [Tooltip("ショップ画面用のカメラ（開いた時にON、閉じた時にOFF）")]
    [SerializeField] private Camera shopCamera;

    [Header("ショップ開店時に非表示にするCanvas・UI設定")]
    [Tooltip("ショップを開いた際に非表示にし、閉じた際に再表示するCanvas（またはUIオブジェクト）")]
    [SerializeField] private List<GameObject> canvasesToHide = new List<GameObject>();

    [Header("時間停止中のアニメーション設定")]
    [Tooltip("ショップ表示中（時間停止中）でも動かしたいプレイヤーのAnimator。2つあるうち動かしたい方をアタッチしてください。")]
    [SerializeField] private Animator animatedPlayerAnimator;

    private AnimatorUpdateMode originalUpdateMode = AnimatorUpdateMode.Normal;
    private Animator activeAnimatedAnimator;

    [Header("ショップ設定")]
    [SerializeField] private List<ShopItem> shopItems = new List<ShopItem>();

    [Header("UI (全体共通の説明表示用。不要なら空でOK)")]
    [SerializeField] private TextMeshProUGUI descriptionText;

    [Header("動画表示")]
    [SerializeField] private VideoPlayer videoPlayer;

    [Header("エフェクト設定")]
    [Tooltip("強化購入時にキャラクターから生成するエフェクトのプレハブ")]
    [SerializeField] private GameObject purchaseEffectPrefab;

    [Tooltip("以前の設定との互換用（purchaseEffectPrefabが空の場合に使用）")]
    [SerializeField] private GameObject jewelSparkEffect;

    [Tooltip("エフェクトを発生させる位置（特定の手や頭など）。未設定の場合は指定したキャラクターの位置になります。")]
    [SerializeField] private Transform effectSpawnPoint;

    [Tooltip("エフェクトの発生位置オフセット（高さなどの微調整用）")]
    [SerializeField] private Vector3 effectOffset = Vector3.zero;

    [Tooltip("プレハブ自体の回転をそのまま使用するかどうか")]
    [SerializeField] private bool usePrefabRotation = false;

    [Tooltip("usePrefabRotationがfalseの場合の回転角度")]
    [SerializeField] private Vector3 customEffectRotation = new Vector3(-90, -90, 0);

    [Tooltip("生成したエフェクトをキャラクターの子オブジェクトにするかどうか")]
    [SerializeField] private bool parentEffectToCharacter = false;

    [SerializeField] private GameObject player;

    [Tooltip("換金所でプレイヤーのバッテリーを満タンに戻す")]
    [SerializeField] private bool refillBatteryOnClose = true;

    /// <summary>バッテリーを戻す対象。player フィールドとは別に保持する。</summary>
    private PlayerController cachedPlayerController;

    [Header("ボタンカラー")]
    [SerializeField] private Color normalColor = Color.white;
    [SerializeField] private Color maxLevelColor = Color.gray;
    [SerializeField] private Color cannotBuyColor = Color.red;

    [Header("星のカラー設定")]
    [SerializeField] private Color activeStarColor = Color.white;
    [SerializeField] private Color inactiveStarColor = new Color(0.3f, 0.3f, 0.3f, 1f);

    [Header("おすすめ表示")]
    [Tooltip("基本のおすすめ。買えるあいだはこの強化に「おすすめ！」を付ける")]
    [SerializeField] private string recommendedItemName = UpgradeManager.DRILL;
    [SerializeField] private string recommendLabel = "おすすめ！";
    [Tooltip("文字の色")]
    [SerializeField] private Color recommendTextColor = new Color(1f, 0.42f, 0.2f, 1f);
    [Tooltip("文字のふちの色。背景が無いので、ボタンの色に埋もれないようふちを付ける")]
    [SerializeField] private Color recommendOutlineColor = new Color(0.15f, 0.08f, 0.02f, 1f);
    [Tooltip("文字の表示枠の大きさ（幅・高さ）")]
    [SerializeField] private Vector2 recommendBadgeSize = new Vector2(100f, 26f);
    [Tooltip("文字の最大サイズ。枠に収まるよう、これ以下で自動調整される")]
    [SerializeField] private float recommendFontSizeMax = 15f;
    [Tooltip("ボタンの左上の角からのずらし量（右・上）")]
    [SerializeField] private Vector2 recommendBadgeOffset = new Vector2(4f, 0f);

    /// <summary>強化ごとの「おすすめ！」バッジ。ボタンの子としてコードで作る。</summary>
    private readonly Dictionary<ShopItem, GameObject> recommendBadges = new Dictionary<ShopItem, GameObject>();
    private ShopItem recommendedItem;

    private bool isInitialized = false;

    /// <summary>ショップ画面が開いているかどうか</summary>
    /// <summary>
    /// ショップが開いているか。
    /// </summary>
    /// <remarks>
    /// 以前は shopPanelRoot の活性状態から推測していたが、参照が外れていると
    /// 自分自身の活性状態（常にtrue）にフォールバックし、「開きっぱなし」と報告してしまう。
    /// その状態では PoseManager.IsInputBlocked が常にtrueになり、
    /// プレイヤーの操作判定が全て無効になるため、開閉で明示的に切り替える。
    /// </remarks>
    public bool IsOpen => isShopOpen;

    private bool isShopOpen;

    private void Awake()
    {
        if (Instance == null)
        {
            Instance = this;
        }
        else if (Instance != this)
        {
            Destroy(gameObject);
        }
    }

    private void Start()
    {
        InitializeIfNeeded();

        isShopOpen = false;

        // 起動時はパネルを閉じておく（メインシーン配置の場合）
        if (shopPanelRoot != null && shopPanelRoot != gameObject)
        {
            shopPanelRoot.SetActive(false);
        }

        // 起動時はショップ用カメラをOFFにしておく
        if (shopCamera != null)
        {
            shopCamera.enabled = false;
            shopCamera.gameObject.SetActive(false);
        }
    }

    private void OnEnable()
    {
        if (MoneyManager.Instance != null)
        {
            MoneyManager.Instance.OnMoneyChanged += OnMoneyChanged;
        }
    }

    private void OnDisable()
    {
        if (MoneyManager.Instance != null)
        {
            MoneyManager.Instance.OnMoneyChanged -= OnMoneyChanged;
        }
    }

    private void OnMoneyChanged(int newMoney)
    {
        UpdateTotalMoneyText();
        UpdateAllButtons();
    }

    private void InitializeIfNeeded()
    {
        if (isInitialized) return;
        isInitialized = true;

        if (shopPanelRoot == null) shopPanelRoot = gameObject;

        AutoBindMissingReferences();

        if (closeButton != null)
        {
            // 旧シーン再読み込みスクリプトが付いている場合は削除
            var asb = closeButton.GetComponent<anySceneButton>();
            if (asb != null)
            {
                Destroy(asb);
            }

            closeButton.onClick.RemoveListener(CloseShop);
            closeButton.onClick.AddListener(CloseShop);
        }

        for (int i = 0; i < shopItems.Count; i++)
        {
            var item = shopItems[i];
            item.currentLevel = UpgradeManager.GetLevel(item.itemName);
            UpdateDrillVisual(item);

            ShopItem target = item;
            int index = i;

            if (target.buyButton != null)
            {
                target.buyButton.onClick.RemoveAllListeners();
                target.buyButton.onClick.AddListener(() => TryPurchase(target));

                EventTrigger trigger = target.buyButton.gameObject.GetComponent<EventTrigger>();
                if (trigger == null) trigger = target.buyButton.gameObject.AddComponent<EventTrigger>();
                trigger.triggers.Clear();

                EventTrigger.Entry enterEntry = new EventTrigger.Entry();
                enterEntry.eventID = EventTriggerType.PointerEnter;
                enterEntry.callback.AddListener((data) => { ShowVideoAndCommonDesc(index); });
                trigger.triggers.Add(enterEntry);

                EventTrigger.Entry selectEntry = new EventTrigger.Entry();
                selectEntry.eventID = EventTriggerType.Select;
                selectEntry.callback.AddListener((data) => { ShowVideoAndCommonDesc(index); });
                trigger.triggers.Add(selectEntry);
            }

            if (item.descriptionImage != null)
            {
                item.descriptionImage.sprite = item.descriptionSprite;
                item.descriptionImage.enabled = item.descriptionSprite != null;
            }

            if (item.starImages != null)
            {
                foreach (var star in item.starImages)
                {
                    if (star != null) star.SetActive(true);
                }
            }
        }

        // 動画プレイヤーがポーズ中（Time.timeScale=0）でも再生できるように設定
        if (videoPlayer != null)
        {
            videoPlayer.timeReference = VideoTimeReference.Freerun;
        }

        CreateRecommendBadges();
    }


    /// <summary>
    /// 未アタッチのUIパーツ（ボタン、テキスト、星など）をShopCanvas内から自動検索して補完する
    /// </summary>
    private void AutoBindMissingReferences()
    {
        if (shopPanelRoot == null) shopPanelRoot = gameObject;

        // 1. 閉じるボタンの自動設定
        if (closeButton == null)
        {
            var btnTransform = shopPanelRoot.transform.Find("RePlay");
            if (btnTransform != null) closeButton = btnTransform.GetComponent<Button>();
        }

        // 2. 所持金テキストの自動設定
        if (totalMoneyText == null)
        {
            var moneyTransform = shopPanelRoot.transform.Find("Money (1)");
            if (moneyTransform != null)
            {
                totalMoneyText = moneyTransform.GetComponent<TextMeshProUGUI>();
            }
        }

        // 3. 動画プレイヤーの自動設定
        if (videoPlayer == null)
        {
            videoPlayer = shopPanelRoot.GetComponentInChildren<VideoPlayer>(true);
        }

        // 4. 各アイテムのボタン・星・価格テキスト等の自動設定
        Button[] allButtons = shopPanelRoot.GetComponentsInChildren<Button>(true);

        foreach (var item in shopItems)
        {
            // ボタンの検索 (Drill Button, Sonar Button, Radar/Rader Button, Jet Button)
            if (item.buyButton == null)
            {
                string targetName = item.itemName.ToLower();
                if (targetName == "rader") targetName = "radar";

                foreach (var b in allButtons)
                {
                    string bName = b.gameObject.name.ToLower();
                    if (bName.Contains(targetName))
                    {
                        item.buyButton = b;
                        break;
                    }
                }
            }

            if (item.buyButton != null)
            {
                Transform bTransform = item.buyButton.transform;

                // 価格テキスト (子オブジェクト "Money" の TextMeshProUGUI)
                if (item.priceText == null)
                {
                    var priceObj = bTransform.Find("Money");
                    if (priceObj != null)
                    {
                        item.priceText = priceObj.GetComponent<TextMeshProUGUI>();
                    }
                }

                // 説明テキスト (子オブジェクト "Text (TMP) (1)")
                if (item.itemDescriptionText == null)
                {
                    var descObj = bTransform.Find("Text (TMP) (1)");
                    if (descObj != null)
                    {
                        item.itemDescriptionText = descObj.GetComponent<TextMeshProUGUI>();
                    }
                }

                // アイコン画像 (子オブジェクト "Image (1)")
                if (item.descriptionImage == null)
                {
                    var imgObj = bTransform.Find("Image (1)");
                    if (imgObj != null)
                    {
                        item.descriptionImage = imgObj.GetComponent<Image>();
                    }
                }

                // 星UI (子オブジェクト "Stars" 配下の全子オブジェクト)
                if (item.starImages == null || item.starImages.Length == 0 || item.starImages[0] == null)
                {
                    var starsObj = bTransform.Find("Stars");
                    if (starsObj != null)
                    {
                        int childCount = starsObj.childCount;
                        item.starImages = new GameObject[childCount];
                        for (int c = 0; c < childCount; c++)
                        {
                            item.starImages[c] = starsObj.GetChild(c).gameObject;
                        }
                    }
                }
            }
        }
    }

    /// <summary>
    /// メインシーン上でショップ画面を開く
    /// </summary>
    public void OpenShop()
    {
        InitializeIfNeeded();

        isShopOpen = true;

        SoundManager.Instance?.PlayBGM("room2");

        if (shopPanelRoot != null)
        {
            shopPanelRoot.SetActive(true);
        }

        if (canvasesToHide != null)
        {
            foreach (var ui in canvasesToHide)
            {
                if (ui != null) ui.SetActive(false);
            }
        }

        if (mainCamera == null)
        {
            mainCamera = Camera.main;
        }

        if (mainCamera != null && shopCamera != null)
        {
            mainCamera.enabled = false;
            shopCamera.gameObject.SetActive(true);
            shopCamera.enabled = true;
        }

        Time.timeScale = 0f;

        // 換金所に着いた時点でバッテリーを満タンに戻す
        RefillPlayerBattery();

        if (player == null)
        {
            player = GameObject.FindWithTag("Player");
        }

        // 指定されたAnimatorを時間停止中（UnscaledTime）でも動くように設定
        activeAnimatedAnimator = animatedPlayerAnimator;
        if (activeAnimatedAnimator == null && player != null)
        {
            activeAnimatedAnimator = player.GetComponentInChildren<Animator>();
        }

        if (activeAnimatedAnimator != null)
        {
            originalUpdateMode = activeAnimatedAnimator.updateMode;
            activeAnimatedAnimator.updateMode = AnimatorUpdateMode.UnscaledTime;
        }

        RefreshAll();

        if (SoundManager.Instance != null)
        {
            SoundManager.Instance.PlaySE("つるはしで掘る1");
            SoundManager.Instance.StopLoopSE();
        }
        if (HapticsManager.Instance != null)
        {
            HapticsManager.Instance.Stop();
        }

        // 最初のボタンを選択状態にしてコントローラー操作を可能にする
        GameObject toSelect = firstSelectedButton;
        if (toSelect == null && shopItems.Count > 0 && shopItems[0].buyButton != null)
        {
            toSelect = shopItems[0].buyButton.gameObject;
        }

        if (toSelect != null && EventSystem.current != null)
        {
            EventSystem.current.SetSelectedGameObject(null);
            EventSystem.current.SetSelectedGameObject(toSelect);
        }
    }

    /// <summary>
    /// ショップ画面を閉じてゲームを再開する
    /// </summary>
    public void CloseShop()
    {
        isShopOpen = false;

        SoundManager.Instance?.PlayBGM("メインBGM");

        if (shopPanelRoot != null)
        {
            shopPanelRoot.SetActive(false);
        }

        if (activeAnimatedAnimator != null)
        {
            activeAnimatedAnimator.updateMode = originalUpdateMode;
            activeAnimatedAnimator = null;
        }

        if (canvasesToHide != null)
        {
            foreach (var ui in canvasesToHide)
            {
                if (ui != null) ui.SetActive(true);
            }
        }

        if (shopCamera != null)
        {
            shopCamera.enabled = false;
            shopCamera.gameObject.SetActive(false);
        }

        if (mainCamera != null)
        {
            mainCamera.enabled = true;
        }

        Time.timeScale = 1f;

        RefillPlayerBattery();

        if (videoPlayer != null)
        {
            videoPlayer.Stop();
        }

        if (SoundManager.Instance != null)
        {
            SoundManager.Instance.PlaySE("つるはしで掘る3");
        }
    }

    /// <summary>
    /// 換金所から戻るときにバッテリーを満タンに戻す。
    /// </summary>
    /// <remarks>
    /// 強化画面はメインシーン内で完結しておりシーンの再読込が起きないため、
    /// ここで明示的に戻さないとバッテリーが減ったままになる。
    /// </remarks>
    private void RefillPlayerBattery()
    {
        if (!refillBatteryOnClose) return;

        PlayerController playerController = FindPlayerController();
        if (playerController == null)
        {
            Debug.LogWarning("[ShoppingManager] PlayerController が見つからないため、バッテリーを戻せませんでした。");
            return;
        }

        playerController.RefillBattery();
    }

    private void UpdateItemLevelText(ShopItem item)
    {
        if (item.currentLevelText != null)
        {
            item.currentLevelText.text = item.currentLevel.ToString();
        }
    }

    /// <summary>
    /// 操作対象のプレイヤーを探す。
    /// </summary>
    /// <remarks>
    /// player フィールドはショップ内の表示用モデルを指していることがあり、
    /// PlayerController が付いているとは限らないため、こちらで別途探して保持する。
    /// </remarks>
    private PlayerController FindPlayerController()
    {
        if (cachedPlayerController != null) return cachedPlayerController;

        // Player タグは展示用モデルにも付いているため、タグでは探さない
        GameObject playerObject = PlayerController.FindPlayerObject();
        if (playerObject != null)
        {
            cachedPlayerController = playerObject.GetComponent<PlayerController>();
        }

        return cachedPlayerController;
    }

    public void RefreshAll()
    {
        for (int i = 0; i < shopItems.Count; i++)
        {
            var item = shopItems[i];
            item.currentLevel = UpgradeManager.GetLevel(item.itemName);
            UpdateDrillVisual(item);
            RefreshUI(item);
        }

        UpdateAllItemDescriptions();
        UpdateAllButtons();
        UpdateTotalMoneyText();


        if (descriptionText != null) descriptionText.text = "";
        if (videoPlayer != null) videoPlayer.Stop();
    }

    private void UpdateTotalMoneyText()
    {
        if (totalMoneyText != null && MoneyManager.Instance != null)
        {
            totalMoneyText.text = MoneyManager.Instance.GetMoney().ToString("N0");
        }
    }

    private void TryPurchase(ShopItem item)
    {
        if (item.currentLevel >= item.maxLevel)
        {
            SoundManager.Instance?.PlaySE("つるはしで掘る3");
            return;
        }

        MoneyManager mm = MoneyManager.Instance;
        if (mm == null)
        {
            SoundManager.Instance?.PlaySE("つるはしで掘る3");
            return;
        }

        int cost = item.CurrentPrice;

        if (mm.GetMoney() >= cost)
        {
            SoundManager.Instance?.PlaySE("つるはしで掘る4");
            mm.SpendMoney(cost);

            GameObject effectPrefabToSpawn = purchaseEffectPrefab != null ? purchaseEffectPrefab : jewelSparkEffect;
            if (effectPrefabToSpawn != null)
            {
                Transform targetTransform = effectSpawnPoint;
                if (targetTransform == null)
                {
                    targetTransform = (activeAnimatedAnimator != null) ? activeAnimatedAnimator.transform : (player != null ? player.transform : transform);
                }

                Vector3 spawnPos = (targetTransform != null ? targetTransform.position : Vector3.zero) + effectOffset;
                Quaternion spawnRot = usePrefabRotation ? effectPrefabToSpawn.transform.rotation : Quaternion.Euler(customEffectRotation);
                Transform parentTransform = parentEffectToCharacter ? targetTransform : null;

                GameObject effect = Instantiate(effectPrefabToSpawn, spawnPos, spawnRot, parentTransform);

                // 時間停止中でもパーティクルが動くように設定
                var pSystems = effect.GetComponentsInChildren<ParticleSystem>(true);
                foreach (var ps in pSystems)
                {
                    var main = ps.main;
                    main.useUnscaledTime = true;
                    ps.Play();
                }

                // エフェクト内にAnimatorがある場合も時間停止中に動くように設定
                var animators = effect.GetComponentsInChildren<Animator>(true);
                foreach (var anim in animators)
                {
                    anim.updateMode = AnimatorUpdateMode.UnscaledTime;
                }
            }

            UpgradeManager.IncreaseLevel(item.itemName);
            item.currentLevel = UpgradeManager.GetLevel(item.itemName);

            // itemNameがDrillのShopItemだけ、レベルに応じて見た目を更新する
            UpdateDrillVisual(item);

            UpdateAllButtons();
            UpdateItemDescription(item);
            UpdateTotalMoneyText();
            ShowVideoAndCommonDesc(shopItems.IndexOf(item));
        }
        else
        {
            SoundManager.Instance?.PlaySE("つるはしで掘る3");
        }
    }

    /// <summary>
    /// itemNameがUpgradeManager.DRILLと一致するShopItemだけ、
    /// 現在のDrillレベルに応じて対象オブジェクトの色とサイズを変更する。
    /// </summary>
    private void UpdateDrillVisual(ShopItem item)
    {
        if (item == null) return;

        // ShopItemのitemNameがDrillとして登録された名前と一致しない場合は何もしない
        if (!string.Equals(item.itemName, UpgradeManager.DRILL, System.StringComparison.Ordinal))
            return;

        if (item.drillTarget == null)
        {
            Debug.LogWarning("[ShoppingManager] Drillの見た目変更対象(drillTarget)が設定されていません。", this);
        }

        int level = Mathf.Max(1, item.currentLevel);

        // 成長度合い：Lv.1で0、最大レベルで1
        float t = item.maxLevel > 1 ? Mathf.Clamp01((level - 1f) / (item.maxLevel - 1f)) : 1f;

        // サイズ：Lv.1の1倍から最大レベルのdrillMaxScaleMultiplier倍まで均等に大きくする（指数的に巨大化しない）
        float scale = Mathf.Lerp(1f, Mathf.Max(1f, item.drillMaxScaleMultiplier), t);

        // 色：配列の0番目がLv.1、1番目がLv.2 ...（アルファは常に1にして透明化を防ぐ）
        bool hasColor = item.drillLevelColors != null && item.drillLevelColors.Length > 0;
        Color color = Color.white;
        if (hasColor)
        {
            color = item.drillLevelColors[Mathf.Clamp(level - 1, 0, item.drillLevelColors.Length - 1)];
            color.a = 1f;
        }
        Color emission = hasColor ? color * (item.drillMaxEmission * t) : Color.black;

        if (item.drillTarget != null)
        {
            ApplyDrillVisual(item.drillTarget, item.drillBaseScale * scale, hasColor, color, emission);
        }

        if (item.extraDrillTargets != null)
        {
            foreach (GameObject extra in item.extraDrillTargets)
            {
                if (extra == null) continue;
                // 追加対象は個別にサイズが違うので、最初の大きさを覚えておきそれを基準にする
                if (!drillInitialScales.TryGetValue(extra, out Vector3 baseScale))
                {
                    baseScale = extra.transform.localScale;
                    drillInitialScales[extra] = baseScale;
                }
                ApplyDrillVisual(extra, baseScale * scale, hasColor, color, emission);
            }
        }
    }

    private readonly Dictionary<GameObject, Vector3> drillInitialScales = new Dictionary<GameObject, Vector3>();

    private static void ApplyDrillVisual(GameObject target, Vector3 scale, bool applyColor, Color color, Color emission)
    {
        target.transform.localScale = scale;
        if (!applyColor) return;

        // パーティクル等は除外し、メッシュだけ色を変える
        foreach (Renderer r in target.GetComponentsInChildren<Renderer>(true))
        {
            if (!(r is MeshRenderer) && !(r is SkinnedMeshRenderer)) continue;

            foreach (Material mat in r.materials)
            {
                if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", color);
                if (mat.HasProperty("_Color")) mat.SetColor("_Color", color);
                if (mat.HasProperty("_EmissionColor"))
                {
                    mat.EnableKeyword("_EMISSION");
                    mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
                    mat.SetColor("_EmissionColor", emission);
                }
            }
        }
    }

    private void RefreshUI(ShopItem item)
    {
        bool isMax = item.currentLevel >= item.maxLevel;
        MoneyManager mm = MoneyManager.Instance;
        bool canBuy = mm != null && mm.GetMoney() >= item.CurrentPrice;

        if (item.priceText != null)
            item.priceText.text = isMax ? "---" : $"{item.CurrentPrice:N0}";

        if (item.starImages != null)
        {
            for (int i = 0; i < item.starImages.Length; i++)
            {
                if (item.starImages[i] != null)
                {
                    Image starImage = item.starImages[i].GetComponent<Image>();
                    if (starImage != null)
                    {
                        starImage.color = (i < item.currentLevel) ? activeStarColor : inactiveStarColor;
                    }
                }
            }
        }

        if (item.priceText != null)
            item.priceText.text = isMax ? "---" : $"{item.CurrentPrice:N0}";

        // 現在のレベル表示を更新
        UpdateItemLevelText(item);

        if (item.buyButton != null)
        {
            item.buyButton.interactable = true;
            ColorBlock cb = item.buyButton.colors;

            if (isMax)
            {
                cb.normalColor = maxLevelColor;
                cb.highlightedColor = maxLevelColor;
                cb.selectedColor = maxLevelColor;
                cb.pressedColor = maxLevelColor;
            }
            else if (!canBuy)
            {
                cb.normalColor = cannotBuyColor;
                cb.highlightedColor = cannotBuyColor;
                cb.selectedColor = cannotBuyColor;
                cb.pressedColor = cannotBuyColor;
            }
            else
            {
                cb.normalColor = normalColor;
                cb.highlightedColor = normalColor * 0.9f;
                cb.selectedColor = normalColor * 0.9f;
                cb.pressedColor = normalColor * 0.8f;
            }
            item.buyButton.colors = cb;
        }

        if (item.descriptionImage != null)
        {
            item.descriptionImage.sprite = item.descriptionSprite;
            item.descriptionImage.enabled = item.descriptionSprite != null;
        }
    }

    private void UpdateItemDescription(ShopItem item)
    {
        if (item.itemDescriptionText != null &&
            item.levelDescriptions != null &&
            item.levelDescriptions.Count > 0)
        {
            int descIndex = Mathf.Clamp(
                item.currentLevel - 1,
                0,
                item.levelDescriptions.Count - 1);

            item.itemDescriptionText.text = item.levelDescriptions[descIndex];
        }
    }

    private void UpdateAllItemDescriptions()
    {
        foreach (var item in shopItems)
        {
            UpdateItemDescription(item);
        }
    }

    public void ShowVideoAndCommonDesc(int itemIndex)
    {
        if (itemIndex < 0 || itemIndex >= shopItems.Count) return;

        ShopItem item = shopItems[itemIndex];

        if (descriptionText != null && item.levelDescriptions != null && item.levelDescriptions.Count > 0)
        {
            int descIndex = Mathf.Clamp(item.currentLevel - 1, 0, item.levelDescriptions.Count - 1);
            descriptionText.text = item.levelDescriptions[descIndex];
        }

        if (videoPlayer != null && item.descriptionVideo != null)
        {
            videoPlayer.Stop();
            videoPlayer.clip = item.descriptionVideo;
            videoPlayer.isLooping = true;
            videoPlayer.Play();
        }
    }

    private void UpdateAllButtons()
    {
        foreach (var item in shopItems)
        {
            RefreshUI(item);
        }

        UpdateRecommendation();
    }

    private void Update()
    {
        // 時間停止中でも目に留まるよう、実時間でゆっくり拡大縮小させる
        if (!isShopOpen || recommendedItem == null) return;
        if (!recommendBadges.TryGetValue(recommendedItem, out GameObject badge) || badge == null) return;

        float s = 1f + 0.06f * Mathf.Sin(Time.unscaledTime * 5f);
        badge.transform.localScale = new Vector3(s, s, 1f);
    }

    /// <summary>その強化を、いま買えるか（最大レベルではなく、所持金が足りている）。</summary>
    private bool CanBuyNow(ShopItem item)
    {
        if (item == null || item.currentLevel >= item.maxLevel) return false;
        if (item.buyButton == null || !item.buyButton.gameObject.activeSelf) return false;

        MoneyManager mm = MoneyManager.Instance;
        return mm != null && mm.GetMoney() >= item.CurrentPrice;
    }

    /// <summary>
    /// 「おすすめ！」を付ける強化を選び直す。
    /// </summary>
    /// <remarks>
    /// 何を買えばいいか分からない人向けに、基本は掘る速さが一番効くドリルを勧める。
    /// ドリルが最大レベルかお金が足りないときは、買えない物を勧めないよう、
    /// いま買える物の中でレベルが一番低い物（同じなら安い物）に付ける。買える物が無ければ出さない。
    /// </remarks>
    private void UpdateRecommendation()
    {
        ShopItem best = null;

        foreach (var item in shopItems)
        {
            if (item.itemName == recommendedItemName && CanBuyNow(item))
            {
                best = item;
                break;
            }
        }

        if (best == null)
        {
            foreach (var item in shopItems)
            {
                if (!CanBuyNow(item)) continue;
                if (best == null
                    || item.currentLevel < best.currentLevel
                    || (item.currentLevel == best.currentLevel && item.CurrentPrice < best.CurrentPrice))
                {
                    best = item;
                }
            }
        }

        recommendedItem = best;

        foreach (var pair in recommendBadges)
        {
            if (pair.Value == null) continue;
            bool show = pair.Key == best;
            if (pair.Value.activeSelf != show) pair.Value.SetActive(show);
            if (!show) pair.Value.transform.localScale = Vector3.one;
        }
    }

    /// <summary>
    /// 各強化のボタンの上端に「おすすめ！」バッジを作っておく（最初は非表示）。
    /// プレハブを用意しなくて済むよう、コードで作る。
    /// </summary>
    private void CreateRecommendBadges()
    {
        TMP_FontAsset font = FindFontForLabel(recommendLabel);

        foreach (var item in shopItems)
        {
            if (item.buyButton == null || recommendBadges.ContainsKey(item)) continue;

            var badge = new GameObject("RecommendBadge", typeof(RectTransform));
            var rect = (RectTransform)badge.transform;
            rect.SetParent(item.buyButton.transform, false);
            // ボタンの左上の角に、上端をまたぐように置く
            rect.anchorMin = new Vector2(0f, 1f);
            rect.anchorMax = new Vector2(0f, 1f);
            rect.pivot = new Vector2(0f, 0.5f);
            rect.sizeDelta = recommendBadgeSize;
            rect.anchoredPosition = recommendBadgeOffset;

            // 背景は付けず、文字だけ。ボタンの色に埋もれないよう、ふちを付ける。
            var label = badge.AddComponent<TextMeshProUGUI>();
            if (font != null) label.font = font;
            label.text = recommendLabel;
            label.color = recommendTextColor;
            label.fontStyle = FontStyles.Bold;
            label.alignment = TextAlignmentOptions.Left;
            label.enableAutoSizing = true;
            label.fontSizeMin = 10f;
            label.fontSizeMax = recommendFontSizeMax;
            label.raycastTarget = false;
            label.outlineColor = recommendOutlineColor;
            label.outlineWidth = 0.25f;

            // ボタンの他の部品より手前に描く
            rect.SetAsLastSibling();
            badge.SetActive(false);
            recommendBadges[item] = badge;
        }

        UpdateRecommendation();
    }

    /// <summary>ショップ内の文字のうち、指定した文字列（日本語）を表示できるフォントを探す。</summary>
    private TMP_FontAsset FindFontForLabel(string text)
    {
        if (shopPanelRoot == null) return null;

        TMP_FontAsset fallback = null;
        foreach (var t in shopPanelRoot.GetComponentsInChildren<TMP_Text>(true))
        {
            if (t.font == null) continue;
            if (fallback == null) fallback = t.font;
            if (t.font.HasCharacters(text, out uint[] _, true, true)) return t.font;
        }
        return fallback;
    }
}