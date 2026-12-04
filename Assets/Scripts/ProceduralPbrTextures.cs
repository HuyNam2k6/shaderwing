using UnityEngine;

namespace Shaderwing.Procedural
{
    public enum PbrSurfaceKind
    {
        Auto = 0,
        DragonScale = 1,
        ForgedMetal = 2,
        RoughStone = 3,
        WovenCloth = 4,
        OrganicBark = 5,
        VolcanicBasalt = 6,
        FacetedObsidian = 7,
        MagmaCrackedCrust = 8
    }

    /// <summary>
    /// Hệ thống sinh Procedural PBR Detail Albedo + Normal Map (+ Emission Map cho khe dung nham)
    /// dùng chung cho toàn bộ nhân vật, Rồng, vũ khí, quái, Boss và kiến trúc núi lửa Map 2
    /// (0 phụ thuộc asset ngoài, siêu nhẹ Mobile, triệt tiêu hoàn toàn cảm giác bề mặt nhựa bóng).
    /// </summary>
    public static class ProceduralPbrTextures
    {
        private const int TexSize = 192;

        private struct PbrTexPair
        {
            public Texture2D Albedo;
            public Texture2D Normal;
            public Texture2D Emission;
        }

        private static PbrTexPair _dragonScale;
        private static PbrTexPair _forgedMetal;
        private static PbrTexPair _roughStone;
        private static PbrTexPair _wovenCloth;
        private static PbrTexPair _organicBark;
        private static PbrTexPair _volcanicBasalt;
        private static PbrTexPair _facetedObsidian;
        private static PbrTexPair _magmaCrackedCrust;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetCache()
        {
            _dragonScale = default;
            _forgedMetal = default;
            _roughStone = default;
            _wovenCloth = default;
            _organicBark = default;
            _volcanicBasalt = default;
            _facetedObsidian = default;
            _magmaCrackedCrust = default;
        }

