using UnityEngine;

/// <summary>
/// ジュエルが置かれた最下層の下の空間に入ったら、プレイヤーのそばに
/// ジュエルの方向へ伸びる光のオーラを出す。
/// </summary>
/// <remarks>
/// 空間は横に広く暗いので、端から入るとジュエルが画面に映らず、どこにあるか分からない。
/// ジュエル（VoxelTerrain が生成時に付ける）に付けておき、オーラ自体は別オブジェクトとして作る。
/// ジュエルは拡大されているので、子にすると大きさが崩れるため。
/// </remarks>
public class GoalDirectionAura : MonoBehaviour
{
    [Tooltip("プレイヤーの中心から、オーラを出す位置までの距離")]
    [SerializeField] private float distanceFromPlayer = 2.2f;
    [Tooltip("オーラの大きさ（x: ジュエルへ向かう方向の長さ、y: 幅）")]
    [SerializeField] private Vector2 auraSize = new Vector2(3.2f, 1.8f);
    [SerializeField] private Color auraColor = new Color(1f, 0.85f, 0.4f, 1f);
    [Tooltip("ジュエルにこの距離まで近づいたら、オーラを消す")]
    [SerializeField] private float hideDistance = 6f;
    [SerializeField] private float pulseSpeed = 3f;
    [Tooltip("オーラの出入りにかける時間（秒）")]
    [SerializeField] private float fadeTime = 0.4f;

    private const int TextureSize = 128;
    private static Sprite cachedSprite;

    private Transform aura;
    private SpriteRenderer auraRenderer;
    private Light auraLight;
    private float visibility;

    private void Start()
    {
        var go = new GameObject("GoalDirectionAura");
        go.transform.SetParent(transform.parent, false);
        aura = go.transform;

        auraRenderer = go.AddComponent<SpriteRenderer>();
        auraRenderer.sprite = GetAuraSprite();
        auraRenderer.color = new Color(auraColor.r, auraColor.g, auraColor.b, 0f);

        auraLight = go.AddComponent<Light>();
        auraLight.type = LightType.Point;
        auraLight.color = auraColor;
        auraLight.range = 7f;
        auraLight.intensity = 0f;
        auraLight.shadows = LightShadows.None;

        go.SetActive(false);
    }

    private void OnDestroy()
    {
        if (aura != null) Destroy(aura.gameObject);
    }

    private void LateUpdate()
    {
        if (aura == null) return;

        GameObject player = PlayerController.FindPlayerObject();
        bool show = player != null && ShouldShow(player.transform.position);

        visibility = Mathf.MoveTowards(visibility, show ? 1f : 0f, Time.deltaTime / Mathf.Max(0.01f, fadeTime));
        if (visibility <= 0f)
        {
            if (aura.gameObject.activeSelf) aura.gameObject.SetActive(false);
            return;
        }
        if (!aura.gameObject.activeSelf) aura.gameObject.SetActive(true);
        if (player == null) return;

        // 画面は YZ 平面（右が +Z、上が +Y）。カメラは +X 側から見ている。
        Vector3 playerPos = player.transform.position;
        Vector2 toGoal = new Vector2(transform.position.z - playerPos.z, transform.position.y - playerPos.y);
        if (toGoal.sqrMagnitude < 0.0001f) return;
        Vector2 dir = toGoal.normalized;

        aura.position = new Vector3(
            playerPos.x + 0.6f,
            playerPos.y + dir.y * distanceFromPlayer,
            playerPos.z + dir.x * distanceFromPlayer);

        float angle = Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg;
        aura.rotation = Quaternion.Euler(0f, -90f, 0f) * Quaternion.Euler(0f, 0f, angle);
        aura.localScale = new Vector3(auraSize.x, auraSize.y, 1f);

        float pulse = 0.65f + 0.35f * Mathf.Sin(Time.time * pulseSpeed);
        auraRenderer.color = new Color(auraColor.r, auraColor.g, auraColor.b, pulse * visibility);
        auraLight.intensity = 2.5f * pulse * visibility;
    }

    private bool ShouldShow(Vector3 playerPos)
    {
        if (GoalJewelry.isGoalReached) return false;
        if (TimelineManager.IsPlaying) return false;

        VoxelTerrain terrain = VoxelTerrain.Instance;
        if (terrain == null || playerPos.y > terrain.GoalAreaTopWorldY) return false;

        Vector2 diff = new Vector2(transform.position.z - playerPos.z, transform.position.y - playerPos.y);
        return diff.magnitude > hideDistance;
    }

    /// <summary>
    /// 中心が明るく外側ほど薄くなる、ジュエル側（右）に少し寄った光のスプライトを作る。
    /// 画像ファイルを用意しなくて済むよう、コードで描く。
    /// </summary>
    private static Sprite GetAuraSprite()
    {
        if (cachedSprite != null) return cachedSprite;

        var tex = new Texture2D(TextureSize, TextureSize, TextureFormat.RGBA32, false)
        {
            wrapMode = TextureWrapMode.Clamp,
            filterMode = FilterMode.Bilinear,
        };

        var pixels = new Color32[TextureSize * TextureSize];
        for (int y = 0; y < TextureSize; y++)
        {
            for (int x = 0; x < TextureSize; x++)
            {
                float u = (x + 0.5f) / TextureSize * 2f - 1f;
                float v = (y + 0.5f) / TextureSize * 2f - 1f;

                // 右側（ジュエルへ向かう側）ほど広く、左側はすぼめて、向きが分かる形にする。
                float width = Mathf.Lerp(0.35f, 1f, (u + 1f) * 0.5f);
                float d = Mathf.Sqrt(u * u + (v / width) * (v / width));
                float a = Mathf.Clamp01(1f - d);
                a = a * a;

                pixels[y * TextureSize + x] = new Color32(255, 255, 255, (byte)(a * 255f));
            }
        }
        tex.SetPixels32(pixels);
        tex.Apply();

        cachedSprite = Sprite.Create(tex, new Rect(0, 0, TextureSize, TextureSize), new Vector2(0.5f, 0.5f), TextureSize);
        return cachedSprite;
    }
}
