using UnityEngine;

/// <summary>
/// 実機プレイ用モード（DemoMode）のときだけ、スタート地点のまわりに台本どおりの配置を置く。
/// </summary>
/// <remarks>
/// シードを固定しただけでは、宝箱や爆弾の場所は乱数まかせで、台本の場面どおりには出てこない。
/// そこで、台本の場面がいつも同じように起きるよう、スタート地点からの位置を決めて置く。
///   ① 下へ掘るとレーダーが反応し、真下の宝箱（札束）を見つける
///   ② 周りにも反応が多く、ソナーを使って左右の宝箱を見つける
///   ③ そのまま真下を掘ると爆弾が出てきて、逃げられずに被弾する
///   ④ 周りの宝箱を回収すると、土の中で光っている扉（ショップ）が見える
///   ⑤ ショップでドリル・ソナー・レーダーを強化する（ここまでで 30万 たまり、3つで 20万）
///   ⑥ 強化したレーダーで、扉の先の「レベル1では届かなかった」爆弾と宝箱に反応する。
///      強化したソナーを打つと、爆弾が赤いマーカーで分かる
/// 位置はスタート地点からの相対で、ブロック数ではなくワールドの距離（dy はマイナスが下、dz はマイナスが左）。
/// 1ブロックの大きさ（blockSize）が 0.5 なので、ブロック数で書くと見た目の半分の距離に詰まってしまう。
/// レーダーの届く距離（レベル1で約30、レベル2で約60）もワールドの距離なので、それに合わせている。
/// 画面の縦はおよそ 30（カメラの orthographic size 15 の2倍）。
/// 台本に合わせて場所を変えるときは、下の表の数字だけを直せばよい。
/// この範囲にはランダムな宝箱・爆弾・扉を置かないので、台本にない物が混ざることもない。
/// </remarks>
public partial class VoxelTerrain
{
    private struct DemoPlacement
    {
        public SpawnItemType Type;
        public int Dy;
        public int Dz;
        public DemoPlacement(SpawnItemType type, int dy, int dz) { Type = type; Dy = dy; Dz = dz; }
    }

    /// <summary>台本の順に置く宝箱と爆弾。GoldLeatherBag は札束（10万）、LeatherBag はお札（5万）。</summary>
    private static readonly DemoPlacement[] DemoItems =
    {
        // ① 真下の宝箱（レーダーが反応する）
        new DemoPlacement(SpawnItemType.GoldLeatherBag, -18, 0),
        // ② ソナーで見つける左右の宝箱
        new DemoPlacement(SpawnItemType.LeatherBag, -24, -14),
        new DemoPlacement(SpawnItemType.GoldLeatherBag, -28, 15),
        // ③ 真下を掘り続けると出てくる爆弾
        new DemoPlacement(SpawnItemType.Bomb, -36, 0),
        // ④ 爆発のあとに回収する宝箱
        new DemoPlacement(SpawnItemType.LeatherBag, -44, -11),
        // ⑥ 扉の先。扉から見て、レベル1のレーダー（約30）では届かず、レベル2（約60）なら届く距離（32〜56）
        new DemoPlacement(SpawnItemType.Bomb, -96, -15),
        new DemoPlacement(SpawnItemType.Bomb, -102, 2),
        new DemoPlacement(SpawnItemType.Bomb, -112, -12),
        new DemoPlacement(SpawnItemType.GoldLeatherBag, -98, 18),
        new DemoPlacement(SpawnItemType.LeatherBag, -108, -32),
        new DemoPlacement(SpawnItemType.Oxygen, -114, 4),
    };

    /// <summary>
    /// ⑤ 土の中で光っている扉（ショップ）の位置。
    /// ③の爆弾のあたりからは画面の外で光も届かず（約34離れている）、
    /// ④の宝箱を取ったあたりで初めて画面の下に光が差し込み、「あれは何だ？」となる位置。
    /// </summary>
    private const int DemoDoorDy = -64;
    private const int DemoDoorDz = -20;

    /// <summary>台本どおりに進むよう、この範囲にはランダムな宝箱・爆弾・扉を置かない。</summary>
    private const int DemoReservedHalfWidth = 46;
    private const int DemoReservedDepth = 126;

    /// <summary>
    /// ④の爆発後の宝箱（dy = -44）あたりから下の深さ。
    /// ここより上は「初めは硬い地面がほとんどない」土の地面にし、
    /// ここより下は「ほとんど石（少しだけ土が混じる自然な地面）」に変えて、
    /// ショップ前の「このままだと掘りづらい」→「ショップで強化して快適！」を体験できるようにする。
    /// </summary>
    private const int DemoStoneStartDepth = 44;
    private const int DemoStoneEndDepth = 126;
    private const float DemoStoneTransitionWorld = 3.5f;
    private const float DemoStoneWaveWorld = 2.0f;
    private const float DemoStoneNoiseScale = 0.12f;

    /// <summary>石になる割合を決めるノイズしきい値（0〜1）。小さいほど石が多くなる（0.32 で約85%が石、残りが土の塊）。</summary>
    private const float DemoStoneNoiseThreshold = 0.32f;

    private bool demoLayoutActive;
    private Vector3Int demoStart;

    /// <summary>ワールドの距離を、ブロック数に直す。</summary>
    private int DemoToBlocks(float worldDistance)
    {
        return Mathf.RoundToInt(worldDistance / Mathf.Max(0.01f, blockSize));
    }