        public static void ApplySmartPbr(
            Material mat,
            PbrSurfaceKind kind,
            float metallic,
            float smoothness,
            bool hasStrongEmission,
            float bumpScale = -1f,
            float tiling = -1f)
        {
            if (mat == null) return;

            // Vật thể phát sáng thuần cường độ cao (mắt, lõi lửa, tia sét) giữ sạch không gán vân tối,
            // ngoại trừ MagmaCrackedCrust vốn chủ động tách vỏ đá nguội và khe nóng chảy bằng EmissionMap.
            if (hasStrongEmission && kind != PbrSurfaceKind.MagmaCrackedCrust)
                return;

            PbrSurfaceKind resolved = kind;
            if (resolved == PbrSurfaceKind.Auto)
            {
                if (metallic >= 0.42f)
                    resolved = PbrSurfaceKind.ForgedMetal;
                else if (smoothness >= 0.36f)
                    resolved = PbrSurfaceKind.RoughStone;
                else
                    resolved = PbrSurfaceKind.WovenCloth;
            }

            PbrTexPair pair = GetOrBuildPair(resolved);

            float finalTiling = tiling > 0f ? tiling : GetDefaultTiling(resolved);
            float finalBump = bumpScale >= 0f ? bumpScale : GetDefaultBumpScale(resolved);

            // Tinh chỉnh Smoothness & Metallic chuẩn PBR thực tế để triệt tiêu độ bóng nhựa!
            float tunedSmoothness = smoothness;
            float tunedMetallic = metallic;
            switch (resolved)
            {
                case PbrSurfaceKind.WovenCloth:
                    tunedSmoothness = Mathf.Min(smoothness, 0.14f);
                    tunedMetallic = Mathf.Min(metallic, 0.05f);
                    break;
                case PbrSurfaceKind.RoughStone:
                    tunedSmoothness = Mathf.Clamp(smoothness * 0.45f, 0.06f, 0.22f);
                    tunedMetallic = Mathf.Min(metallic, 0.12f);
                    break;
                case PbrSurfaceKind.OrganicBark:
                    tunedSmoothness = Mathf.Clamp(smoothness * 0.40f, 0.05f, 0.18f);
                    tunedMetallic = 0f;
                    break;
                case PbrSurfaceKind.ForgedMetal:
                    tunedMetallic = Mathf.Clamp(Mathf.Max(metallic, 0.62f), 0.62f, 0.92f);
                    tunedSmoothness = Mathf.Clamp(smoothness, 0.38f, 0.68f);
                    break;
                case PbrSurfaceKind.DragonScale:
                    tunedMetallic = Mathf.Clamp(Mathf.Max(metallic, 0.34f), 0.30f, 0.72f);
                    tunedSmoothness = Mathf.Clamp(smoothness * 0.78f, 0.28f, 0.56f);
                    break;
                case PbrSurfaceKind.VolcanicBasalt:
                    // Đá bazan núi lửa nhám thô, xốp lỗ khí, tuyệt đối không bóng nhựa
                    tunedSmoothness = Mathf.Clamp(smoothness * 0.42f, 0.06f, 0.15f);
                    tunedMetallic = Mathf.Clamp(metallic, 0.04f, 0.12f);
                    break;
                case PbrSurfaceKind.FacetedObsidian:
                    // Hắc diện thạch: thủy tinh núi lửa vát cạnh sắc gọn, phản xạ kiểm soát trên diện cắt tinh thể
                    tunedSmoothness = Mathf.Clamp(Mathf.Max(smoothness, 0.40f), 0.36f, 0.52f);
                    tunedMetallic = Mathf.Clamp(Mathf.Max(metallic, 0.16f), 0.14f, 0.28f);
                    break;
                case PbrSurfaceKind.MagmaCrackedCrust:
                    // Lớp vỏ xỉ nham thạch nguội nhám thô bên trên các rãnh dung nham nóng chảy
                    tunedSmoothness = Mathf.Clamp(smoothness * 0.40f, 0.07f, 0.16f);
                    tunedMetallic = Mathf.Clamp(metallic, 0.05f, 0.14f);
                    break;
            }

            if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", tunedMetallic);
            if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", tunedSmoothness);

            Vector2 scaleVec = new Vector2(finalTiling, finalTiling);
            if (pair.Albedo != null)
            {
                if (mat.HasProperty("_BaseMap"))
                {
                    mat.SetTexture("_BaseMap", pair.Albedo);
                    mat.SetTextureScale("_BaseMap", scaleVec);
                }
                else
                {
                    mat.mainTexture = pair.Albedo;
                    mat.mainTextureScale = scaleVec;
                }
            }

            if (pair.Normal != null && mat.HasProperty("_BumpMap"))
            {
                mat.SetTexture("_BumpMap", pair.Normal);
                mat.SetTextureScale("_BumpMap", scaleVec);
                if (mat.HasProperty("_BumpScale"))
                    mat.SetFloat("_BumpScale", finalBump);
                mat.EnableKeyword("_NORMALMAP");
            }

            if (resolved == PbrSurfaceKind.MagmaCrackedCrust && pair.Emission != null && mat.HasProperty("_EmissionColor"))
            {
                if (mat.HasProperty("_EmissionMap"))
                {
                    mat.SetTexture("_EmissionMap", pair.Emission);
                    mat.SetTextureScale("_EmissionMap", scaleVec);
                }
                mat.EnableKeyword("_EMISSION");
                // Nếu chưa đặt EmissionColor hoặc đang quá tối, đặt mức HDR hổ phách ấm có kiểm soát (không cháy trắng)
                Color curEm = mat.GetColor("_EmissionColor");
                if (curEm.maxColorComponent < 0.08f)
                    mat.SetColor("_EmissionColor", new Color(1.55f, 0.62f, 0.14f));
            }
        }

        /// <summary>
        /// Gán trực tiếp bản đồ khe nứt dung nham HDR có kiểm soát lên vật liệu vỏ đá nham thạch.
        /// </summary>
        public static void ApplyMagmaCrustEmission(Material mat, Color controlledHdrMultiplier, float tiling = -1f)
        {
            if (mat == null || !mat.HasProperty("_EmissionColor")) return;
            PbrTexPair pair = GetOrBuildPair(PbrSurfaceKind.MagmaCrackedCrust);
            if (pair.Emission == null) return;

            float finalTiling = tiling > 0f ? tiling : GetDefaultTiling(PbrSurfaceKind.MagmaCrackedCrust);
            if (mat.HasProperty("_EmissionMap"))
            {
                mat.SetTexture("_EmissionMap", pair.Emission);
                mat.SetTextureScale("_EmissionMap", new Vector2(finalTiling, finalTiling));
            }
            mat.EnableKeyword("_EMISSION");
            mat.SetColor("_EmissionColor", controlledHdrMultiplier);
        }

