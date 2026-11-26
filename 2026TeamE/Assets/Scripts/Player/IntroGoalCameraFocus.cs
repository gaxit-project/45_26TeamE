using UnityEngine;
using UnityEngine.Playables;

/// <summary>
/// 導入演出（タイムライン）の最初に映すカメラの高さを、実際のジュエルの位置に合わせる。
/// </summary>
/// <remarks>
/// タイムラインのカメラの動きは固定の座標で記録されているため、ジュエルの置き場所や
/// ステージの高さを変えると、何も無い場所を映してしまう。
/// タイムラインが動かした位置に「ジュエルとのずれ」を足し、パンが進むにつれて
/// ずれを 0 に戻すことで、終わりの位置（プレイヤー）は記録どおりのまま、始まりだけジュエルに合わせる。
/// タイムラインの評価より後に上書きしたいので LateUpdate で行う。
/// </remarks>
public class IntroGoalCameraFocus : MonoBehaviour
{
    [Tooltip("タイムラインでジュエルを映したまま止まっている時間（秒）")]
    [SerializeField] private float holdEndTime = 1.5f;
    [Tooltip("タイムラインでプレイヤーまでのパンが終わる時刻（秒）")]
    [SerializeField] private float panEndTime = 5.5f;

    private PlayableDirector director;
    private bool hasHoldY;
    private float holdY;

    public void Init(PlayableDirector targetDirector)
    {
        director = targetDirector;
    }

    private void LateUpdate()
    {
        if (director == null || director.state != PlayState.Playing)
        {
            if (director == null || director.time >= panEndTime) Destroy(this);
            return;
        }

        float time = (float)director.time;
        float animatedY = transform.position.y;

        // 止まっている間のタイムライン上の高さを、ずれの基準にする。
        if (time <= holdEndTime || !hasHoldY)
        {
            holdY = animatedY;
            hasHoldY = true;
        }

        Transform goal = VoxelTerrain.Instance != null ? VoxelTerrain.Instance.GoalTreasure : null;
        if (goal == null) return;

        float offset = goal.position.y - holdY;
        float progress = Mathf.InverseLerp(holdEndTime, panEndTime, time);
        float remaining = 1f - Mathf.SmoothStep(0f, 1f, progress);

        Vector3 pos = transform.position;
        pos.y = animatedY + offset * remaining;
        transform.position = pos;

        if (time >= panEndTime) Destroy(this);
    }
}
