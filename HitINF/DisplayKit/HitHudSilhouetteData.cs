// Copyright (C) 2026 DNT_OF
// SPDX-License-Identifier: Apache-2.0

namespace HitINF.DisplayKit;

/// <summary>单个 11 区真实人体剪影水平扫描线切片（基准坐标系：1.0x 像素）。</summary>
public readonly struct HitHudSilhouetteSlice
{
    public HitHudZone Zone { get; }
    public float X { get; }
    public float Y { get; }
    public float Width { get; }
    public float Height { get; }
    public float TopRadius { get; }
    public float BottomRadius { get; }

    public HitHudSilhouetteSlice(
        HitHudZone zone,
        float x,
        float y,
        float width,
        float height,
        float topRadius,
        float bottomRadius)
    {
        Zone = zone;
        X = x;
        Y = y;
        Width = width;
        Height = height;
        TopRadius = topRadius;
        BottomRadius = bottomRadius;
    }
}

/// <summary>
/// 11 区真实人体解剖轮廓扫描线几何数据（1:1 采样自标准正面解剖路径，零方块人拼接）。
/// 切片在同部位内部按 0.5px 网格精确无缝衔接，避免半透明重叠条纹；部位交界处保留约 0.9–1.0px 解剖分界间隙。
/// </summary>
public static class HitHudSilhouetteData
{
    public const float BaseWidth = 43.75f;
    public const float BaseHeight = 112.00f;