        /// <summary>
        /// Tạo nhanh vật liệu URP Lit chuẩn PBR núi lửa (Basalt / Obsidian / MagmaCrackedCrust) chống bóng nhựa.
        /// </summary>
        public static Material CreateVolcanicLitMaterial(
            string matName,
            Color baseColor,
            PbrSurfaceKind surfaceKind,
            float metallic = 0.08f,
            float smoothness = 0.12f,
            Color? controlledEmission = null,
            float bumpScale = -1f,
            float tiling = -1f)
        {
            Shader sh = Shader.Find("Universal Render Pipeline/Lit")
                     ?? Shader.Find("Universal Render Pipeline/Simple Lit")
                     ?? Shader.Find("Standard");
            var mat = new Material(sh)
            {
                name = matName,
                hideFlags = HideFlags.DontSave,
                enableInstancing = true
            };

            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", baseColor);
            mat.color = baseColor;

            bool strongEm = controlledEmission.HasValue
                && surfaceKind != PbrSurfaceKind.MagmaCrackedCrust
                && (controlledEmission.Value.r + controlledEmission.Value.g + controlledEmission.Value.b) > 1.45f;

            if (controlledEmission.HasValue && mat.HasProperty("_EmissionColor"))
            {
                mat.EnableKeyword("_EMISSION");
                mat.SetColor("_EmissionColor", controlledEmission.Value);
            }

            ApplySmartPbr(mat, surfaceKind, metallic, smoothness, strongEm, bumpScale, tiling);
            return mat;
        }

        private static float GetDefaultTiling(PbrSurfaceKind kind)
        {
            switch (kind)
            {
                case PbrSurfaceKind.DragonScale: return 2.2f;
                case PbrSurfaceKind.ForgedMetal: return 1.6f;
                case PbrSurfaceKind.RoughStone: return 1.8f;
                case PbrSurfaceKind.OrganicBark: return 2.0f;
                case PbrSurfaceKind.VolcanicBasalt: return 2.0f;
                case PbrSurfaceKind.FacetedObsidian: return 1.7f;
                case PbrSurfaceKind.MagmaCrackedCrust: return 1.5f;
                default: return 2.4f;
            }
        }

        private static float GetDefaultBumpScale(PbrSurfaceKind kind)
        {
            switch (kind)
            {
                case PbrSurfaceKind.DragonScale: return 1.15f;
                case PbrSurfaceKind.ForgedMetal: return 0.65f;
                case PbrSurfaceKind.RoughStone: return 1.05f;
                case PbrSurfaceKind.OrganicBark: return 1.10f;
                case PbrSurfaceKind.VolcanicBasalt: return 1.22f;
                case PbrSurfaceKind.FacetedObsidian: return 1.18f;
                case PbrSurfaceKind.MagmaCrackedCrust: return 1.28f;
                default: return 0.72f;
            }
        }

        private static PbrTexPair GetOrBuildPair(PbrSurfaceKind kind)
        {
            switch (kind)
            {
                case PbrSurfaceKind.DragonScale:
                    if (_dragonScale.Albedo == null || _dragonScale.Normal == null)
                        _dragonScale = BuildDragonScalePair();
                    return _dragonScale;
                case PbrSurfaceKind.ForgedMetal:
                    if (_forgedMetal.Albedo == null || _forgedMetal.Normal == null)
                        _forgedMetal = BuildForgedMetalPair();
                    return _forgedMetal;
                case PbrSurfaceKind.RoughStone:
                    if (_roughStone.Albedo == null || _roughStone.Normal == null)
                        _roughStone = BuildRoughStonePair();
                    return _roughStone;
                case PbrSurfaceKind.OrganicBark:
                    if (_organicBark.Albedo == null || _organicBark.Normal == null)
                        _organicBark = BuildOrganicBarkPair();
                    return _organicBark;
                case PbrSurfaceKind.VolcanicBasalt:
                    if (_volcanicBasalt.Albedo == null || _volcanicBasalt.Normal == null)
                        _volcanicBasalt = BuildVolcanicBasaltPair();
                    return _volcanicBasalt;
                case PbrSurfaceKind.FacetedObsidian:
                    if (_facetedObsidian.Albedo == null || _facetedObsidian.Normal == null)
                        _facetedObsidian = BuildFacetedObsidianPair();
                    return _facetedObsidian;
                case PbrSurfaceKind.MagmaCrackedCrust:
                    if (_magmaCrackedCrust.Albedo == null || _magmaCrackedCrust.Normal == null || _magmaCrackedCrust.Emission == null)
                        _magmaCrackedCrust = BuildMagmaCrackedCrustPair();
                    return _magmaCrackedCrust;
                default:
                    if (_wovenCloth.Albedo == null || _wovenCloth.Normal == null)
                        _wovenCloth = BuildWovenClothPair();
                    return _wovenCloth;
            }
        }

        private static float Hash2D(int x, int y, int period, int seed)
        {
            int px = ((x % period) + period) % period;
            int py = ((y % period) + period) % period;
            uint n = (uint)(px * 374761393 + py * 668265263 + seed * 1442695041);
            n = (n ^ (n >> 13)) * 1274126177u;
            return ((n ^ (n >> 16)) & 0x00FFFFFFu) / 16777215f;
        }

