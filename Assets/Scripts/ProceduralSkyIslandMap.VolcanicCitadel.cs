using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace Shaderwing.Procedural
{
    /// <summary>
    /// Bộ sinh bản đồ & tinh chỉnh vật liệu PBR riêng biệt cho MAP 2: XÍCH VIÊM CỔ THÀNH (Volcanic Obsidian Citadel).
    /// - 7 hòn đảo bazan - hắc diện thạch đa địa tầng (than đen, xám tro, rỉ sắt Hematite) bao quanh hồ dung nham cổ đại.
    /// - Hồ dung nham đa lớp: mảng vỏ xỉ đá nguội nhám thô xen kẽ khe nứt dung nham nóng chảy HDR có kiểm soát (không bóng nhựa, không cháy lóa trắng).
    /// - Đảo Tây Bắc (-64, 62): Đấu Trường Bộ Xương Rồng Khổng Lồ — Lãnh địa của Boss riêng Map 2: Viêm Ma Cổ Đế (Obsidian Magma Overlord).
    /// - Đảo Đông Nam (68, -64): Đài Cổ Ngữ Hắc Diện Thạch — Cổng Quay Về Map 1 (Đảo Anh Đào).
    /// - Đảo Đông Bắc (70, 66): Thánh Địa Pha Lê Băng Xanh — Cổng Hướng Tới Map 3.
    /// </summary>
    public partial class ProceduralSkyIslandMap
    {
        private bool _volcanicMaterialsRefined;

        public bool IsWorldPosInLava(Vector3 worldPos)
        {
            if (mapThemeId != 1 || _voxels == null) return false;
            Vector3 local = worldPos - transform.position;
            int cx = Mathf.RoundToInt(local.x / Mathf.Max(0.01f, cellSizeXZ));
            int cz = Mathf.RoundToInt(local.z / Mathf.Max(0.01f, cellSizeXZ));
            int cy = Mathf.FloorToInt(local.y / Mathf.Max(0.01f, cellSizeY));

            for (int dy = -1; dy <= 1; dy++)
            {
                int gx = cx + gridHalfSize;
                int gy = (cy + dy) - MinY;
                int gz = cz + gridHalfSize;
                BlockType b = GetCell(gx, gy, gz);
                if (b == BlockType.Water || b == BlockType.WaterFoam)
                    return true;
            }
            return false;
        }

        public Vector3 GetMapSpawnPoint()
        {
            if (mapThemeId == 1)
                return transform.position + new Vector3(0f, 8f * cellSizeY, -22f * cellSizeXZ);
            return transform.position + new Vector3(0f, 5f * cellSizeY, -10f * cellSizeXZ);
        }

        public Vector3 GridCellToWorld(float gx, float gy, float gz)
        {
            return transform.position + new Vector3(gx * cellSizeXZ, gy * cellSizeY, gz * cellSizeXZ);
        }

        private void BuildVolcanicCitadelMap2()
        {
            _volcanicMaterialsRefined = false;
            const int lavaY = -4;

            Vector2 centerIsland = new Vector2(0f, 0f);
            Vector2 nwDragonArena = new Vector2(-64f, 62f);    // Đảo Tây Bắc: Đấu Trường Bộ Xương Rồng (Boss Viêm Ma Cổ Đế)
            Vector2 swVolcano = new Vector2(-62f, -60f);       // Đảo Tây Nam: Cao Nguyên Núi Lửa & Khe Dung Nham
            Vector2 sePortalMap1 = new Vector2(62f, -58f);     // Đảo Đông Nam: Đài Đá Cổ & Cổng Về Map 1
            Vector2 nePortalMap3 = new Vector2(64f, 60f);      // Đảo Đông Bắc: Đảo Pha Lê Băng Xanh & Cổng Map 3
            Vector2 northOutpost = new Vector2(0f, 88f);       // Đảo Bắc: Chiến trường Hắc Diện Thạch Bắc
            Vector2 southOutpost = new Vector2(0f, -86f);      // Đảo Nam: Chiến trường Bazan Nam

            // === 1. DỰNG ĐỊA HÌNH 7 HÒN ĐẢO ĐA ĐỊA TẦNG + HỒ DUNG NHAM VỎ NGUỘI XEN KHE NÓNG CHẢY ===
            for (int cx = -gridHalfSize; cx <= gridHalfSize; cx++)
            {
                for (int cz = -gridHalfSize; cz <= gridHalfSize; cz++)
                {
                    int gx = cx + gridHalfSize;
                    int gz = cz + gridHalfSize;
                    _surfaceY[gx, gz] = MinY - 1;

                    Vector2 p = new Vector2(cx, cz);
                    float nEdge = (Mathf.PerlinNoise(cx * 0.055f + 13f, cz * 0.055f + 17f) - 0.5f) * 10f
                                + (Mathf.PerlinNoise(cx * 0.13f + 3f, cz * 0.13f + 7f) - 0.5f) * 4f;
                    float nDetail = Mathf.PerlinNoise(cx * 0.085f + 31f, cz * 0.085f + 47f);
                    float nMacro = Mathf.PerlinNoise(cx * 0.038f + 71f, cz * 0.038f + 89f);

                    float dCenter = Vector2.Distance(p, centerIsland);
                    float dNW = Vector2.Distance(p, nwDragonArena);
                    float dSW = Vector2.Distance(p, swVolcano);
                    float dSE = Vector2.Distance(p, sePortalMap1);
                    float dNE = Vector2.Distance(p, nePortalMap3);
                    float dNorth = Vector2.Distance(p, northOutpost);
                    float dSouth = Vector2.Distance(p, southOutpost);

                    bool onCenter = dCenter <= 44f + nEdge * 0.45f;
                    bool onNW = dNW <= 43f + nEdge * 0.45f;
                    bool onSW = dSW <= 47f + nEdge * 0.55f;
                    bool onSE = dSE <= 41f + nEdge * 0.45f;
                    bool onNE = dNE <= 41f + nEdge * 0.45f;
                    bool onNorth = dNorth <= 34f + nEdge * 0.40f;
                    bool onSouth = dSouth <= 34f + nEdge * 0.40f;

                    bool onAnyLand = onCenter || onNW || onSW || onSE || onNE || onNorth || onSouth;
                    bool inLavaCaldera = !onAnyLand && dCenter <= 122f + nEdge * 0.6f;

                    if (!onAnyLand && !inLavaCaldera) continue;
                    _isInsideIsland[gx, gz] = true;

                    // Hồ dung nham cổ đại: mảng vỏ xỉ đá nguội sẫm xen kẽ các khe dung nham nóng chảy hẹp (0 cảm giác nhựa cam bệt!)
                    if (inLavaCaldera)
                    {
                        float warpX = cx * 0.095f + (Mathf.PerlinNoise(cx * 0.045f + 11f, cz * 0.045f + 23f) - 0.5f) * 3.4f;
                        float warpZ = cz * 0.095f + (Mathf.PerlinNoise(cx * 0.045f + 41f, cz * 0.045f + 59f) - 0.5f) * 3.4f;
                        float ridgeA = Mathf.Abs(Mathf.Sin(warpX * 1.45f + Mathf.Cos(warpZ * 1.25f) * 1.6f));
                        float ridgeB = Mathf.Abs(Mathf.Cos(warpZ * 1.38f - Mathf.Sin(warpX * 1.18f) * 1.5f));
                        float fissureMetric = Mathf.Min(ridgeA, ridgeB);

                        // Vùng chân thác dung nham quanh Đảo Trung Tâm nóng chảy mạnh hơn
                        bool nearLavaFall = (Mathf.Abs(cx) <= 4 && Mathf.Abs(Mathf.Abs(cz) - 34) <= 5)
                                         || (Mathf.Abs(cz) <= 4 && Mathf.Abs(Mathf.Abs(cx) - 34) <= 5);

                        BlockType surfaceLavaBlock;
                        if (nearLavaFall || fissureMetric < 0.095f)
                        {
                            // Khe nứt dung nham nóng chảy vàng-hổ phách hẹp
                            surfaceLavaBlock = BlockType.WaterFoam;
                        }
                        else if (fissureMetric < 0.28f || nDetail < 0.34f)
                        {
                            // Lớp nham thạch bán nguội đỏ than âm ỉ
                            surfaceLavaBlock = BlockType.Water;
                        }
                        else
                        {
                            // Mảng vỏ xỉ bazan/hắc diện nguội trôi trên mặt hồ dung nham
                            surfaceLavaBlock = nMacro > 0.55f ? BlockType.StoneDark : BlockType.GrassDark;
                        }

                        SetCell(cx, lavaY, cz, surfaceLavaBlock);
                        // Đặt lớp Water ngay dưới lavaY - 1 để IsWorldPosInLava() luôn nhận diện chính xác 100% toàn hồ!
                        SetCell(cx, lavaY - 1, cz, BlockType.Water);
                        SetCell(cx, lavaY - 2, cz, BlockType.StoneDark);
                        _surfaceY[gx, gz] = lavaY;
                        continue;
                    }

                    int surfY = 5;
                    BlockType topMat = BlockType.StoneDark;
                    BlockType subMat = BlockType.RedMesaDark;

                    if (onCenter)
                    {
                        float dFort = Vector2.Distance(p, new Vector2(0f, 8f));
                        if (dFort <= 14f) surfY = 9;
                        else if (dFort <= 21f) surfY = 7;
                        else surfY = 5;

                        bool ringTrim = Mathf.Abs(dCenter - 29f) < 1.15f || Mathf.Abs(dFort - 14f) < 1.05f;
                        if (ringTrim)
                            topMat = BlockType.RedMesaDark;
                        else if ((Mathf.Abs(cx) + Mathf.Abs(cz)) % 5 == 0)
                            topMat = BlockType.Stone;
                        else if (nDetail > 0.68f)
                            topMat = BlockType.GrassDark; // Mạch hắc diện thạch cắt cạnh
                        else
                            topMat = BlockType.StoneDark;

                        subMat = BlockType.StoneDark;
                    }
                    else if (onNW)
                    {
                        // Đảo Tây Bắc: Đấu Trường Bộ Xương Rồng — Sàn chiến đấu rộng phẳng cho Boss Viêm Ma Cổ Đế
                        surfY = dNW <= 27f ? 7 : (dNW <= 32f ? 8 : 6);
                        bool outerRuneRing = Mathf.Abs(dNW - 22.5f) < 1.05f;
                        bool innerRuneRing = Mathf.Abs(dNW - 12.5f) < 0.95f;
                        bool crossVein = dNW < 22f && (Mathf.Abs(cx - nwDragonArena.x) <= 1f || Mathf.Abs(cz - nwDragonArena.y) <= 1f);

                        if (outerRuneRing || innerRuneRing)
                            topMat = BlockType.RedMesa;
                        else if (crossVein)
                            topMat = BlockType.RedMesaDark;
                        else if (nDetail > 0.64f)
                            topMat = BlockType.GrassDark; // Đá Hắc Diện Thạch sắc gọn
                        else if (nDetail > 0.36f)
                            topMat = BlockType.Grass;     // Đá tro xám than
                        else
                            topMat = BlockType.StoneDark;

                        subMat = BlockType.RedMesaDark;
                    }
                    else if (onSW)
                    {
                        Vector2 peakPos = new Vector2(-84f, -80f);
                        float dPeak = Vector2.Distance(p, peakPos);
                        if (dPeak < 14f)
                        {
                            int coneH = Mathf.RoundToInt(Mathf.Lerp(26f, 9f, dPeak / 14f));
                            surfY = dPeak < 3.6f ? 18 : coneH;
                            topMat = dPeak < 2.2f
                                ? BlockType.WaterFoam
                                : (dPeak < 3.6f ? BlockType.Water : (coneH > 19 ? BlockType.GrassDark : (coneH % 3 == 0 ? BlockType.RedMesaDark : BlockType.StoneDark)));
                        }
                        else
                        {
                            float lavaCrack = Mathf.Abs((cx - swVolcano.x) - (cz - swVolcano.y) * 0.75f + Mathf.Sin(cz * 0.14f) * 3.5f);
                            if (lavaCrack < 2.1f && dSW < 34f && dPeak >= 14f)
                            {
                                surfY = 4;
                                topMat = lavaCrack < 0.75f ? BlockType.WaterFoam : BlockType.Water;
                            }
                            else
                            {
                                surfY = dSW < 22f ? 6 : 5;
                                topMat = nDetail > 0.72f ? BlockType.RedMesa
                                       : (nDetail > 0.50f ? BlockType.GrassLight
                                       : (nDetail > 0.28f ? BlockType.Grass : BlockType.StoneDark));
                            }
                        }
                        subMat = BlockType.RedMesaDark;
                    }
                    else if (onSE)
                    {
                        // Đảo Đông Nam: Đài Cổ Ngữ Hắc Diện Thạch & Cổng Quay Về Map 1 (68, -64)
                        float dPortal = Vector2.Distance(p, new Vector2(68f, -64f));
                        surfY = dPortal <= 11f ? 8 : (dPortal <= 17f ? 7 : 6);
                        bool sacredOuter = Mathf.Abs(dPortal - 10.5f) < 1.0f;
                        bool sacredInner = Mathf.Abs(dPortal - 5.5f) < 0.85f;
                        if (sacredOuter || sacredInner)
                            topMat = BlockType.StoneLight;
                        else if (dPortal <= 10.5f)
                            topMat = ((cx + cz) & 1) == 0 ? BlockType.GrassDark : BlockType.StoneDark;
                        else
                            topMat = nDetail > 0.56f ? BlockType.Stone : BlockType.StoneDark;
                        subMat = BlockType.StoneDark;
                    }
                    else if (onNE)
                    {
                        float dPortal3 = Vector2.Distance(p, new Vector2(70f, 66f));
                        surfY = dPortal3 <= 11f ? 8 : (dPortal3 <= 18f ? 7 : 6);
                        topMat = (dPortal3 <= 24f || nDetail > 0.38f) ? BlockType.Snow : BlockType.StoneLight;
                        subMat = BlockType.Stone;
                    }
                    else
                    {
                        float dSub = onNorth ? dNorth : dSouth;
                        surfY = dSub <= 18f ? 6 : 5;
                        topMat = nDetail > 0.68f ? BlockType.RedMesaDark
                               : (nDetail > 0.42f ? BlockType.Grass
                               : (nDetail > 0.22f ? BlockType.GrassDark : BlockType.StoneDark));
                        subMat = BlockType.StoneDark;
                    }

                    float edgeDist = onCenter ? (44f - dCenter)
                                   : onNW ? (43f - dNW)
                                   : onSW ? (47f - dSW)
                                   : onSE ? (41f - dSE)
                                   : onNE ? (41f - dNE)
                                   : onNorth ? (34f - dNorth)
                                   : (34f - dSouth);
                    int bottomY = Mathf.Clamp(lavaY - 2 - Mathf.RoundToInt(Mathf.Clamp01(edgeDist / 22f) * 14f + nDetail * 4f), MinY + 1, surfY - 2);

                    // Vách đá đa địa tầng: xen kẽ đá bazan than đen, vỉa quặng rỉ sắt và đá tro xám tự nhiên
                    for (int y = bottomY; y <= surfY; y++)
                    {
                        BlockType b;
                        if (y == surfY)
                        {
                            b = topMat;
                        }
                        else if (y >= surfY - 2)
                        {
                            b = subMat;
                        }
                        else
                        {
                            int strataBand = Mathf.Abs(y + Mathf.RoundToInt(nMacro * 4f)) % 7;
                            b = strataBand == 0 ? BlockType.RedMesaDark
                              : (strataBand == 3 ? BlockType.Stone : BlockType.StoneDark);
                        }
                        SetCell(cx, y, cz, b);
                    }
                    _surfaceY[gx, gz] = surfY;
                }
            }

            // === 2. DỰNG 6 ĐẠI ĐẠO CẦU VÒM ĐÁ RỘNG RÃI (NGANG 28-32m) & THÀNH CHẮN CAO LIỀN MẠCH ===
            BuildVolcanicChainBridge(new Vector2(-24f, 24f), new Vector2(-42f, 40f), 6, 7);   // Trung Tâm <-> Đảo Xương Rồng (Tây Bắc)
            BuildVolcanicChainBridge(new Vector2(-24f, -24f), new Vector2(-38f, -38f), 6, 7); // Trung Tâm <-> Đảo Núi Lửa (Tây Nam)
            BuildVolcanicChainBridge(new Vector2(24f, -24f), new Vector2(40f, -38f), 6, 7);   // Trung Tâm <-> Đảo Cổng Map 1 (Đông Nam)
            BuildVolcanicChainBridge(new Vector2(24f, 24f), new Vector2(42f, 40f), 6, 7);     // Trung Tâm <-> Đảo Cổng Map 3 (Đông Bắc)
            BuildVolcanicChainBridge(new Vector2(0f, 34f), new Vector2(0f, 62f), 6, 6);       // Trung Tâm <-> Đảo Chiến Trường Bắc
            BuildVolcanicChainBridge(new Vector2(0f, -34f), new Vector2(0f, -60f), 6, 6);     // Trung Tâm <-> Đảo Chiến Trường Nam

            // === 3. DỰNG PHÁO ĐÀI HẮC DIỆN THẠCH TRUNG TÂM + THÁC DUNG NHAM ===
            BuildVolcanicCentralCitadel(0, 8, 9);
            BuildVolcanicLavaFalls();

            // === 4. DỰNG ĐẤU TRƯỜNG BỘ XƯƠNG RỒNG KHỔNG LỒ (ĐẢO TÂY BẮC — LÃNH ĐỊA VIÊM MA CỔ ĐẾ) ===
            BuildDragonSkeletonArena((int)nwDragonArena.x, (int)nwDragonArena.y, 7);

            // === 5. DỰNG THÁNH ĐỊA ĐÀI CỔ NGỮ ĐÔNG NAM (CỔNG VỀ MAP 1) & ĐÔNG BẮC (CỔNG MAP 3) ===
            BuildSouthEastReturnSanctuary(68, -64, 8);
            BuildFrostCrystalSanctuary((int)nePortalMap3.x, (int)nePortalMap3.y, 7);

            // === 6. DỰNG CỘT BAZAN, MŨI HẮC DIỆN THẠCH & LÒ LỬA RẢI KHẮP MAP 2 ===
            BuildVolcanicLandmarksAndSpires();

#if UNITY_EDITOR
            if (!Application.isPlaying)
            {
                UnityEditor.EditorApplication.delayCall += () =>
                {
                    if (this != null && mapThemeId == 1)
                        ApplyVolcanicMap2MaterialAndAtmosphereRefinement();
                };
            }
#endif
        }

        /// <summary>
        /// Tinh chỉnh chuyên sâu hệ vật liệu PBR Voxel & ánh sáng khí quyển cho Map 2 (Chống Bóng Nhựa 100%):
        /// - Tắt phản xạ gương nước (_IsWater = 0) trên hồ dung nham để khử hoàn toàn lớp bóng nhựa hồng/cam.
        /// - Phân tách rõ: đá Bazan nhám thô (Smoothness 0.05-0.09), Rỉ Sắt Hematite, Hắc Diện Thạch vát sắc (Smoothness 0.44),
        ///   vỏ nham thạch nguội sẫm và khe dung nham HDR có kiểm soát (không cháy lóa trắng).
        /// - Ẩn hạt hoa anh đào Map 1 và bố trí lại các đèn ấm đúng địa danh núi lửa Map 2.
        /// </summary>
        public void ApplyVolcanicMap2MaterialAndAtmosphereRefinement()
        {
            if (mapThemeId != 1 || _sharedMats == null) return;

            // 1. Tinh chỉnh PBR trên toàn bộ Material Voxel của Map 2 (Sáng rõ sắc khối khoáng thạch dưới nắng vàng, 0 tối mù, 0 bóng nhựa)
            if (_sharedMats.TryGetValue(BlockType.StoneDark, out Material basaltDark) && basaltDark != null)
            {
                SetVolcanicBlockProps(basaltDark, new Color(0.220f, 0.205f, 0.235f), 0.0f, 0.09f, 0.26f, 2.4f, 0.90f, 0.22f, 0.08f, null);
            }
            if (_sharedMats.TryGetValue(BlockType.Stone, out Material basaltAsh) && basaltAsh != null)
            {
                SetVolcanicBlockProps(basaltAsh, new Color(0.380f, 0.350f, 0.355f), 0.0f, 0.10f, 0.24f, 2.3f, 0.85f, 0.20f, 0.08f, null);
            }
            if (_sharedMats.TryGetValue(BlockType.StoneLight, out Material pumiceTuff) && pumiceTuff != null)
            {
                SetVolcanicBlockProps(pumiceTuff, new Color(0.560f, 0.510f, 0.475f), 0.0f, 0.11f, 0.22f, 2.4f, 0.78f, 0.18f, 0.07f, null);
            }
            if (_sharedMats.TryGetValue(BlockType.GrassDark, out Material obsidianFacet) && obsidianFacet != null)
            {
                SetVolcanicBlockProps(obsidianFacet, new Color(0.165f, 0.160f, 0.215f), 3.0f, 0.40f, 0.16f, 2.0f, 0.62f, 0.26f, 0.16f, null);
            }
            if (_sharedMats.TryGetValue(BlockType.Grass, out Material ashSoil) && ashSoil != null)
            {
                SetVolcanicBlockProps(ashSoil, new Color(0.335f, 0.295f, 0.280f), 0.0f, 0.07f, 0.25f, 2.6f, 0.80f, 0.18f, 0.06f, null);
            }
            if (_sharedMats.TryGetValue(BlockType.GrassLight, out Material oxidizedAsh) && oxidizedAsh != null)
            {
                SetVolcanicBlockProps(oxidizedAsh, new Color(0.455f, 0.330f, 0.275f), 0.0f, 0.08f, 0.24f, 2.5f, 0.82f, 0.19f, 0.07f, null);
            }
            if (_sharedMats.TryGetValue(BlockType.RedMesa, out Material ironRust) && ironRust != null)
            {
                SetVolcanicBlockProps(ironRust, new Color(0.640f, 0.285f, 0.185f), 0.0f, 0.08f, 0.26f, 2.2f, 0.86f, 0.20f, 0.07f, null);
            }
            if (_sharedMats.TryGetValue(BlockType.RedMesaDark, out Material roastedSlag) && roastedSlag != null)
            {
                SetVolcanicBlockProps(roastedSlag, new Color(0.410f, 0.185f, 0.145f), 0.0f, 0.07f, 0.27f, 2.2f, 0.88f, 0.21f, 0.06f, null);
            }
            if (_sharedMats.TryGetValue(BlockType.Sand, out Material ancientBone) && ancientBone != null)
            {
                SetVolcanicBlockProps(ancientBone, new Color(0.840f, 0.785f, 0.690f), 0.0f, 0.10f, 0.22f, 2.8f, 0.72f, 0.20f, 0.08f, null);
            }
            if (_sharedMats.TryGetValue(BlockType.Water, out Material semiCooledMagma) && semiCooledMagma != null)
            {
                SetPropIfPresent(semiCooledMagma, "_IsWater", 0.0f);
                SetVolcanicBlockProps(
                    semiCooledMagma,
                    new Color(0.320f, 0.115f, 0.078f),
                    0.0f, 0.12f, 0.28f, 1.8f, 0.88f, 0.22f, 0.05f,
                    new Color(0.82f, 0.22f, 0.04f));
            }
            if (_sharedMats.TryGetValue(BlockType.WaterFoam, out Material moltenVein) && moltenVein != null)
            {
                SetPropIfPresent(moltenVein, "_IsWater", 0.0f);
                SetVolcanicBlockProps(
                    moltenVein,
                    new Color(0.960f, 0.420f, 0.095f),
                    0.0f, 0.18f, 0.24f, 1.9f, 0.68f, 0.16f, 0.05f,
                    new Color(2.15f, 0.78f, 0.14f));
            }
            if (_sharedMats.TryGetValue(BlockType.CaveFireGlow, out Material brazierGlow) && brazierGlow != null)
            {
                SetVolcanicBlockProps(
                    brazierGlow,
                    new Color(0.92f, 0.38f, 0.08f),
                    4.0f, 0.06f, 0.14f, 2.2f, 0.25f, 0.10f, 0.0f,
                    new Color(2.05f, 0.68f, 0.10f));
            }

            // 2. Dọn hiệu ứng cánh hoa Anh Đào của Map 1 & căn lại đèn ấm đúng kiến trúc Map 2 (0 phát sinh thêm đèn mới!)
            if (_containerTransform != null)
            {
                Transform sakuraVfx = _containerTransform.Find("SakuraPetalsVFX");
                if (sakuraVfx != null && sakuraVfx.gameObject.activeSelf)
                    sakuraVfx.gameObject.SetActive(false);

                Transform lanterns = _containerTransform.Find("FloatingSkyLanterns");
                if (lanterns != null && lanterns.gameObject.activeSelf)
                    lanterns.gameObject.SetActive(false);

                RepositionVolcanicLandmarkLights();
            }

            // 3. Cân chỉnh Exposure, Color Grading & Vignette cho Map 2 sáng rõ, tươi nét, không tối viền màn hình
            if (_runtimePostProfile != null)
            {
                if (_runtimePostProfile.TryGet(out Bloom bloom) && bloom != null)
                {
                    bloom.threshold.Override(1.32f);
                    bloom.intensity.Override(0.32f);
                    bloom.scatter.Override(0.50f);
                }
                if (_runtimePostProfile.TryGet(out Vignette vig) && vig != null)
                {
                    vig.intensity.Override(0.08f);
                }
            }
            if (_postColorAdj != null)
            {
                _postColorAdj.postExposure.Override(0.28f);
                _postColorAdj.contrast.Override(14f);
                _postColorAdj.saturation.Override(6f);
            }

            _volcanicMaterialsRefined = true;
        }

        public bool IsVolcanicMaterialsRefined => _volcanicMaterialsRefined;

        private void SetVolcanicBlockProps(
            Material mat,
            Color baseCol,
            float matStyle,
            float smoothness,
            float grainStrength,
            float grainScale,
            float bumpStrength,
            float edgeDarken,
            float rimStrength,
            Color? emissionCol)
        {
            mat.color = baseCol;
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", baseCol);
            SetPropIfPresent(mat, "_MaterialStyle", matStyle);
            SetPropIfPresent(mat, "_Smoothness", smoothness);
            SetPropIfPresent(mat, "_GrainStrength", grainStrength);
            SetPropIfPresent(mat, "_GrainScale", grainScale);
            SetPropIfPresent(mat, "_BumpStrength", bumpStrength);
            SetPropIfPresent(mat, "_EdgeDarken", edgeDarken);
            SetPropIfPresent(mat, "_RimStrength", rimStrength);

            if (mat.HasProperty("_EmissionColor"))
            {
                if (emissionCol.HasValue)
                {
                    mat.EnableKeyword("_EMISSION");
                    mat.SetColor("_EmissionColor", emissionCol.Value);
                }
                else
                {
                    mat.SetColor("_EmissionColor", Color.black);
                }
            }
        }

        private void RepositionVolcanicLandmarkLights()
        {
            if (_warmSceneLights == null || _warmSceneLights.Count == 0) return;

            // Tái sử dụng đúng 7 đèn có sẵn của bản đồ, đặt vào 7 cột mốc kiến trúc thực của Map 2
            Vector3[] positions =
            {
                new Vector3(0f, 15f * cellSizeY, 8f * cellSizeXZ),         // 0: Pháo Đài Hắc Diện Thạch Trung Tâm
                new Vector3(-64f * cellSizeXZ, 14f * cellSizeY, 62f * cellSizeXZ), // 1: Đấu Trường Bộ Xương Rồng (Boss Viêm Ma Cổ Đế)
                new Vector3(-84f * cellSizeXZ, 24f * cellSizeY, -80f * cellSizeXZ),// 2: Miệng Núi Lửa Tây Nam
                new Vector3(68f * cellSizeXZ, 13f * cellSizeY, -64f * cellSizeXZ), // 3: Cổng Cổ Ngữ Về Map 1 (Đông Nam)
                new Vector3(70f * cellSizeXZ, 13f * cellSizeY, 66f * cellSizeXZ),  // 4: Thánh Địa Băng Tinh (Đông Bắc)
                new Vector3(0f, 11f * cellSizeY, -18f * cellSizeXZ),       // 5: Quảng Trường NPC Trung Tâm
                new Vector3(0f, 12f * cellSizeY, 88f * cellSizeXZ)         // 6: Chiến Trường Hắc Diện Bắc
            };

            Color[] colors =
            {
                new Color(1.00f, 0.56f, 0.22f),
                new Color(0.96f, 0.44f, 0.16f),
                new Color(1.00f, 0.42f, 0.12f),
                new Color(0.42f, 0.92f, 0.84f), // Ánh xanh ngọc dịu quanh Cổng Cổ Ngữ về Đảo Anh Đào
                new Color(0.38f, 0.84f, 1.00f),
                new Color(1.00f, 0.68f, 0.34f),
                new Color(0.94f, 0.48f, 0.18f)
            };

            float[] ranges = { 58f, 68f, 64f, 44f, 54f, 42f, 48f };
            float[] baseIntensities = { 68f, 78f, 74f, 52f, 65f, 46f, 52f };

            int count = Mathf.Min(_warmSceneLights.Count, positions.Length);
            for (int i = 0; i < count; i++)
            {
                Light l = _warmSceneLights[i];
                if (l == null) continue;
                l.transform.localPosition = positions[i];
                l.color = colors[i];
                l.range = ranges[i];
                if (i < _warmSceneBaseIntensities.Count)
                    _warmSceneBaseIntensities[i] = baseIntensities[i];
                l.intensity = baseIntensities[i];
            }
        }

        private void BuildVolcanicChainBridge(Vector2 startGrid, Vector2 endGrid, int deckY, int halfWidth)
        {
            Vector2 delta = endGrid - startGrid;
            float dist = delta.magnitude;
            if (dist < 1f) return;

            Vector2 dir = delta / dist;
            Vector2 perp = new Vector2(-dir.y, dir.x);
            int steps = Mathf.CeilToInt(dist * 2.4f);
            int innerHalf = Mathf.Max(2, halfWidth - 1);

            for (int i = 0; i <= steps; i++)
            {
                float t = (float)i / steps;
                Vector2 center = Vector2.Lerp(startGrid, endGrid, t);
                int archLift = Mathf.RoundToInt(Mathf.Sin(t * Mathf.PI) * 2.0f);
                int yDeck = deckY + archLift;

                for (int w = -halfWidth; w <= halfWidth; w++)
                {
                    Vector2 cellPos = center + perp * w;
                    int cx = Mathf.RoundToInt(cellPos.x);
                    int cz = Mathf.RoundToInt(cellPos.y);
                    int gx = cx + gridHalfSize;
                    int gz = cz + gridHalfSize;
                    if (gx < 0 || gx >= _sizeX || gz < 0 || gz >= _sizeZ) continue;

                    bool isWallBand = Mathf.Abs(w) == halfWidth;
                    bool isCurb = Mathf.Abs(w) == innerHalf;
                    BlockType deckMat = isWallBand
                        ? BlockType.GrassDark
                        : (isCurb ? BlockType.Stone : ((i % 4 == 0) ? BlockType.StoneDark : BlockType.RedMesaDark));

                    SetCell(cx, yDeck, cz, deckMat);
                    SetCell(cx, yDeck - 1, cz, BlockType.StoneDark);
                    SetCell(cx, yDeck - 2, cz, BlockType.StoneDark);
                    if (isWallBand || w == 0)
                        SetCell(cx, yDeck - 3, cz, BlockType.StoneDark);

                    if (!isWallBand)
                    {
                        for (int clearY = yDeck + 1; clearY <= yDeck + 6; clearY++)
                            SetCell(cx, clearY, cz, BlockType.Air);
                    }

                    _surfaceY[gx, gz] = Mathf.Max(_surfaceY[gx, gz], yDeck);
                    _isInsideIsland[gx, gz] = true;
                }
            }

            for (int i = 0; i <= steps; i++)
            {
                float t = (float)i / steps;
                Vector2 center = Vector2.Lerp(startGrid, endGrid, t);
                int archLift = Mathf.RoundToInt(Mathf.Sin(t * Mathf.PI) * 2.0f);
                int yDeck = deckY + archLift;
                bool isPillarStep = (i % 10 == 0);
                bool isSupportPier = (i == steps / 4 || i == steps / 2 || i == (steps * 3) / 4);

                for (int side = -1; side <= 1; side += 2)
                {
                    Vector2 edgePos = center + perp * (side * halfWidth);
                    int cx = Mathf.RoundToInt(edgePos.x);
                    int cz = Mathf.RoundToInt(edgePos.y);
                    int gx = cx + gridHalfSize;
                    int gz = cz + gridHalfSize;
                    if (gx < 0 || gx >= _sizeX || gz < 0 || gz >= _sizeZ) continue;

                    SetCell(cx, yDeck + 1, cz, BlockType.StoneDark);
                    SetCell(cx, yDeck + 2, cz, (i % 3 == 0) ? BlockType.GrassDark : BlockType.Stone);

                    Vector2 outerPos = center + perp * (side * (halfWidth + 1));
                    int ox = Mathf.RoundToInt(outerPos.x);
                    int oz = Mathf.RoundToInt(outerPos.y);
                    int ogx = ox + gridHalfSize;
                    int ogz = oz + gridHalfSize;
                    if (ogx >= 0 && ogx < _sizeX && ogz >= 0 && ogz < _sizeZ)
                    {
                        SetCell(ox, yDeck, oz, BlockType.StoneDark);
                        SetCell(ox, yDeck - 1, oz, BlockType.StoneDark);
                        SetCell(ox, yDeck + 1, oz, BlockType.StoneDark);
                    }

                    if (isPillarStep)
                    {
                        SetCell(cx, yDeck + 3, cz, BlockType.GrassDark);
                        SetCell(cx, yDeck + 4, cz, BlockType.CaveFireGlow);
                    }

                    if (isSupportPier)
                    {
                        for (int py = -7; py < yDeck; py++)
                        {
                            SetCell(cx, py, cz, BlockType.StoneDark);
                            if (ogx >= 0 && ogx < _sizeX && ogz >= 0 && ogz < _sizeZ)
                                SetCell(ox, py, oz, BlockType.StoneDark);
                        }
                    }
                }
            }
        }

        private void BuildVolcanicCentralCitadel(int cx0, int cz0, int baseY)
        {
            const int halfW = 10;
            const int halfD = 9;
            const int wallH = 10;

            for (int dx = -halfW; dx <= halfW; dx++)
            {
                for (int dz = -halfD; dz <= halfD; dz++)
                {
                    bool onWallX = Mathf.Abs(dx) == halfW;
                    bool onWallZ = Mathf.Abs(dz) == halfD;
                    if (!onWallX && !onWallZ)
                    {
                        BlockType floorMat = Mathf.Abs(dx) <= 1
                            ? BlockType.RedMesaDark
                            : (((dx + dz) & 1) == 0 ? BlockType.StoneDark : BlockType.GrassDark);
                        SetCell(cx0 + dx, baseY, cz0 + dz, floorMat);
                        continue;
                    }

                    bool isGateOpening = onWallZ && Mathf.Abs(dx) <= 2;
                    for (int h = 1; h <= wallH; h++)
                    {
                        if (isGateOpening && h <= 6) continue;
                        bool isBattlement = h == wallH && ((dx + dz) % 2 == 0);
                        if (h == wallH && !isBattlement) continue;

                        bool isFireStrip = (h == 4 || h == 7) && (Mathf.Abs(dx) == 4 || Mathf.Abs(dz) == 4);
                        BlockType mat = isFireStrip ? BlockType.CaveFireGlow
                                      : (h == 1 || h == wallH - 1 ? BlockType.RedMesaDark
                                      : (h % 3 == 0 ? BlockType.GrassDark : BlockType.StoneDark));
                        SetCell(cx0 + dx, baseY + h, cz0 + dz, mat);
                    }
                }
            }

            int[] signs = { -1, 1 };
            for (int sx = 0; sx < 2; sx++)
            {
                for (int sz = 0; sz < 2; sz++)
                {
                    int tx = cx0 + signs[sx] * halfW;
                    int tz = cz0 + signs[sz] * halfD;
                    BuildObsidianSpireTower(tx, tz, baseY, 3, 18);
                }
            }

            BuildObsidianSpireTower(cx0, cz0 + 2, baseY, 4, 28);

            for (int s = -1; s <= 1; s += 2)
            {
                int bx = cx0 + s * 5;
                int bz = cz0 - halfD - 4;
                SetCell(bx, baseY - 1, bz, BlockType.StoneDark);
                SetCell(bx, baseY, bz, BlockType.GrassDark);
                SetCell(bx, baseY + 1, bz, BlockType.RedMesaDark);
                SetCell(bx, baseY + 2, bz, BlockType.CaveFireGlow);
            }
        }

        private void BuildObsidianSpireTower(int tx, int tz, int baseY, int radius, int height)
        {
            for (int h = 1; h <= height; h++)
            {
                int r = h > height - 5 ? Mathf.Max(1, radius - 2) : (h > height - 10 ? Mathf.Max(1, radius - 1) : radius);
                for (int dx = -r; dx <= r; dx++)
                {
                    for (int dz = -r; dz <= r; dz++)
                    {
                        bool onShell = Mathf.Abs(dx) == r || Mathf.Abs(dz) == r;
                        if (!onShell && h < height - 1) continue;

                        bool isCornerEdge = Mathf.Abs(dx) == r && Mathf.Abs(dz) == r;
                        bool isGlowWindow = (h % 6 == 0 || h == height - 2) && (dx == 0 || dz == 0);
                        BlockType mat = isGlowWindow ? BlockType.CaveFireGlow
                                      : (isCornerEdge ? BlockType.GrassDark
                                      : (h % 6 == 1 ? BlockType.RedMesaDark : BlockType.StoneDark));
                        SetCell(tx + dx, baseY + h, tz + dz, mat);
                    }
                }
            }
            SetCell(tx, baseY + height + 1, tz, BlockType.GrassDark);
            SetCell(tx, baseY + height + 2, tz, BlockType.CaveFireGlow);
        }

        private void BuildVolcanicLavaFalls()
        {
            Vector2Int[] fallStarts =
            {
                new Vector2Int(0, -33),
                new Vector2Int(33, 0),
                new Vector2Int(-33, 0),
                new Vector2Int(0, 33)
            };

            for (int i = 0; i < fallStarts.Length; i++)
            {
                int fx = fallStarts[i].x;
                int fz = fallStarts[i].y;
                for (int y = -4; y <= 5; y++)
                {
                    BlockType lava = (y % 2 == 0) ? BlockType.WaterFoam : BlockType.Water;
                    SetCell(fx, y, fz, lava);
                    if (Mathf.Abs(fx) > Mathf.Abs(fz))
                    {
                        SetCell(fx, y, fz - 1, BlockType.Water);
                        SetCell(fx, y, fz + 1, BlockType.Water);
                        SetCell(fx, y, fz - 2, BlockType.GrassDark);
                        SetCell(fx, y, fz + 2, BlockType.GrassDark);
                    }
                    else
                    {
                        SetCell(fx - 1, y, fz, BlockType.Water);
                        SetCell(fx + 1, y, fz, BlockType.Water);
                        SetCell(fx - 2, y, fz, BlockType.GrassDark);
                        SetCell(fx + 2, y, fz, BlockType.GrassDark);
                    }
                }
            }
        }

        private void BuildDragonSkeletonArena(int cx0, int cz0, int baseY)
        {
            // 1. Hai hàng Xương Sườn Rồng Cổ Đại uốn cong tạo vòm Đấu Trường bao quanh sân phẳng
            const int ribPairs = 7;
            for (int i = 0; i < ribPairs; i++)
            {
                float angle = Mathf.Lerp(-125f, 125f, i / (float)(ribPairs - 1)) * Mathf.Deg2Rad;
                float baseAng = angle + 135f * Mathf.Deg2Rad;
                float rOuter = 23f;
                int rx = cx0 + Mathf.RoundToInt(Mathf.Cos(baseAng) * rOuter);
                int rz = cz0 + Mathf.RoundToInt(Mathf.Sin(baseAng) * rOuter);

                // Chân bệ đá hắc diện thạch đỡ gốc xương sườn
                SetCell(rx, baseY + 1, rz, BlockType.GrassDark);
                SetCell(rx, baseY + 2, rz, BlockType.StoneDark);

                Vector2 inward = new Vector2(-Mathf.Cos(baseAng), -Mathf.Sin(baseAng));
                for (int step = 2; step <= 14; step++)
                {
                    float t = step / 14f;
                    float curveIn = Mathf.Pow(t, 1.55f) * 7.5f;
                    int bx = rx + Mathf.RoundToInt(inward.x * curveIn);
                    int bz = rz + Mathf.RoundToInt(inward.y * curveIn);
                    int by = baseY + step;
                    SetCell(bx, by, bz, BlockType.Sand);
                    if (step < 11)
                        SetCell(bx + (inward.x >= 0 ? 1 : -1), by, bz, BlockType.Sand);
                }
            }

            // 2. Đầu Sọ Rồng Khổng Lồ & Ngai Đá Hắc Diện của Viêm Ma Cổ Đế ở rìa Tây Bắc Đấu Trường
            int skullX = cx0 - 16;
            int skullZ = cz0 + 16;
            for (int dx = -5; dx <= 5; dx++)
            {
                for (int dz = -5; dz <= 5; dz++)
                {
                    // Bệ đá Hắc Diện Thạch đỡ dưới sọ rồng
                    if (dx * dx + dz * dz <= 28)
                        SetCell(skullX + dx, baseY + 1, skullZ + dz, BlockType.GrassDark);

                    for (int dy = 2; dy <= 8; dy++)
                    {
                        float dist = Mathf.Sqrt(dx * dx * 1.2f + dz * dz * 0.7f);
                        if (dist > 4.6f) continue;
                        bool isEye = dy >= 5 && dy <= 6 && Mathf.Abs(dx) == 2 && dz == -2;
                        if (isEye)
                        {
                            SetCell(skullX + dx, baseY + dy, skullZ + dz, BlockType.CaveFireGlow);
                            continue;
                        }
                        if (dy <= 3 && Mathf.Abs(dx) <= 2 && dz < 0) continue;
                        SetCell(skullX + dx, baseY + dy, skullZ + dz, BlockType.Sand);
                    }
                }
            }

            for (int h = 0; h < 7; h++)
            {
                SetCell(skullX - 3 - h / 2, baseY + 8 + h, skullZ + 3 + h / 2, BlockType.Sand);
                SetCell(skullX + 3 + h / 2, baseY + 8 + h, skullZ + 3 + h / 2, BlockType.Sand);
            }

            // 3. 8 Trụ Hắc Diện Thạch khảm Lõi Dung Nham bao quanh vòng ngoài Đấu Trường (r = 26)
            for (int i = 0; i < 8; i++)
            {
                float ang = (i * 45f + 22.5f) * Mathf.Deg2Rad;
                int px = cx0 + Mathf.RoundToInt(Mathf.Cos(ang) * 26f);
                int pz = cz0 + Mathf.RoundToInt(Mathf.Sin(ang) * 26f);
                int pillarH = 8 + (i % 2) * 3;
                for (int y = 1; y <= pillarH; y++)
                {
                    BlockType coreMat = (y == pillarH || y == pillarH - 3) ? BlockType.CaveFireGlow : BlockType.GrassDark;
                    SetCell(px, baseY + y, pz, coreMat);
                    if (y <= 4)
                    {
                        SetCell(px + 1, baseY + y, pz, BlockType.StoneDark);
                        SetCell(px - 1, baseY + y, pz, BlockType.StoneDark);
                        SetCell(px, baseY + y, pz + 1, BlockType.RedMesaDark);
                    }
                }
            }
        }

        private void BuildSouthEastReturnSanctuary(int cx0, int cz0, int baseY)
        {
            // Dọn thoáng hoàn toàn mặt sân r <= 8 quanh Cổng Cổ Ngữ (68, -64) & dựng 6 cột đá cổ bazan-obsidian ở vòng ngoài r = 12
            for (int dx = -7; dx <= 7; dx++)
            {
                for (int dz = -7; dz <= 7; dz++)
                {
                    if (dx * dx + dz * dz > 52) continue;
                    for (int clearY = baseY + 1; clearY <= baseY + 8; clearY++)
                        SetCell(cx0 + dx, clearY, cz0 + dz, BlockType.Air);
                }
            }

            for (int i = 0; i < 6; i++)
            {
                // Chừa rộng hướng Tây Bắc (135°) nối thẳng về cầu trung tâm
                float deg = i * 60f + 15f;
                if (Mathf.Abs(Mathf.DeltaAngle(deg, 135f)) < 28f) continue;

                float rad = deg * Mathf.Deg2Rad;
                int ox = cx0 + Mathf.RoundToInt(Mathf.Cos(rad) * 11.5f);
                int oz = cz0 + Mathf.RoundToInt(Mathf.Sin(rad) * 11.5f);
                int sy = GetSurfaceY(ox, oz);
                if (sy < 0) continue;

                int obeliskH = 5 + (i % 2) * 2;
                for (int y = 1; y <= obeliskH; y++)
                {
                    BlockType m = y == obeliskH ? BlockType.StoneLight : (y % 2 == 0 ? BlockType.GrassDark : BlockType.StoneDark);
                    SetCell(ox, sy + y, oz, m);
                }
            }
        }

        private void BuildFrostCrystalSanctuary(int cx0, int cz0, int baseY)
        {
            Vector2Int[] clusterOffsets =
            {
                new Vector2Int(-18, 12),
                new Vector2Int(-12, 20),
                new Vector2Int(16, 18),
                new Vector2Int(20, -6),
                new Vector2Int(-16, -14),
                new Vector2Int(8, -20)
            };

            for (int i = 0; i < clusterOffsets.Length; i++)
            {
                int bx = cx0 + clusterOffsets[i].x;
                int bz = cz0 + clusterOffsets[i].y;
                int hMain = 9 + (i % 3) * 3;
                for (int y = 1; y <= hMain; y++)
                {
                    SetCell(bx, baseY + y, bz, BlockType.CrystalPurple);
                    if (y <= hMain - 3)
                    {
                        SetCell(bx + 1, baseY + y, bz, BlockType.CrystalPurple);
                        SetCell(bx, baseY + y, bz + 1, BlockType.Snow);
                    }
                }
                for (int y = 1; y <= hMain - 4; y++)
                    SetCell(bx - 2, baseY + y, bz + 1, BlockType.CrystalPurple);
            }
        }

        private void BuildVolcanicLandmarksAndSpires()
        {
            Vector2Int[] spireSpots =
            {
                new Vector2Int(-82, -38), new Vector2Int(-42, -82), new Vector2Int(-78, -56),
                new Vector2Int(80, -40), new Vector2Int(44, -76),
                new Vector2Int(-18, 92), new Vector2Int(18, 92),
                new Vector2Int(-18, -90), new Vector2Int(18, -90)
            };

            for (int i = 0; i < spireSpots.Length; i++)
            {
                int sx = spireSpots[i].x;
                int sz = spireSpots[i].y;
                int sy = GetSurfaceY(sx, sz);
                if (sy < 0) continue;

                int h = 6 + (i % 3) * 3;
                for (int y = 1; y <= h; y++)
                {
                    BlockType mat = y == h ? BlockType.CaveFireGlow : (y % 2 == 0 ? BlockType.GrassDark : BlockType.StoneDark);
                    SetCell(sx, sy + y, sz, mat);
                    if (y <= 3)
                    {
                        SetCell(sx + 1, sy + y, sz, BlockType.StoneDark);
                        SetCell(sx, sy + y, sz + 1, BlockType.RedMesaDark);
                    }
                }
            }
        }
    }
}