    public static readonly HitHudSilhouetteSlice[] Slices =
    {
        // head (11 slices)
        new HitHudSilhouetteSlice(HitHudZone.Head, 18.50f, 0.00f, 6.74f, 1.50f, 0.60f, 0.00f),
        new HitHudSilhouetteSlice(HitHudZone.Head, 16.59f, 1.50f, 10.57f, 1.50f, 0.00f, 0.00f),
        new HitHudSilhouetteSlice(HitHudZone.Head, 15.60f, 3.00f, 12.54f, 1.50f, 0.00f, 0.00f),
        new HitHudSilhouetteSlice(HitHudZone.Head, 15.03f, 4.50f, 13.69f, 1.50f, 0.00f, 0.00f),
        new HitHudSilhouetteSlice(HitHudZone.Head, 14.70f, 6.00f, 14.36f, 4.50f, 0.00f, 0.00f),
        new HitHudSilhouetteSlice(HitHudZone.Head, 14.96f, 10.50f, 13.82f, 1.50f, 0.00f, 0.00f),
        new HitHudSilhouetteSlice(HitHudZone.Head, 15.39f, 12.00f, 12.96f, 1.50f, 0.00f, 0.00f),
        new HitHudSilhouetteSlice(HitHudZone.Head, 16.06f, 13.50f, 11.64f, 1.50f, 0.00f, 0.00f),
        new HitHudSilhouetteSlice(HitHudZone.Head, 17.03f, 15.00f, 9.68f, 1.50f, 0.00f, 0.00f),
        new HitHudSilhouetteSlice(HitHudZone.Head, 18.53f, 16.50f, 6.69f, 1.50f, 0.00f, 0.00f),
        new HitHudSilhouetteSlice(HitHudZone.Head, 18.85f, 18.00f, 6.05f, 2.00f, 0.00f, 0.80f),
        // chest (5 slices)
        new HitHudSilhouetteSlice(HitHudZone.Chest, 12.17f, 21.00f, 19.41f, 1.50f, 0.60f, 0.00f),
        new HitHudSilhouetteSlice(HitHudZone.Chest, 11.51f, 22.50f, 20.74f, 1.50f, 0.00f, 0.00f),
        new HitHudSilhouetteSlice(HitHudZone.Chest, 11.03f, 24.00f, 21.70f, 1.50f, 0.00f, 0.00f),
        new HitHudSilhouetteSlice(HitHudZone.Chest, 10.70f, 25.50f, 22.35f, 1.50f, 0.00f, 0.00f),
        new HitHudSilhouetteSlice(HitHudZone.Chest, 10.43f, 27.00f, 22.89f, 4.50f, 0.00f, 1.20f),
        // stomach (9 slices)
        new HitHudSilhouetteSlice(HitHudZone.Stomach, 10.34f, 32.50f, 23.07f, 3.00f, 1.20f, 0.00f),
        new HitHudSilhouetteSlice(HitHudZone.Stomach, 10.53f, 35.50f, 22.68f, 1.50f, 0.00f, 0.00f),
        new HitHudSilhouetteSlice(HitHudZone.Stomach, 10.72f, 37.00f, 22.30f, 1.50f, 0.00f, 0.00f),
        new HitHudSilhouetteSlice(HitHudZone.Stomach, 10.96f, 38.50f, 21.84f, 1.50f, 0.00f, 0.00f),
        new HitHudSilhouetteSlice(HitHudZone.Stomach, 11.23f, 40.00f, 21.29f, 1.50f, 0.00f, 0.00f),
        new HitHudSilhouetteSlice(HitHudZone.Stomach, 11.54f, 41.50f, 20.68f, 1.50f, 0.00f, 0.00f),
        new HitHudSilhouetteSlice(HitHudZone.Stomach, 11.87f, 43.00f, 20.00f, 1.50f, 0.00f, 0.00f),
        new HitHudSilhouetteSlice(HitHudZone.Stomach, 12.24f, 44.50f, 19.28f, 1.50f, 0.00f, 0.00f),
        new HitHudSilhouetteSlice(HitHudZone.Stomach, 12.48f, 46.00f, 18.79f, 0.50f, 0.00f, 0.20f),
        // left_upper_arm (14 slices)
        new HitHudSilhouetteSlice(HitHudZone.LeftUpperArm, 32.95f, 21.50f, 2.26f, 1.50f, 0.60f, 0.00f),
        new HitHudSilhouetteSlice(HitHudZone.LeftUpperArm, 33.16f, 23.00f, 4.23f, 1.50f, 0.00f, 0.00f),
        new HitHudSilhouetteSlice(HitHudZone.LeftUpperArm, 33.37f, 24.50f, 5.15f, 1.50f, 0.00f, 0.00f),
        new HitHudSilhouetteSlice(HitHudZone.LeftUpperArm, 33.57f, 26.00f, 5.63f, 1.50f, 0.00f, 0.00f),
        new HitHudSilhouetteSlice(HitHudZone.LeftUpperArm, 33.78f, 27.50f, 5.80f, 1.50f, 0.00f, 0.00f),
        new HitHudSilhouetteSlice(HitHudZone.LeftUpperArm, 33.99f, 29.00f, 5.92f, 1.50f, 0.00f, 0.00f),
        new HitHudSilhouetteSlice(HitHudZone.LeftUpperArm, 34.19f, 30.50f, 6.04f, 1.50f, 0.00f, 0.00f),
        new HitHudSilhouetteSlice(HitHudZone.LeftUpperArm, 34.88f, 32.00f, 5.68f, 1.50f, 0.00f, 0.00f),
        new HitHudSilhouetteSlice(HitHudZone.LeftUpperArm, 35.58f, 33.50f, 5.30f, 1.50f, 0.00f, 0.00f),
        new HitHudSilhouetteSlice(HitHudZone.LeftUpperArm, 36.28f, 35.00f, 4.93f, 1.50f, 0.00f, 0.00f),
        new HitHudSilhouetteSlice(HitHudZone.LeftUpperArm, 36.70f, 36.50f, 4.84f, 1.50f, 0.00f, 0.00f),
        new HitHudSilhouetteSlice(HitHudZone.LeftUpperArm, 36.93f, 38.00f, 4.93f, 1.50f, 0.00f, 0.00f),
        new HitHudSilhouetteSlice(HitHudZone.LeftUpperArm, 37.17f, 39.50f, 5.02f, 1.50f, 0.00f, 0.00f),
        new HitHudSilhouetteSlice(HitHudZone.LeftUpperArm, 37.37f, 41.00f, 5.10f, 1.00f, 0.00f, 0.40f),
        // left_forearm (8 slices)
        new HitHudSilhouetteSlice(HitHudZone.LeftForearm, 37.20f, 43.00f, 5.76f, 1.50f, 0.60f, 0.00f),
        new HitHudSilhouetteSlice(HitHudZone.LeftForearm, 37.47f, 44.50f, 5.78f, 1.50f, 0.00f, 0.00f),
        new HitHudSilhouetteSlice(HitHudZone.LeftForearm, 37.74f, 46.00f, 5.75f, 1.50f, 0.00f, 0.00f),
        new HitHudSilhouetteSlice(HitHudZone.LeftForearm, 38.02f, 47.50f, 5.65f, 1.50f, 0.00f, 0.00f),
        new HitHudSilhouetteSlice(HitHudZone.LeftForearm, 38.35f, 49.00f, 5.38f, 3.00f, 0.00f, 0.00f),
        new HitHudSilhouetteSlice(HitHudZone.LeftForearm, 38.48f, 52.00f, 5.01f, 1.50f, 0.00f, 0.00f),
        new HitHudSilhouetteSlice(HitHudZone.LeftForearm, 38.50f, 53.50f, 4.55f, 1.50f, 0.00f, 0.00f),
        new HitHudSilhouetteSlice(HitHudZone.LeftForearm, 38.78f, 55.00f, 3.39f, 1.50f, 0.00f, 0.60f),
        // right_upper_arm (14 slices)
        new HitHudSilhouetteSlice(HitHudZone.RightUpperArm, 8.53f, 21.50f, 2.26f, 1.50f, 0.60f, 0.00f),
        new HitHudSilhouetteSlice(HitHudZone.RightUpperArm, 6.36f, 23.00f, 4.23f, 1.50f, 0.00f, 0.00f),
        new HitHudSilhouetteSlice(HitHudZone.RightUpperArm, 5.23f, 24.50f, 5.15f, 1.50f, 0.00f, 0.00f),
        new HitHudSilhouetteSlice(HitHudZone.RightUpperArm, 4.55f, 26.00f, 5.63f, 1.50f, 0.00f, 0.00f),
        new HitHudSilhouetteSlice(HitHudZone.RightUpperArm, 4.17f, 27.50f, 5.80f, 1.50f, 0.00f, 0.00f),
        new HitHudSilhouetteSlice(HitHudZone.RightUpperArm, 3.84f, 29.00f, 5.92f, 1.50f, 0.00f, 0.00f),
        new HitHudSilhouetteSlice(HitHudZone.RightUpperArm, 3.51f, 30.50f, 6.04f, 1.50f, 0.00f, 0.00f),
        new HitHudSilhouetteSlice(HitHudZone.RightUpperArm, 3.19f, 32.00f, 5.68f, 1.50f, 0.00f, 0.00f),
        new HitHudSilhouetteSlice(HitHudZone.RightUpperArm, 2.86f, 33.50f, 5.30f, 1.50f, 0.00f, 0.00f),
        new HitHudSilhouetteSlice(HitHudZone.RightUpperArm, 2.54f, 35.00f, 4.93f, 1.50f, 0.00f, 0.00f),
        new HitHudSilhouetteSlice(HitHudZone.RightUpperArm, 2.21f, 36.50f, 4.84f, 1.50f, 0.00f, 0.00f),
        new HitHudSilhouetteSlice(HitHudZone.RightUpperArm, 1.88f, 38.00f, 4.93f, 1.50f, 0.00f, 0.00f),
        new HitHudSilhouetteSlice(HitHudZone.RightUpperArm, 1.56f, 39.50f, 5.02f, 1.50f, 0.00f, 0.00f),
        new HitHudSilhouetteSlice(HitHudZone.RightUpperArm, 1.29f, 41.00f, 5.10f, 1.00f, 0.00f, 0.40f),
        // right_forearm (8 slices)
        new HitHudSilhouetteSlice(HitHudZone.RightForearm, 0.79f, 43.00f, 5.76f, 1.50f, 0.60f, 0.00f),
        new HitHudSilhouetteSlice(HitHudZone.RightForearm, 0.50f, 44.50f, 5.78f, 1.50f, 0.00f, 0.00f),
        new HitHudSilhouetteSlice(HitHudZone.RightForearm, 0.25f, 46.00f, 5.75f, 1.50f, 0.00f, 0.00f),
        new HitHudSilhouetteSlice(HitHudZone.RightForearm, 0.08f, 47.50f, 5.65f, 1.50f, 0.00f, 0.00f),
        new HitHudSilhouetteSlice(HitHudZone.RightForearm, 0.02f, 49.00f, 5.38f, 3.00f, 0.00f, 0.00f),
        new HitHudSilhouetteSlice(HitHudZone.RightForearm, 0.26f, 52.00f, 5.01f, 1.50f, 0.00f, 0.00f),
        new HitHudSilhouetteSlice(HitHudZone.RightForearm, 0.70f, 53.50f, 4.55f, 1.50f, 0.00f, 0.00f),
        new HitHudSilhouetteSlice(HitHudZone.RightForearm, 1.59f, 55.00f, 3.39f, 1.50f, 0.00f, 0.60f),
        // left_thigh (7 slices)
        new HitHudSilhouetteSlice(HitHudZone.LeftThigh, 22.74f, 47.50f, 8.70f, 6.00f, 1.20f, 0.00f),
        new HitHudSilhouetteSlice(HitHudZone.LeftThigh, 22.93f, 53.50f, 8.76f, 6.00f, 0.00f, 0.00f),
        new HitHudSilhouetteSlice(HitHudZone.LeftThigh, 23.12f, 59.50f, 8.78f, 6.00f, 0.00f, 0.00f),
        new HitHudSilhouetteSlice(HitHudZone.LeftThigh, 23.29f, 65.50f, 8.42f, 4.50f, 0.00f, 0.00f),
        new HitHudSilhouetteSlice(HitHudZone.LeftThigh, 23.51f, 70.00f, 7.98f, 4.50f, 0.00f, 0.00f),
        new HitHudSilhouetteSlice(HitHudZone.LeftThigh, 23.78f, 74.50f, 7.57f, 3.00f, 0.00f, 0.00f),
        new HitHudSilhouetteSlice(HitHudZone.LeftThigh, 23.98f, 77.50f, 7.32f, 1.50f, 0.00f, 0.60f),
        // left_calf (9 slices)
        new HitHudSilhouetteSlice(HitHudZone.LeftCalf, 24.04f, 80.00f, 7.26f, 6.00f, 1.20f, 0.00f),
        new HitHudSilhouetteSlice(HitHudZone.LeftCalf, 24.27f, 86.00f, 7.00f, 6.00f, 0.00f, 0.00f),
        new HitHudSilhouetteSlice(HitHudZone.LeftCalf, 24.44f, 92.00f, 6.69f, 6.00f, 0.00f, 0.00f),
        new HitHudSilhouetteSlice(HitHudZone.LeftCalf, 24.67f, 98.00f, 6.23f, 6.00f, 0.00f, 0.00f),
        new HitHudSilhouetteSlice(HitHudZone.LeftCalf, 24.88f, 104.00f, 5.79f, 3.00f, 0.00f, 0.00f),
        new HitHudSilhouetteSlice(HitHudZone.LeftCalf, 25.05f, 107.00f, 6.07f, 1.50f, 0.00f, 0.00f),
        new HitHudSilhouetteSlice(HitHudZone.LeftCalf, 25.18f, 108.50f, 6.61f, 1.50f, 0.00f, 0.00f),
        new HitHudSilhouetteSlice(HitHudZone.LeftCalf, 25.46f, 110.00f, 6.67f, 1.50f, 0.00f, 0.00f),
        new HitHudSilhouetteSlice(HitHudZone.LeftCalf, 27.18f, 111.50f, 3.95f, 0.50f, 0.00f, 0.20f),
        // right_thigh (7 slices)
        new HitHudSilhouetteSlice(HitHudZone.RightThigh, 12.31f, 47.50f, 8.70f, 6.00f, 1.20f, 0.00f),
        new HitHudSilhouetteSlice(HitHudZone.RightThigh, 12.06f, 53.50f, 8.76f, 6.00f, 0.00f, 0.00f),
        new HitHudSilhouetteSlice(HitHudZone.RightThigh, 11.85f, 59.50f, 8.78f, 6.00f, 0.00f, 0.00f),
        new HitHudSilhouetteSlice(HitHudZone.RightThigh, 12.04f, 65.50f, 8.42f, 4.50f, 0.00f, 0.00f),
        new HitHudSilhouetteSlice(HitHudZone.RightThigh, 12.26f, 70.00f, 7.98f, 4.50f, 0.00f, 0.00f),
        new HitHudSilhouetteSlice(HitHudZone.RightThigh, 12.40f, 74.50f, 7.57f, 3.00f, 0.00f, 0.00f),
        new HitHudSilhouetteSlice(HitHudZone.RightThigh, 12.45f, 77.50f, 7.32f, 1.50f, 0.00f, 0.60f),
        // right_calf (9 slices)
        new HitHudSilhouetteSlice(HitHudZone.RightCalf, 12.46f, 80.00f, 7.26f, 6.00f, 1.20f, 0.00f),
        new HitHudSilhouetteSlice(HitHudZone.RightCalf, 12.48f, 86.00f, 7.00f, 6.00f, 0.00f, 0.00f),
        new HitHudSilhouetteSlice(HitHudZone.RightCalf, 12.62f, 92.00f, 6.69f, 6.00f, 0.00f, 0.00f),
        new HitHudSilhouetteSlice(HitHudZone.RightCalf, 12.86f, 98.00f, 6.23f, 6.00f, 0.00f, 0.00f),
        new HitHudSilhouetteSlice(HitHudZone.RightCalf, 13.07f, 104.00f, 5.79f, 3.00f, 0.00f, 0.00f),
        new HitHudSilhouetteSlice(HitHudZone.RightCalf, 12.63f, 107.00f, 6.07f, 1.50f, 0.00f, 0.00f),
        new HitHudSilhouetteSlice(HitHudZone.RightCalf, 11.96f, 108.50f, 6.61f, 1.50f, 0.00f, 0.00f),
        new HitHudSilhouetteSlice(HitHudZone.RightCalf, 11.62f, 110.00f, 6.67f, 1.50f, 0.00f, 0.00f),
        new HitHudSilhouetteSlice(HitHudZone.RightCalf, 12.62f, 111.50f, 3.95f, 0.50f, 0.00f, 0.20f),
    };
}
