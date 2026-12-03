using UnityEngine;

namespace Shaderwing.Procedural
{
    /// <summary>
    /// Bộ sinh bản đồ hoàn toàn riêng biệt cho MAP 2: XÍCH VIÊM CỔ THÀNH (Volcanic Obsidian Citadel).
    /// Khác biệt 100% về địa hình, bố cục, kiến trúc và cảnh quan so với Map 1 (Đảo Anh Đào):
    /// - Quần thể 7 hòn đảo bazan - hắc diện thạch quy mô lớn (tận dụng toàn bộ lưới 256x256 ô) bao quanh hồ dung nham khổng lồ.
    /// - Đảo Trung Tâm: Pháo đài Hắc Diện Thạch viền đỏ-vàng nhiều tầng + sân đấu rộng + thác nham thạch + 4 cầu vòm đá đen treo xích sắt.
    /// - Đảo Tây Bắc: Đấu Trường Bộ Xương Rồng Khổng Lồ (sọ rồng + 2 hàng xương sườn vòm + 8 trụ tinh thể lửa hổ phách).
    /// - Đảo Tây Nam: Cao Nguyên Núi Lửa & Khe Dung Nham (đỉnh núi lửa cao sừng sững + 3 bãi farm quái lớn).
    /// - Đảo Đông Nam: Sân Đá Cổ & Cổng 1 (Quay về Map 1 — Đảo Anh Đào).
    /// - Đảo Đông Bắc: Đảo Pha Lê Băng Xanh & Cổng 2 (Hướng tới Map 3 — Băng Tinh Cổ Thành).
    /// - Đảo Bắc & Đảo Nam: 2 chiến trường phụ mở rộng nối bằng cầu đá đen giúp mở rộng diện tích farm quái.
    /// </summary>
    public partial class ProceduralSkyIslandMap
    {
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