    /// <summary>実機プレイ用の配置のために、ランダムな配置を避ける場所か。</summary>
    private bool IsDemoReserved(int y, int z)
    {
        if (!demoLayoutActive) return false;
        return Mathf.Abs(z - demoStart.z) <= DemoToBlocks(DemoReservedHalfWidth)
            && y <= demoStart.y
            && y >= demoStart.y - DemoToBlocks(DemoReservedDepth);
    }

    /// <summary>
    /// 地形を作った直後（メッシュを作る前）に呼ぶ。
    /// 序盤（dy > -44 付近）を土にし、④の宝箱（dy = -44）あたりから下を自然な石メインの地面にする。
    /// </summary>
    private void PrepareDemoTerrain(Vector3Int startPoint)
    {
        demoLayoutActive = DemoMode.IsActive;
        if (!demoLayoutActive) return;
        demoStart = startPoint;

        // 置く場所が空洞に面していると最初から見えてしまうので、先にまわりを埋めておく
        foreach (DemoPlacement p in DemoItems)
        {
            FillAroundWithDirt(startPoint.y + DemoToBlocks(p.Dy), startPoint.z + DemoToBlocks(p.Dz), Mathf.Max(1, itemBurialMargin));
        }
        FillAroundWithDirt(startPoint.y + DemoToBlocks(DemoDoorDy), startPoint.z + DemoToBlocks(DemoDoorDz), Mathf.Max(1, doorBurialMargin));

        int halfWidth = DemoToBlocks(DemoReservedHalfWidth);
        int stoneStartY = startPoint.y - DemoToBlocks(DemoStoneStartDepth);
        int stoneEndY = Mathf.Max(GoalThresholdY, startPoint.y - DemoToBlocks(DemoStoneEndDepth));
        float transitionBlocks = Mathf.Max(1f, DemoToBlocks(DemoStoneTransitionWorld));
        float waveAmplitudeBlocks = DemoToBlocks(DemoStoneWaveWorld);

        for (int z = startPoint.z - halfWidth; z <= startPoint.z + halfWidth; z++)
        {
            // 境目が一直線にならないよう、横位置（z）ごとにパーリンノイズで高さを揺らす
            float waveNoise = Mathf.PerlinNoise(z * 0.08f + DemoMode.Seed * 0.1f, DemoMode.Seed * 0.23f);
            float boundaryY = stoneStartY + (waveNoise - 0.5f) * 2f * waveAmplitudeBlocks;

            for (int y = stoneEndY; y <= startPoint.y; y++)
            {
                float depthBelowBoundary = boundaryY - y;
                byte targetBlock;

                if (depthBelowBoundary <= -transitionBlocks)
                {
                    // ④の宝箱より上の序盤エリア：すべて土にする
                    targetBlock = (byte)BlockType.Dirt;
                }
                else
                {
                    // ④の宝箱（dy = -44）付近〜下のエリア：自然に少しだけ土が混じる「ほとんど石」の地層
                    float t = Mathf.Clamp01((depthBelowBoundary + transitionBlocks) / (transitionBlocks * 1.5f));
                    float threshold = Mathf.Lerp(0.85f, DemoStoneNoiseThreshold, t);
                    float patchNoise = Mathf.PerlinNoise(
                        z * DemoStoneNoiseScale + DemoMode.Seed * 0.17f,
                        y * DemoStoneNoiseScale + DemoMode.Seed * 0.31f);

                    targetBlock = patchNoise >= threshold ? (byte)BlockType.Stone : (byte)BlockType.Dirt;
                }

                for (int x = 0; x < thicknessX; x++)
                {
                    if (!IsInside(x, y, z)) continue;
                    byte b = mapData[x, y, z];
                    if (b == (byte)BlockType.Air || b == (byte)BlockType.Bedrock || b == (byte)BlockType.Boundary) continue;

                    mapData[x, y, z] = targetBlock;
                }
            }
        }
    }

    private void FillAroundWithDirt(int centerY, int centerZ, int margin)
    {
        for (int y = centerY - margin; y <= centerY + margin; y++)
        {
            for (int z = centerZ - margin; z <= centerZ + margin; z++)
            {
                for (int x = 0; x < thicknessX; x++)
                {
                    if (!IsInside(x, y, z)) continue;
                    if (mapData[x, y, z] == (byte)BlockType.Air) mapData[x, y, z] = (byte)BlockType.Dirt;
                }
            }
        }
    }

    /// <summary>ランダムな宝箱・爆弾・扉を置いたあとに呼ぶ。台本どおりの配置を置く。</summary>
    private void SpawnDemoLayout()
    {
        if (!demoLayoutActive) return;

        int x = thicknessX / 2;
        foreach (DemoPlacement p in DemoItems)
        {
            var coord = new Vector3Int(x, demoStart.y + DemoToBlocks(p.Dy), demoStart.z + DemoToBlocks(p.Dz));
            if (!IsInside(coord.x, coord.y, coord.z))
            {
                Debug.LogWarning($"[VoxelTerrain] 実機プレイ用の配置 {p.Type}（{p.Dy}, {p.Dz}）がステージの外です。");
                continue;
            }
            SpawnItemAt(p.Type, coord, GetRelayID(coord.y));
        }

        var door = new Vector3Int(x, demoStart.y + DemoToBlocks(DemoDoorDy), demoStart.z + DemoToBlocks(DemoDoorDz));
        if (doorPrefab != null && IsInside(door.x, door.y, door.z))
        {
            SpawnDoorAt(door);
        }

        GameLogger.Event("DemoLayout", $"start={demoStart} items={DemoItems.Length} door={door}");
    }
}