        private static float TileValueNoise(float u, float v, int freq, int seed)
        {
            float fx = u * freq;
            float fy = v * freq;
            int x0 = Mathf.FloorToInt(fx);
            int y0 = Mathf.FloorToInt(fy);
            float tx = fx - x0;
            float ty = fy - y0;
            tx = tx * tx * (3f - 2f * tx);
            ty = ty * ty * (3f - 2f * ty);

            float a = Hash2D(x0, y0, freq, seed);
            float b = Hash2D(x0 + 1, y0, freq, seed);
            float c = Hash2D(x0, y0 + 1, freq, seed);
            float d = Hash2D(x0 + 1, y0 + 1, freq, seed);
            return Mathf.Lerp(Mathf.Lerp(a, b, tx), Mathf.Lerp(c, d, tx), ty);
        }

        private static float TileFbm(float u, float v, int baseFreq, int octaves, int seed)
        {
            float sum = 0f;
            float amp = 0.5f;
            float norm = 0f;
            int freq = baseFreq;
            for (int i = 0; i < octaves; i++)
            {
                sum += TileValueNoise(u, v, freq, seed + i * 31) * amp;
                norm += amp;
                amp *= 0.5f;
                freq *= 2;
            }
            return sum / Mathf.Max(0.0001f, norm);
        }

        /// <summary>
        /// Voronoi tuần hoàn liền mạch (Tileable Cellular Voronoi): trả về khoảng cách tâm gần nhất (f1),
        /// khoảng cách tới rãnh biên giữa 2 ô tinh thể/mảng vỏ đá (edgeDist) và mã định danh ô (cellHash).
        /// </summary>
        private static void TileVoronoi(
            float u,
            float v,
            int freq,
            int seed,
            out float f1,
            out float edgeDist,
            out float cellHash,
            out Vector2 localDelta)
        {
            float gx = u * freq;
            float gy = v * freq;
            int ix = Mathf.FloorToInt(gx);
            int iy = Mathf.FloorToInt(gy);

            float bestD1 = 99f;
            float bestD2 = 99f;
            float bestHash = 0f;
            Vector2 bestVec = Vector2.zero;

            for (int dy = -1; dy <= 1; dy++)
            {
                for (int dx = -1; dx <= 1; dx++)
                {
                    int cx = ix + dx;
                    int cy = iy + dy;
                    float jx = Hash2D(cx, cy, freq, seed);
                    float jy = Hash2D(cx, cy, freq, seed + 7919);
                    float px = cx + 0.14f + jx * 0.72f;
                    float py = cy + 0.14f + jy * 0.72f;

                    float ddx = gx - px;
                    float ddy = gy - py;
                    float d = Mathf.Sqrt(ddx * ddx + ddy * ddy);
                    if (d < bestD1)
                    {
                        bestD2 = bestD1;
                        bestD1 = d;
                        bestHash = Hash2D(cx, cy, freq, seed + 15401);
                        bestVec = new Vector2(ddx, ddy);
                    }
                    else if (d < bestD2)
                    {
                        bestD2 = d;
                    }
                }
            }

            f1 = bestD1;
            edgeDist = Mathf.Max(0f, bestD2 - bestD1);
            cellHash = bestHash;
            localDelta = bestVec;
        }

        private static PbrTexPair FinalizePair(string name, float[] heightMap, float[] shadeMap, float normalStrength)
        {
            var albedoPixels = new Color32[TexSize * TexSize];
            for (int i = 0; i < albedoPixels.Length; i++)
            {
                byte lum = (byte)Mathf.Clamp(Mathf.RoundToInt(shadeMap[i] * 255f), 0, 255);
                albedoPixels[i] = new Color32(lum, lum, lum, 255);
            }
            return FinalizeColorPair(name, heightMap, albedoPixels, null, normalStrength);
        }