        private void BuildVolcanicCitadelMap2()
        {
            const int lavaY = -4;

            // Tâm các hòn đảo theo tọa độ lưới (cx, cz trong [-128..128])
            // Với cellSizeXZ = 2m (Map 1/2 mặc định) -> trải rộng tới ~480m x 480m; với 4m -> ~960m x 960m!
            Vector2 centerIsland = new Vector2(0f, 0f);
            Vector2 nwDragonArena = new Vector2(-64f, 62f);    // Đảo Tây Bắc: Đấu Trường Bộ Xương Rồng
            Vector2 swVolcano = new Vector2(-62f, -60f);       // Đảo Tây Nam: Cao Nguyên Núi Lửa rộng
            Vector2 sePortalMap1 = new Vector2(62f, -58f);     // Đảo Đông Nam: Sân Đá Cổ & Cổng Về Map 1
            Vector2 nePortalMap3 = new Vector2(64f, 60f);      // Đảo Đông Bắc: Đảo Pha Lê Băng Xanh & Cổng Map 3
            Vector2 northOutpost = new Vector2(0f, 88f);       // Đảo Bắc: Chiến trường Hắc Diện Thạch Bắc
            Vector2 southOutpost = new Vector2(0f, -86f);      // Đảo Nam: Chiến trường Bazan Nam

            // === 1. DỰNG ĐỊA HÌNH 7 HÒN ĐẢO + HỒ DUNG NHAM RỘNG LỚN ===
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
                    float nDetail = Mathf.PerlinNoise(cx * 0.08f + 31f, cz * 0.08f + 47f);

                    float dCenter = Vector2.Distance(p, centerIsland);
                    float dNW = Vector2.Distance(p, nwDragonArena);
                    float dSW = Vector2.Distance(p, swVolcano);
                    float dSE = Vector2.Distance(p, sePortalMap1);
                    float dNE = Vector2.Distance(p, nePortalMap3);
                    float dNorth = Vector2.Distance(p, northOutpost);
                    float dSouth = Vector2.Distance(p, southOutpost);

                    bool onCenter = dCenter <= 35f + nEdge * 0.45f;
                    bool onNW = dNW <= 37f + nEdge * 0.45f;
                    bool onSW = dSW <= 42f + nEdge * 0.55f;
                    bool onSE = dSE <= 35f + nEdge * 0.45f;
                    bool onNE = dNE <= 35f + nEdge * 0.45f;
                    bool onNorth = dNorth <= 28f + nEdge * 0.40f;
                    bool onSouth = dSouth <= 28f + nEdge * 0.40f;

                    bool onAnyLand = onCenter || onNW || onSW || onSE || onNE || onNorth || onSouth;
                    bool inLavaCaldera = !onAnyLand && dCenter <= 116f + nEdge * 0.6f;

                    if (!onAnyLand && !inLavaCaldera) continue;
                    _isInsideIsland[gx, gz] = true;

                    // Hồ dung nham bao quanh các đảo
                    if (inLavaCaldera)
                    {
                        float swirl = Mathf.Sin(cx * 0.16f + Mathf.Cos(cz * 0.14f) * 2.2f)
                                    + Mathf.Cos(cz * 0.15f - Mathf.Sin(cx * 0.12f) * 2.0f);
                        BlockType lavaMat = swirl > 1.05f ? BlockType.WaterFoam : BlockType.Water;
                        SetCell(cx, lavaY, cz, lavaMat);
                        SetCell(cx, lavaY - 1, cz, BlockType.StoneDark);
                        _surfaceY[gx, gz] = lavaY;
                        continue;
                    }

                    int surfY = 5;
                    BlockType topMat = BlockType.StoneDark;
                    BlockType subMat = BlockType.StoneDark;

                    if (onCenter)
                    {
                        // Bậc thềm tròn nâng cao về phía Pháo Đài (tâm tại 0, 8)
                        float dFort = Vector2.Distance(p, new Vector2(0f, 8f));
                        if (dFort <= 14f) surfY = 9;
                        else if (dFort <= 21f) surfY = 7;
                        else surfY = 5;

                        // Mặt sân quảng trường trung tâm lát đá bazan đen xen viền đỏ
                        bool ringTrim = Mathf.Abs(dCenter - 29f) < 1.2f || Mathf.Abs(dFort - 14f) < 1.1f;
                        topMat = ringTrim ? BlockType.RedMesa : ((cx + cz) % 4 == 0 ? BlockType.Stone : BlockType.StoneDark);
                        subMat = BlockType.StoneDark;
                    }
                    else if (onNW)
                    {
                        // Đảo Tây Bắc: Đấu Trường Bộ Xương Rồng Khổng Lồ — phẳng rộng ở giữa, vành đá nhô nhẹ ở rìa
                        surfY = dNW <= 27f ? 7 : (dNW <= 32f ? 8 : 6);
                        bool arenaRing = Mathf.Abs(dNW - 23f) < 1.1f || Mathf.Abs(dNW - 14f) < 0.9f;
                        topMat = arenaRing ? BlockType.RedMesa : (nDetail > 0.58f ? BlockType.GrassLight : BlockType.GrassDark);
                        subMat = BlockType.StoneDark;
                    }
                    else if (onSW)
                    {
                        // Đảo Tây Nam: Cao Nguyên Núi Lửa & Khe Dung Nham (chừa bãi phẳng rộng để farm quái!)
                        Vector2 peakPos = new Vector2(-84f, -80f);
                        float dPeak = Vector2.Distance(p, peakPos);
                        if (dPeak < 14f)
                        {
                            // Đỉnh núi lửa cao sừng sững có miệng dung nham ở giữa!
                            int coneH = Mathf.RoundToInt(Mathf.Lerp(26f, 9f, dPeak / 14f));
                            surfY = dPeak < 3.6f ? 18 : coneH;
                            topMat = dPeak < 3.6f ? BlockType.WaterFoam : (coneH > 18 ? BlockType.StoneDark : BlockType.RedMesaDark);
                        }
                        else
                        {
                            // 3 tầng cao nguyên bazan rộng rãi + khe nham thạch chảy chéo
                            float lavaCrack = Mathf.Abs((cx - swVolcano.x) - (cz - swVolcano.y) * 0.75f + Mathf.Sin(cz * 0.14f) * 3.5f);
                            if (lavaCrack < 2.2f && dSW < 34f && dPeak >= 14f)
                            {
                                surfY = 4;
                                topMat = lavaCrack < 0.9f ? BlockType.WaterFoam : BlockType.Water;
                            }
                            else
                            {
                                surfY = dSW < 22f ? 6 : 5;
                                topMat = nDetail > 0.65f ? BlockType.RedMesa : (nDetail > 0.35f ? BlockType.Grass : BlockType.StoneDark);
                            }
                        }
                        subMat = BlockType.StoneDark;
                    }
                    else if (onSE)
                    {
                        // Đảo Đông Nam: Sân Đá Cổ & Cổng 1 (Về Map 1 — Đảo Anh Đào)
                        float dPortal = Vector2.Distance(p, new Vector2(68f, -64f));
                        surfY = dPortal <= 10f ? 8 : (dPortal <= 16f ? 7 : 6);
                        bool sacredBorder = Mathf.Abs(dPortal - 10f) < 1.1f;
                        topMat = sacredBorder ? BlockType.StoneLight : (nDetail > 0.55f ? BlockType.Stone : BlockType.StoneDark);
                        subMat = BlockType.StoneDark;
                    }
                    else if (onNE)
                    {
                        // Đảo Đông Bắc: Đảo Pha Lê Băng Xanh & Cổng 2 (Hướng tới Map 3 — Băng Tinh Cổ Thành)
                        float dPortal3 = Vector2.Distance(p, new Vector2(70f, 66f));
                        surfY = dPortal3 <= 11f ? 8 : (dPortal3 <= 18f ? 7 : 6);
                        topMat = (dPortal3 <= 24f || nDetail > 0.38f) ? BlockType.Snow : BlockType.StoneLight;
                        subMat = BlockType.Stone;
                    }
                    else
                    {
                        // Đảo Bắc & Đảo Nam: 2 chiến trường phụ mở rộng cực thoáng cho bãi quái
                        float dSub = onNorth ? dNorth : dSouth;
                        surfY = dSub <= 18f ? 6 : 5;
                        topMat = nDetail > 0.62f ? BlockType.RedMesaDark : (nDetail > 0.32f ? BlockType.Grass : BlockType.StoneDark);
                        subMat = BlockType.StoneDark;
                    }

                    // Đáy đảo hình nón nhọn tự nhiên lơ lửng trên biển nham thạch
                    float edgeDist = onCenter ? (35f - dCenter)
                                   : onNW ? (37f - dNW)
                                   : onSW ? (42f - dSW)
                                   : onSE ? (35f - dSE)
                                   : onNE ? (35f - dNE)
                                   : onNorth ? (28f - dNorth)
                                   : (28f - dSouth);
                    int bottomY = Mathf.Clamp(lavaY - 2 - Mathf.RoundToInt(Mathf.Clamp01(edgeDist / 22f) * 14f + nDetail * 4f), MinY + 1, surfY - 2);

                    for (int y = bottomY; y <= surfY; y++)
                    {
                        BlockType b = y == surfY ? topMat : (y >= surfY - 2 ? subMat : BlockType.StoneDark);
                        SetCell(cx, y, cz, b);
                    }
                    _surfaceY[gx, gz] = surfY;
                }
            }

