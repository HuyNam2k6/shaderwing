using UnityEngine;

namespace Shaderwing.Procedural
{
    public enum PbrSurfaceKind
    {
        Auto = 0,
        DragonScale,
        ForgedMetal,
        RoughStone,
        WovenCloth,
        OrganicBark
    }

    /// <summary>
    /// Hệ thống sinh Procedural PBR Detail Albedo + Normal Map dùng chung cho toàn bộ nhân vật,
    /// Rồng, vũ khí, quái và Boss (0 phụ thuộc asset ngoài, siêu nhẹ Mobile, diệt sạch cảm giác bề mặt nhựa bóng!).
    /// </summary>
    public static class ProceduralPbrTextures
    {
        private const int TexSize = 192;

        private struct PbrTexPair
        {
            public Texture2D Albedo;
            public Texture2D Normal;
        }

        private static PbrTexPair _dragonScale;
        private static PbrTexPair _forgedMetal;
        private static PbrTexPair _roughStone;
        private static PbrTexPair _wovenCloth;
        private static PbrTexPair _organicBark;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetCache()
        {
            _dragonScale = default;
            _forgedMetal = default;
            _roughStone = default;
            _wovenCloth = default;
            _organicBark = default;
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

            // Vật thể phát sáng cường độ cao (mắt, lõi lửa, tia sét) giữ sạch không gán vân tối
            if (hasStrongEmission)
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

            // Tinh chỉnh Smoothness & Metallic chuẩn PBR thực tế để triệt tiêu độ bóng nhựa trên da/vải/đá/xương!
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
            }

            if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", tunedMetallic);
            if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", tunedSmoothness);

            if (pair.Albedo != null)
            {
                if (mat.HasProperty("_BaseMap"))
                {
                    mat.SetTexture("_BaseMap", pair.Albedo);
                    mat.SetTextureScale("_BaseMap", new Vector2(finalTiling, finalTiling));
                }
                else
                {
                    mat.mainTexture = pair.Albedo;
                    mat.mainTextureScale = new Vector2(finalTiling, finalTiling);
                }
            }

            if (pair.Normal != null && mat.HasProperty("_BumpMap"))
            {
                mat.SetTexture("_BumpMap", pair.Normal);
                mat.SetTextureScale("_BumpMap", new Vector2(finalTiling, finalTiling));
                if (mat.HasProperty("_BumpScale"))
                    mat.SetFloat("_BumpScale", finalBump);
                mat.EnableKeyword("_NORMALMAP");
            }
        }

        private static float GetDefaultTiling(PbrSurfaceKind kind)
        {
            switch (kind)
            {
                case PbrSurfaceKind.DragonScale: return 2.2f;
                case PbrSurfaceKind.ForgedMetal: return 1.6f;
                case PbrSurfaceKind.RoughStone: return 1.8f;
                case PbrSurfaceKind.OrganicBark: return 2.0f;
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

        private static PbrTexPair FinalizePair(string name, float[] heightMap, float[] shadeMap, float normalStrength)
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

            var albedoPixels = new Color32[TexSize * TexSize];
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

                    byte lum = (byte)Mathf.Clamp(Mathf.RoundToInt(shadeMap[idx] * 255f), 0, 255);
                    albedoPixels[idx] = new Color32(lum, lum, lum, 255);

                    // Sobel gradient từ HeightMap -> Tangent-Space Normal Map tương thích cả RGB lẫn DXT5nm (A = nx)
                    float hL = heightMap[y * TexSize + xm];
                    float hR = heightMap[y * TexSize + xp];
                    float hD = heightMap[ym * TexSize + x];
                    float hU = heightMap[yp * TexSize + x];

                    float dx = (hL - hR) * normalStrength;
                    float dy = (hD - hU) * normalStrength;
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

            return new PbrTexPair { Albedo = albedoTex, Normal = normalTex };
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

                    // Họa tiết vảy rồng xếp lớp lệch hàng dạng vòm cổ đại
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

                    // Vân kim loại rèn xước tinh tế + vết búa mờ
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

                    // Sợi vải dệt chéo li ti + nếp nhăn tự nhiên (hết sạch bóng nhựa trên áo giáp/vải/da!)
                    float warp = Mathf.Sin(u * Mathf.PI * 2f * 28f) * 0.5f + 0.5f;
                    float weft = Mathf.Sin(v * Mathf.PI * 2f * 28f) * 0.5f + 0.5f;
                    float weave = (warp * 0.5f + weft * 0.5f);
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
    }
}