        private static PbrTexPair FinalizeColorPair(
            string name,
            float[] heightMap,
            Color32[] albedoPixels,
            Color32[] emissionPixels,
            float normalStrength)
        {
            var albedoTex = new Texture2D(TexSize, TexSize, TextureFormat.RGBA32, true, false)
            {
                name = name + "_Albedo",
                wrapMode = TextureWrapMode.Repeat,
                filterMode = FilterMode.Bilinear,
                anisoLevel = 4,
                hideFlags = HideFlags.DontSave
            };

            var normalTex = new Texture2D(TexSize, TexSize, TextureFormat.RGBA32, true, true)
            {
                name = name + "_Normal",
                wrapMode = TextureWrapMode.Repeat,
                filterMode = FilterMode.Bilinear,
                anisoLevel = 4,
                hideFlags = HideFlags.DontSave
            };

            var normalPixels = new Color32[TexSize * TexSize];

            for (int y = 0; y < TexSize; y++)
            {
                int ym = (y - 1 + TexSize) % TexSize;
                int yp = (y + 1) % TexSize;
                for (int x = 0; x < TexSize; x++)
                {
                    int xm = (x - 1 + TexSize) % TexSize;
                    int xp = (x + 1) % TexSize;
                    int idx = y * TexSize + x;

                    // Sobel 3x3 gradient từ HeightMap -> Tangent-Space Normal sắc khối, tương thích RGB & DXT5nm
                    float hTL = heightMap[yp * TexSize + xm];
                    float hL = heightMap[y * TexSize + xm];
                    float hBL = heightMap[ym * TexSize + xm];
                    float hTR = heightMap[yp * TexSize + xp];
                    float hR = heightMap[y * TexSize + xp];
                    float hBR = heightMap[ym * TexSize + xp];
                    float hU = heightMap[yp * TexSize + x];
                    float hD = heightMap[ym * TexSize + x];

                    float dx = ((hTL + 2f * hL + hBL) - (hTR + 2f * hR + hBR)) * 0.25f * normalStrength;
                    float dy = ((hBL + 2f * hD + hBR) - (hTL + 2f * hU + hTR)) * 0.25f * normalStrength;
                    Vector3 n = new Vector3(dx, dy, 1f).normalized;

                    byte r = (byte)Mathf.Clamp(Mathf.RoundToInt((n.x * 0.5f + 0.5f) * 255f), 0, 255);
                    byte g = (byte)Mathf.Clamp(Mathf.RoundToInt((n.y * 0.5f + 0.5f) * 255f), 0, 255);
                    byte b = (byte)Mathf.Clamp(Mathf.RoundToInt((n.z * 0.5f + 0.5f) * 255f), 0, 255);
                    normalPixels[idx] = new Color32(r, g, b, r);
                }
            }

            albedoTex.SetPixels32(albedoPixels);
            albedoTex.Apply(true, true);

            normalTex.SetPixels32(normalPixels);
            normalTex.Apply(true, true);

            Texture2D emissionTex = null;
            if (emissionPixels != null)
            {
                emissionTex = new Texture2D(TexSize, TexSize, TextureFormat.RGBA32, true, false)
                {
                    name = name + "_Emission",
                    wrapMode = TextureWrapMode.Repeat,
                    filterMode = FilterMode.Bilinear,
                    anisoLevel = 2,
                    hideFlags = HideFlags.DontSave
                };
                emissionTex.SetPixels32(emissionPixels);
                emissionTex.Apply(true, true);
            }

            return new PbrTexPair { Albedo = albedoTex, Normal = normalTex, Emission = emissionTex };
        }

        private static PbrTexPair BuildDragonScalePair()
        {
            float[] h = new float[TexSize * TexSize];
            float[] s = new float[TexSize * TexSize];
            const float cols = 8f;
            const float rows = 8f;

            for (int y = 0; y < TexSize; y++)
            {
                float v = y / (float)TexSize;
                for (int x = 0; x < TexSize; x++)
                {
                    float u = x / (float)TexSize;

                    float rowF = v * rows;
                    int rowIdx = Mathf.FloorToInt(rowF);
                    float localY = rowF - rowIdx;
                    float colF = u * cols + (rowIdx % 2 == 0 ? 0f : 0.5f);
                    float localX = (colF - Mathf.Floor(colF)) - 0.5f;

                    float archDist = Mathf.Sqrt(localX * localX * 2.4f + localY * localY * 1.15f);
                    float scaleDome = Mathf.Clamp01(1f - archDist);
                    float ridge = Mathf.Clamp01(1f - Mathf.Abs(localX) * 4.2f) * 0.16f;
                    float groove = Mathf.SmoothStep(0.05f, 0.24f, scaleDome);
                    float micro = TileFbm(u, v, 16, 3, 101) * 0.16f;

                    float height = groove * (0.62f + scaleDome * 0.30f + ridge) + micro;
                    float shade = Mathf.Lerp(0.60f, 1.06f, groove) + (ridge * 0.18f) + (micro - 0.08f) * 0.55f;

                    int idx = y * TexSize + x;
                    h[idx] = Mathf.Clamp01(height);
                    s[idx] = Mathf.Clamp(shade, 0.52f, 1.10f);
                }
            }
            return FinalizePair("PBR_DragonScale", h, s, 4.2f);
        }