            // === 2. DỰNG 6 CÂY CẦU VÒM ĐÁ ĐEN GIA CỐ DÀY DẶN & THÀNH CHẮN CAO LIỀN MẠCH (CHẶN RAYCAST, CHỐNG RƠI DUNG NHAM) ===
            BuildVolcanicChainBridge(new Vector2(-22f, 22f), new Vector2(-42f, 40f), 6, 5);   // Trung Tâm <-> Đảo Xương Rồng (Tây Bắc)
            BuildVolcanicChainBridge(new Vector2(-22f, -22f), new Vector2(-38f, -38f), 6, 5); // Trung Tâm <-> Đảo Núi Lửa (Tây Nam)
            BuildVolcanicChainBridge(new Vector2(22f, -22f), new Vector2(40f, -38f), 6, 5);   // Trung Tâm <-> Đảo Cổng Map 1 (Đông Nam)
            BuildVolcanicChainBridge(new Vector2(22f, 22f), new Vector2(42f, 40f), 6, 5);     // Trung Tâm <-> Đảo Cổng Map 3 (Đông Bắc)
            BuildVolcanicChainBridge(new Vector2(0f, 32f), new Vector2(0f, 64f), 6, 4);       // Trung Tâm <-> Đảo Chiến Trường Bắc
            BuildVolcanicChainBridge(new Vector2(0f, -32f), new Vector2(0f, -62f), 6, 4);     // Trung Tâm <-> Đảo Chiến Trường Nam

            // === 3. DỰNG PHÁO ĐÀI HẮC DIỆN THẠCH TRUNG TÂM + THÁC DUNG NHAM ===
            BuildVolcanicCentralCitadel(0, 8, 9);
            BuildVolcanicLavaFalls();

            // === 4. DỰNG ĐẤU TRƯỜNG BỘ XƯƠNG RỒNG KHỔNG LỒ (ĐẢO TÂY BẮC) ===
            BuildDragonSkeletonArena((int)nwDragonArena.x, (int)nwDragonArena.y, 7);

            // === 5. DỰNG CỤM TINH THỂ PHA LÊ BĂNG XANH KHỔNG LỒ (ĐẢO ĐÔNG BẮC — CỔNG MAP 3) ===
            BuildFrostCrystalSanctuary((int)nePortalMap3.x, (int)nePortalMap3.y, 7);

            // === 6. DỰNG THÁP LỬA, ĐÁ HẮC DIỆN THẠCH & LÒ ĐUỐC PHÁT SÁNG RẢI KHẮP MAP 2 ===
            BuildVolcanicLandmarksAndSpires();
        }

        private void BuildVolcanicChainBridge(Vector2 startGrid, Vector2 endGrid, int deckY, int halfWidth)
        {
            Vector2 delta = endGrid - startGrid;
            float dist = delta.magnitude;
            if (dist < 1f) return;

            Vector2 dir = delta / dist;
            Vector2 perp = new Vector2(-dir.y, dir.x);
            // Lấy mẫu dày (2.4x) để cầu đi chéo 45° vẫn khít tuyệt đối, không hở khe ở thành chắn 2 bên
            int steps = Mathf.CeilToInt(dist * 2.4f);
            int innerHalf = Mathf.Max(2, halfWidth - 1);

            // PASS 1: Dựng sàn cầu rộng, dầm đá dày 3–4 lớp cứng cáp & dọn sạch không khí phía trên lòng đường
            for (int i = 0; i <= steps; i++)
            {
                float t = (float)i / steps;
                Vector2 center = Vector2.Lerp(startGrid, endGrid, t);
                // Mặt cầu hơi cong vòm nhẹ nhàng mà vẫn bước siêu mượt (chênh tối đa +2 bậc)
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
                        ? BlockType.StoneDark
                        : (isCurb ? BlockType.Stone : ((i % 4 == 0) ? BlockType.StoneDark : BlockType.RedMesaDark));

                    // Kết cấu mặt cầu dày 3 lớp (và 4 lớp ở sống giữa & hai mép) cho cảm giác cực kỳ chắc chắn
                    SetCell(cx, yDeck, cz, deckMat);
                    SetCell(cx, yDeck - 1, cz, BlockType.StoneDark);
                    SetCell(cx, yDeck - 2, cz, BlockType.StoneDark);
                    if (isWallBand || w == 0)
                        SetCell(cx, yDeck - 3, cz, BlockType.StoneDark);

                    // Chỉ dọn không khí ở lòng đường bên trong để không bao giờ đục thủng tường chắn ở cầu chéo
                    if (!isWallBand)
                    {
                        for (int clearY = yDeck + 1; clearY <= yDeck + 6; clearY++)
                            SetCell(cx, clearY, cz, BlockType.Air);
                    }

                    _surfaceY[gx, gz] = Mathf.Max(_surfaceY[gx, gz], yDeck);
                    _isInsideIsland[gx, gz] = true;
                }
            }

            // PASS 2: Dựng thành tường chắn Hắc Diện Thạch dày, cao 2 block liền mạch suốt 2 bên cầu
            // (Cao 2.0m vượt ngưỡng bước bậc 1.12m -> hệ thống Raycast của nhân vật chặn kín 100%, không cần Collider phụ!)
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

                    // Thành chắn liên tục cao 2 tầng (yDeck + 1: đá đen; yDeck + 2: viền đá đỏ/xám cứng cáp)
                    SetCell(cx, yDeck + 1, cz, BlockType.StoneDark);
                    SetCell(cx, yDeck + 2, cz, (i % 3 == 0) ? BlockType.RedMesaDark : BlockType.Stone);

                    // Gia cố mặt ngoài thành cầu thêm 1 lớp gờ đáy cho dày dặn, vững chãi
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

                    // Cột trụ gia cố + đuốc lửa hổ phách định kỳ dọc 2 bên thành cầu
                    if (isPillarStep)
                    {
                        SetCell(cx, yDeck + 3, cz, BlockType.StoneDark);
                        SetCell(cx, yDeck + 4, cz, BlockType.CaveFireGlow);
                    }

                    // Trụ cầu đá đen to bản (2x2) cắm sâu xuống đáy hồ dung nham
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
            // Tường thành Hắc Diện Thạch viền vàng-lửa (18x16 ô) + Cổng vòm mở rộng phía Nam để chạy xuyên qua quảng trường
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
                        // Sàn trong Pháo Đài lát đá đen + đường lửa giữa
                        SetCell(cx0 + dx, baseY, cz0 + dz, Mathf.Abs(dx) <= 1 ? BlockType.RedMesa : BlockType.StoneDark);
                        continue;
                    }

                    // Cổng vòm lớn phía Nam (dz == -halfD) và phía Bắc (dz == halfD) rộng 5 ô, cao 6 ô
                    bool isGateOpening = onWallZ && Mathf.Abs(dx) <= 2;
                    for (int h = 1; h <= wallH; h++)
                    {
                        if (isGateOpening && h <= 6) continue;
                        bool isBattlement = h == wallH && ((dx + dz) % 2 == 0);
                        if (h == wallH && !isBattlement) continue;

                        bool isFireStrip = (h == 4 || h == 7) && (Mathf.Abs(dx) == 4 || Mathf.Abs(dz) == 4);
                        BlockType mat = isFireStrip ? BlockType.CaveFireGlow : (h == 1 || h == wallH - 1 ? BlockType.RedMesaDark : BlockType.StoneDark);
                        SetCell(cx0 + dx, baseY + h, cz0 + dz, mat);
                    }
                }
            }

            // 4 Tháp Canh Góc uy nghi cao +18 bậc với cửa sổ lửa cam rực rỡ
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

            // Tháp Vua Hắc Diện Thạch ở chính giữa Pháo Đài cao +28 bậc làm cột mốc nhìn thấy từ mọi góc bản đồ!
            BuildObsidianSpireTower(cx0, cz0 + 2, baseY, 4, 28);

            // Cặp lò lửa lớn 2 bên cổng chính Pháo Đài
            for (int s = -1; s <= 1; s += 2)
            {
                int bx = cx0 + s * 5;
                int bz = cz0 - halfD - 4;
                SetCell(bx, baseY - 1, bz, BlockType.StoneDark);
                SetCell(bx, baseY, bz, BlockType.RedMesa);
                SetCell(bx, baseY + 1, bz, BlockType.CaveFireGlow);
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

                        bool isGlowWindow = (h % 5 == 0 || h == height - 2) && (dx == 0 || dz == 0);
                        BlockType mat = isGlowWindow ? BlockType.CaveFireGlow
                                      : (h % 6 == 1 ? BlockType.RedMesa : BlockType.StoneDark);
                        SetCell(tx + dx, baseY + h, tz + dz, mat);
                    }
                }
            }
            // Đỉnh nhọn phát sáng lửa
            SetCell(tx, baseY + height + 1, tz, BlockType.StoneDark);
            SetCell(tx, baseY + height + 2, tz, BlockType.CaveFireGlow);
        }

        private void BuildVolcanicLavaFalls()
        {
            // 4 thác dung nham đổ từ rìa Đảo Trung Tâm xuống hồ nham thạch phía dưới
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
                    }
                    else
                    {
                        SetCell(fx - 1, y, fz, BlockType.Water);
                        SetCell(fx + 1, y, fz, BlockType.Water);
                    }
                }
            }
        }

        private void BuildDragonSkeletonArena(int cx0, int cz0, int baseY)
        {
            // 1. Hai hàng Xương Sườn Rồng Khổng Lồ uốn cong tạo thành vòm Đấu Trường ấn tượng (dùng BlockType.Sand màu xương ngà)
            const int ribPairs = 7;
            for (int i = 0; i < ribPairs; i++)
            {
                float angle = Mathf.Lerp(-125f, 125f, i / (float)(ribPairs - 1)) * Mathf.Deg2Rad;
                // Hướng mở đấu trường nhìn về phía Đông Nam (cầu vào)
                float baseAng = angle + 135f * Mathf.Deg2Rad;
                float rOuter = 23f;
                int rx = cx0 + Mathf.RoundToInt(Mathf.Cos(baseAng) * rOuter);
                int rz = cz0 + Mathf.RoundToInt(Mathf.Sin(baseAng) * rOuter);

                // Dựng cung xương sườn uốn cong vào phía trong đấu trường cao 14 bậc
                Vector2 inward = new Vector2(-Mathf.Cos(baseAng), -Mathf.Sin(baseAng));
                for (int step = 0; step <= 14; step++)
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

            // 2. Đầu Sọ Rồng Khổng Lồ đặt uy nghi ở rìa Tây Bắc của Đấu Trường
            int skullX = cx0 - 15;
            int skullZ = cz0 + 15;
            for (int dx = -4; dx <= 4; dx++)
            {
                for (int dz = -5; dz <= 5; dz++)
                {
                    for (int dy = 1; dy <= 7; dy++)
                    {
                        float dist = Mathf.Sqrt(dx * dx * 1.2f + dz * dz * 0.7f);
                        if (dist > 4.6f) continue;
                        // Hốc mắt phát sáng lửa đỏ rực!
                        bool isEye = dy >= 4 && dy <= 5 && Mathf.Abs(dx) == 2 && dz == -2;
                        if (isEye)
                        {
                            SetCell(skullX + dx, baseY + dy, skullZ + dz, BlockType.CaveFireGlow);
                            continue;
                        }
                        // Hàm rỗng bên dưới
                        if (dy <= 2 && Mathf.Abs(dx) <= 2 && dz < 0) continue;
                        SetCell(skullX + dx, baseY + dy, skullZ + dz, BlockType.Sand);
                    }
                }
            }
            // 2 Sừng rồng vươn ngược ra sau đầu sọ
            for (int h = 0; h < 7; h++)
            {
                SetCell(skullX - 3 - h / 2, baseY + 7 + h, skullZ + 3 + h / 2, BlockType.Sand);
                SetCell(skullX + 3 + h / 2, baseY + 7 + h, skullZ + 3 + h / 2, BlockType.Sand);
            }

            // 3. 8 Trụ Tinh Thể Lửa Hổ Phách phát sáng rực rỡ bao quanh vòng tròn Đấu Trường
            for (int i = 0; i < 8; i++)
            {
                float ang = (i * 45f + 22.5f) * Mathf.Deg2Rad;
                int px = cx0 + Mathf.RoundToInt(Mathf.Cos(ang) * 26f);
                int pz = cz0 + Mathf.RoundToInt(Mathf.Sin(ang) * 26f);
                int pillarH = 7 + (i % 2) * 3;
                for (int y = 1; y <= pillarH; y++)
                {
                    SetCell(px, baseY + y, pz, BlockType.CaveFireGlow);
                    if (y <= 3)
                    {
                        SetCell(px + 1, baseY + y, pz, BlockType.StoneDark);
                        SetCell(px - 1, baseY + y, pz, BlockType.StoneDark);
                    }
                }
            }
        }

        private void BuildFrostCrystalSanctuary(int cx0, int cz0, int baseY)
        {
            // Các cụm tinh thể pha lê băng xanh (CrystalPurple trong Map 2 phát sáng xanh băng lam rực rỡ!) bao quanh sân Cổng Map 3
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
                // Nhánh tinh thể phụ nghiêng nhẹ bên cạnh
                for (int y = 1; y <= hMain - 4; y++)
                    SetCell(bx - 2, baseY + y, bz + 1, BlockType.CrystalPurple);
            }
        }

        private void BuildVolcanicLandmarksAndSpires()
        {
            // Rải các cột đá bazan nhọn & trụ lửa nhỏ quanh các bãi farm để tạo chiều sâu không gian mà không cản đường chạy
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
                    SetCell(sx, sy + y, sz, y == h ? BlockType.CaveFireGlow : BlockType.StoneDark);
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