        private static PbrTexPair BuildForgedMetalPair()
        {
            float[] h = new float[TexSize * TexSize];
            float[] s = new float[TexSize * TexSize];

            for (int y = 0; y < TexSize; y++)
            {
                float v = y / (float)TexSize;
                for (int x = 0; x < TexSize; x++)
                {
                    float u = x / (float)TexSize;

                    float brushed = TileValueNoise(u * 0.5f, v * 3.0f, 24, 211);
                    float hammer = TileFbm(u, v, 8, 3, 223);
                    float fineScratch = TileValueNoise(u * 2.0f, v * 0.5f, 32, 239);

                    float height = hammer * 0.55f + brushed * 0.30f + fineScratch * 0.15f;
                    float shade = 0.78f + (hammer - 0.5f) * 0.24f + (brushed - 0.5f) * 0.18f;

                    int idx = y * TexSize + x;
                    h[idx] = Mathf.Clamp01(height);
                    s[idx] = Mathf.Clamp(shade, 0.64f, 1.08f);
                }
            }
            return FinalizePair("PBR_ForgedMetal", h, s, 2.8f);
        }

        private static PbrTexPair BuildRoughStonePair()
        {
            float[] h = new float[TexSize * TexSize];
            float[] s = new float[TexSize * TexSize];

            for (int y = 0; y < TexSize; y++)
            {
                float v = y / (float)TexSize;
                for (int x = 0; x < TexSize; x++)
                {
                    float u = x / (float)TexSize;

                    float fbm = TileFbm(u, v, 6, 4, 307);
                    float crackNoise = Mathf.Abs(TileFbm(u, v, 8, 3, 331) - 0.5f);
                    float crack = Mathf.SmoothStep(0.015f, 0.065f, crackNoise);
                    float grit = TileValueNoise(u, v, 48, 353);

                    float height = (fbm * 0.72f + grit * 0.28f) * (0.45f + 0.55f * crack);
                    float shade = (0.72f + (fbm - 0.5f) * 0.34f + (grit - 0.5f) * 0.14f) * (0.72f + 0.28f * crack);

                    int idx = y * TexSize + x;
                    h[idx] = Mathf.Clamp01(height);
                    s[idx] = Mathf.Clamp(shade, 0.50f, 1.06f);
                }
            }
            return FinalizePair("PBR_RoughStone", h, s, 4.4f);
        }

        private static PbrTexPair BuildWovenClothPair()
        {
            float[] h = new float[TexSize * TexSize];
            float[] s = new float[TexSize * TexSize];

            for (int y = 0; y < TexSize; y++)
            {
                float v = y / (float)TexSize;
                for (int x = 0; x < TexSize; x++)
                {
                    float u = x / (float)TexSize;

                    float warp = Mathf.Sin(u * Mathf.PI * 2f * 28f) * 0.5f + 0.5f;
                    float weft = Mathf.Sin(v * Mathf.PI * 2f * 28f) * 0.5f + 0.5f;
                    float weave = warp * 0.5f + weft * 0.5f;
                    float fold = TileFbm(u, v, 5, 3, 409);

                    float height = weave * 0.35f + fold * 0.65f;
                    float shade = 0.80f + (fold - 0.5f) * 0.26f + (weave - 0.5f) * 0.10f;

                    int idx = y * TexSize + x;
                    h[idx] = Mathf.Clamp01(height);
                    s[idx] = Mathf.Clamp(shade, 0.62f, 1.04f);
                }
            }
            return FinalizePair("PBR_WovenCloth", h, s, 2.6f);
        }

        private static PbrTexPair BuildOrganicBarkPair()
        {
            float[] h = new float[TexSize * TexSize];
            float[] s = new float[TexSize * TexSize];

            for (int y = 0; y < TexSize; y++)
            {
                float v = y / (float)TexSize;
                for (int x = 0; x < TexSize; x++)
                {
                    float u = x / (float)TexSize;

                    float streak = TileFbm(u * 2.5f, v * 0.5f, 8, 3, 503);
                    float fine = TileFbm(u, v, 16, 2, 521);

                    float height = streak * 0.72f + fine * 0.28f;
                    float shade = 0.68f + streak * 0.38f + (fine - 0.5f) * 0.14f;

                    int idx = y * TexSize + x;
                    h[idx] = Mathf.Clamp01(height);
                    s[idx] = Mathf.Clamp(shade, 0.52f, 1.06f);
                }
            }
            return FinalizePair("PBR_OrganicBark", h, s, 4.0f);
        }

        /// <summary>
        /// Đá Bazan Núi Lửa (Volcanic Basalt): mảng cột đá đa giác + lỗ khí nham thạch (vesicles) +
        /// biến thiên sắc độ Than Đen - Xám Tro - Rỉ Sắt Hematite, bề mặt nhám lì tự nhiên.
        /// </summary>
        private static PbrTexPair BuildVolcanicBasaltPair()
        {
            float[] h = new float[TexSize * TexSize];
            var albedo = new Color32[TexSize * TexSize];

            Color charcoal = new Color(0.56f, 0.55f, 0.58f);
            Color ashGrey = new Color(0.92f, 0.89f, 0.87f);
            Color ironRust = new Color(1.04f, 0.68f, 0.52f);

            for (int y = 0; y < TexSize; y++)
            {
                float v = y / (float)TexSize;
                for (int x = 0; x < TexSize; x++)
                {
                    float u = x / (float)TexSize;

                    float warpX = (TileFbm(u, v, 5, 2, 601) - 0.5f) * 0.08f;
                    float warpY = (TileFbm(u, v, 5, 2, 617) - 0.5f) * 0.08f;
                    TileVoronoi(u + warpX, v + warpY, 6, 631, out _, out float edgeDist, out float cellHash, out _);

                    float seam = Mathf.SmoothStep(0.012f, 0.095f, edgeDist);
                    float strata = TileFbm(u * 0.8f, v * 1.8f, 6, 4, 647);
                    float grit = TileValueNoise(u, v, 44, 659);
                    float poreNoise = TileValueNoise(u, v, 32, 673);
                    // Lỗ khí rỗ đặc trưng của đá bazan núi lửa
                    float poreCavity = poreNoise > 0.77f ? Mathf.SmoothStep(0.95f, 0.77f, poreNoise) : 1f;

                    float plateElev = 0.82f + (cellHash - 0.5f) * 0.24f;
                    float height = (strata * 0.64f + grit * 0.24f + 0.12f) * seam * plateElev * (0.52f + 0.48f * poreCavity);

                    // Phân tách Than Đen (hốc sâu/lỗ khí) -> Xám Tro (thân đá) -> Rỉ Sắt (gờ khoáng chất oxy hóa)
                    float ashMix = Mathf.Clamp01(strata * 1.15f + (cellHash - 0.5f) * 0.35f);
                    Color mineral = Color.Lerp(charcoal, ashGrey, ashMix);
                    float rustMask = Mathf.SmoothStep(0.58f, 0.86f, TileFbm(u, v, 7, 3, 691)) * seam;
                    mineral = Color.Lerp(mineral, ironRust, rustMask * 0.46f);
                    mineral *= Mathf.Lerp(0.54f, 1.04f, seam) * Mathf.Lerp(0.62f, 1.0f, poreCavity);

                    int idx = y * TexSize + x;
                    h[idx] = Mathf.Clamp01(height);
                    albedo[idx] = ToColor32(mineral);
                }
            }

            return FinalizeColorPair("PBR_VolcanicBasalt", h, albedo, null, 5.0f);
        }

        /// <summary>
        /// Hắc Diện Thạch (Faceted Obsidian): diện cắt tinh thể đa diện sắc gọn + vân gợn vỏ sò (conchoidal fracture),
        /// biến thiên sắc độ Đen Huyền - Tro Tím Lạnh - Gờ Khoáng Sáng Mảnh.
        /// </summary>
        private static PbrTexPair BuildFacetedObsidianPair()
        {
            float[] h = new float[TexSize * TexSize];
            var albedo = new Color32[TexSize * TexSize];

            Color deepObsidian = new Color(0.58f, 0.60f, 0.68f);
            Color smokySlate = new Color(0.86f, 0.88f, 0.96f);
            Color ridgeTint = new Color(1.06f, 0.98f, 0.94f);

            for (int y = 0; y < TexSize; y++)
            {
                float v = y / (float)TexSize;
                for (int x = 0; x < TexSize; x++)
                {
                    float u = x / (float)TexSize;

                    TileVoronoi(u, v, 5, 709, out float f1, out float edgeDist, out float cellHash, out Vector2 delta);

                    // Mặt phẳng nghiêng sắc nét theo từng diện tinh thể + vòng gợn vỏ sò đặc trưng của thủy tinh núi lửa
                    float tiltAngle = cellHash * Mathf.PI * 2f;
                    float facetPlane = 0.5f + (delta.x * Mathf.Cos(tiltAngle) + delta.y * Mathf.Sin(tiltAngle)) * 0.58f;
                    float conchoidal = Mathf.Sin(f1 * 28f + cellHash * 6.2f) * 0.045f;
                    float sharpRidge = 1f - Mathf.SmoothStep(0.0f, 0.075f, edgeDist);
                    float fineGrain = (TileValueNoise(u, v, 36, 727) - 0.5f) * 0.04f;

                    float height = Mathf.Clamp01(facetPlane * 0.78f + conchoidal + sharpRidge * 0.22f + fineGrain);

                    Color col = Color.Lerp(deepObsidian, smokySlate, Mathf.Clamp01(facetPlane));
                    col = Color.Lerp(col, ridgeTint, sharpRidge * 0.42f);

                    int idx = y * TexSize + x;
                    h[idx] = height;
                    albedo[idx] = ToColor32(col);
                }
            }

            return FinalizeColorPair("PBR_FacetedObsidian", h, albedo, null, 5.4f);
        }

        /// <summary>
        /// Vỏ Dung Nham Nguội & Khe Nóng Chảy (Magma Cracked Crust):
        /// 82% diện tích là mảng xỉ than đen - rỉ sắt nhám thô nguội lạnh, xen kẽ 18% mạng khe nứt sâu
        /// phát sáng dung nham cam-hổ phách âm ỉ qua bản đồ EmissionMap (không cháy lóa trắng).
        /// </summary>
        private static PbrTexPair BuildMagmaCrackedCrustPair()
        {
            float[] h = new float[TexSize * TexSize];
            var albedo = new Color32[TexSize * TexSize];
            var emission = new Color32[TexSize * TexSize];

            Color cooledSlag = new Color(0.50f, 0.46f, 0.48f);
            Color scorchedRust = new Color(0.84f, 0.48f, 0.36f);
            Color crackLipRed = new Color(0.46f, 0.08f, 0.02f);
            Color moltenCoreAmber = new Color(0.96f, 0.44f, 0.09f);

            for (int y = 0; y < TexSize; y++)
            {
                float v = y / (float)TexSize;
                for (int x = 0; x < TexSize; x++)
                {
                    float u = x / (float)TexSize;

                    // Bẻ cong tọa độ bằng FBM để đường nứt dung nham uốn lượn tự nhiên như địa chất thật
                    float wx = (TileFbm(u, v, 4, 3, 809) - 0.5f) * 0.14f;
                    float wy = (TileFbm(u, v, 4, 3, 823) - 0.5f) * 0.14f;
                    TileVoronoi(u + wx, v + wy, 5, 839, out _, out float edgeDist, out float cellHash, out _);

                    float slagRough = TileFbm(u, v, 10, 3, 853);
                    float grit = TileValueNoise(u, v, 40, 863);

                    // Rãnh nứt hẹp: dưới 0.085 là khe dung nham nóng chảy, ngoài 0.125 là vỏ đá nguội nhô cao
                    float crustMask = Mathf.SmoothStep(0.042f, 0.125f, edgeDist);
                    float fissureHeat = 1f - Mathf.SmoothStep(0.0f, 0.095f, edgeDist);
                    float pulseVar = 0.72f + 0.28f * TileValueNoise(u, v, 8, 877);

                    float plateHeight = (0.38f + slagRough * 0.44f + grit * 0.18f) * (0.85f + cellHash * 0.15f);
                    float height = Mathf.Lerp(0.04f, plateHeight, crustMask);

                    // Albedo: vỏ xỉ nguội than-tro pha rỉ sắt ở mép khe nứt
                    float rustEdge = (1f - crustMask) * 0.65f + Mathf.SmoothStep(0.62f, 0.88f, slagRough) * 0.35f;
                    Color baseCol = Color.Lerp(cooledSlag, scorchedRust, Mathf.Clamp01(rustEdge));
                    baseCol *= Mathf.Lerp(0.45f, 1.02f, crustMask);

                    // Emission: 0 tuyệt đối trên vỏ nguội, chỉ phát sáng đỏ sẫm -> cam hổ phách trong lòng khe nứt!
                    Color emCol = Color.black;
                    if (fissureHeat > 0.01f)
                    {
                        float coreFactor = Mathf.SmoothStep(0.25f, 0.92f, fissureHeat);
                        emCol = Color.Lerp(crackLipRed, moltenCoreAmber, coreFactor) * (fissureHeat * pulseVar);
                    }

                    int idx = y * TexSize + x;
                    h[idx] = Mathf.Clamp01(height);
                    albedo[idx] = ToColor32(baseCol);
                    emission[idx] = ToColor32(emCol);
                }
            }

            return FinalizeColorPair("PBR_MagmaCrackedCrust", h, albedo, emission, 5.6f);
        }

        private static Color32 ToColor32(Color c)
        {
            return new Color32(
                (byte)Mathf.Clamp(Mathf.RoundToInt(c.r * 255f), 0, 255),
                (byte)Mathf.Clamp(Mathf.RoundToInt(c.g * 255f), 0, 255),
                (byte)Mathf.Clamp(Mathf.RoundToInt(c.b * 255f), 0, 255),
                255);
        }
    }
}
