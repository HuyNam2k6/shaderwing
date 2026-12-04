#if UNITY_EDITOR
using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityEngine.Rendering;

namespace Shaderwing.EditorTools
{
    /// <summary>
    /// Hệ thống đóng gói bản Build hoàn chỉnh cho Shaderwing (PC Windows 64-bit & Android Mobile):
    /// - Tự động tạo bộ Material giữ Shader/Keyword trong Assets/Resources/ShaderKeepers để bản Build 100% không bị mất PBR/Normal/Emission/Transparent.
    /// - Nén LZ4HC giúp dung lượng tải nhỏ gọn và tốc độ mở game nhanh nhất.
    /// </summary>
    public static class ShaderwingBuildPipeline
    {
        private const string KeepersFolder = "Assets/Resources/ShaderKeepers";

        private static readonly string[] GameScenes =
        {
            "Assets/Scenes/SampleScene.unity",
            "Assets/Scenes/Map2_VolcanicAbyss.unity"
        };

        [MenuItem("Shaderwing/1. Chuẩn Bị Shader Keepers Cho Bản Build")]
        public static void EnsureShaderKeeperMaterials()
        {
            if (!AssetDatabase.IsValidFolder("Assets/Resources"))
                AssetDatabase.CreateFolder("Assets", "Resources");
            if (!AssetDatabase.IsValidFolder(KeepersFolder))
                AssetDatabase.CreateFolder("Assets/Resources", "ShaderKeepers");

            // Tạo Texture 4x4 nhỏ gọn để giữ biến thể _BaseMap, _BumpMap (_NORMALMAP) và _EmissionMap (_EMISSION) trong URP Lit
            Texture2D dummyAlbedo = EnsureDummyTexture("KeepTex_White.png", new Color32(255, 255, 255, 255), false);
            Texture2D dummyNormal = EnsureDummyTexture("KeepTex_FlatNormal.png", new Color32(128, 128, 255, 255), true);

            // 1. Custom Voxel Terrain Shader (Opaque & Emissive)
            Shader voxelSh = Shader.Find("Shaderwing/VoxelWorldLit");
            if (voxelSh != null)
            {
                CreateOrUpdateKeeperMat("Keep_VoxelWorldLit_Opaque.mat", voxelSh, m =>
                {
                    m.SetColor("_BaseColor", Color.white);
                });
                CreateOrUpdateKeeperMat("Keep_VoxelWorldLit_Emissive.mat", voxelSh, m =>
                {
                    m.SetColor("_BaseColor", Color.white);
                    m.EnableKeyword("_EMISSION");
                    m.SetColor("_EmissionColor", new Color(1.2f, 0.6f, 0.2f, 1f));
                });
            }

            // 2. URP Lit (Opaque, PBR + Normal + Emission, Transparent)
            Shader urpLit = Shader.Find("Universal Render Pipeline/Lit");
            if (urpLit != null)
            {
                CreateOrUpdateKeeperMat("Keep_UrpLit_Opaque.mat", urpLit, m =>
                {
                    m.SetColor("_BaseColor", Color.white);
                    if (dummyAlbedo != null) m.SetTexture("_BaseMap", dummyAlbedo);
                });

                CreateOrUpdateKeeperMat("Keep_UrpLit_PbrEmissive.mat", urpLit, m =>
                {
                    m.SetColor("_BaseColor", Color.white);
                    if (dummyAlbedo != null)
                    {
                        m.SetTexture("_BaseMap", dummyAlbedo);
                        m.SetTexture("_EmissionMap", dummyAlbedo);
                    }
                    if (dummyNormal != null)
                    {
                        m.SetTexture("_BumpMap", dummyNormal);
                        m.EnableKeyword("_NORMALMAP");
                    }
                    m.EnableKeyword("_EMISSION");
                    m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
                    m.SetColor("_EmissionColor", new Color(1.5f, 0.8f, 0.3f, 1f));
                });

                CreateOrUpdateKeeperMat("Keep_UrpLit_Transparent.mat", urpLit, m =>
                {
                    m.SetFloat("_Surface", 1f);
                    m.SetFloat("_Blend", 0f);
                    m.SetOverrideTag("RenderType", "Transparent");
                    m.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
                    m.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
                    m.SetInt("_ZWrite", 0);
                    m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                    m.renderQueue = (int)RenderQueue.Transparent;
                });
            }

            // 3. URP Simple Lit
            Shader simpleLit = Shader.Find("Universal Render Pipeline/Simple Lit");
            if (simpleLit != null)
            {
                CreateOrUpdateKeeperMat("Keep_UrpSimpleLit.mat", simpleLit, m =>
                {
                    m.SetColor("_BaseColor", Color.white);
                });
            }

            // 4. URP Unlit (Opaque, Alpha Transparent, Additive Transparent)
            Shader urpUnlit = Shader.Find("Universal Render Pipeline/Unlit");
            if (urpUnlit != null)
            {
                CreateOrUpdateKeeperMat("Keep_UrpUnlit_Opaque.mat", urpUnlit, m =>
                {
                    m.SetColor("_BaseColor", Color.white);
                });

                CreateOrUpdateKeeperMat("Keep_UrpUnlit_TransparentAlpha.mat", urpUnlit, m =>
                {
                    m.SetFloat("_Surface", 1f);
                    m.SetFloat("_Blend", 0f);
                    m.SetOverrideTag("RenderType", "Transparent");
                    m.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
                    m.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
                    m.SetInt("_ZWrite", 0);
                    m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                    m.renderQueue = (int)RenderQueue.Transparent;
                });

                CreateOrUpdateKeeperMat("Keep_UrpUnlit_TransparentAdditive.mat", urpUnlit, m =>
                {
                    m.SetFloat("_Surface", 1f);
                    m.SetFloat("_Blend", 2f);
                    m.SetOverrideTag("RenderType", "Transparent");
                    m.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
                    m.SetInt("_DstBlend", (int)BlendMode.One);
                    m.SetInt("_ZWrite", 0);
                    m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                    m.renderQueue = (int)RenderQueue.Transparent + 10;
                });
            }

            // 5. URP Particles Unlit & Sprites Default
            Shader partUnlit = Shader.Find("Universal Render Pipeline/Particles/Unlit");
            if (partUnlit != null)
            {
                CreateOrUpdateKeeperMat("Keep_UrpParticlesUnlit.mat", partUnlit, m =>
                {
                    m.SetFloat("_Surface", 1f);
                    m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                    m.renderQueue = (int)RenderQueue.Transparent;
                });
            }

            Shader spritesDef = Shader.Find("Sprites/Default");
            if (spritesDef != null)
            {
                CreateOrUpdateKeeperMat("Keep_SpritesDefault.mat", spritesDef, null);
            }

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("[ShaderwingBuild] Đã đồng bộ đầy đủ bộ Material giữ Shader trong " + KeepersFolder);
        }

        private static Texture2D EnsureDummyTexture(string fileName, Color32 fill, bool isNormal)
        {
            string assetPath = KeepersFolder + "/" + fileName;
            string fullPath = Path.Combine(Directory.GetCurrentDirectory(), assetPath);
            if (!File.Exists(fullPath))
            {
                var tex = new Texture2D(4, 4, TextureFormat.RGBA32, false);
                var cols = new Color32[16];
                for (int i = 0; i < cols.Length; i++) cols[i] = fill;
                tex.SetPixels32(cols);
                tex.Apply();
                File.WriteAllBytes(fullPath, tex.EncodeToPNG());
                UnityEngine.Object.DestroyImmediate(tex);
                AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceSynchronousImport);
            }

            var importer = AssetImporter.GetAtPath(assetPath) as TextureImporter;
            if (importer != null)
            {
                bool changed = false;
                if (isNormal && importer.textureType != TextureImporterType.NormalMap)
                {
                    importer.textureType = TextureImporterType.NormalMap;
                    changed = true;
                }
                if (changed)
                    importer.SaveAndReimport();
            }

            return AssetDatabase.LoadAssetAtPath<Texture2D>(assetPath);
        }

        private static void CreateOrUpdateKeeperMat(string matFileName, Shader shader, Action<Material> configure)
        {
            string path = KeepersFolder + "/" + matFileName;
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(shader);
                configure?.Invoke(mat);
                AssetDatabase.CreateAsset(mat, path);
            }
            else
            {
                mat.shader = shader;
                configure?.Invoke(mat);
                EditorUtility.SetDirty(mat);
            }
        }

        private static void ApplyCommonPlayerSettings()
        {
            PlayerSettings.companyName = "HuyNamStudio";
            PlayerSettings.productName = "Shaderwing";
            PlayerSettings.bundleVersion = "1.0.0";
            PlayerSettings.fullScreenMode = FullScreenMode.FullScreenWindow;
            PlayerSettings.resizableWindow = true;
            PlayerSettings.allowFullscreenSwitch = true;
            PlayerSettings.SplashScreen.show = false;
        }

        [MenuItem("Shaderwing/2. Build Windows 64-bit (.exe)")]
        public static void BuildWindows64Menu()
        {
            RunWindows64Build(false);
        }

        public static void BuildWindows64Batch()
        {
            bool ok = RunWindows64Build(true);
            EditorApplication.Exit(ok ? 0 : 1);
        }

        private static bool RunWindows64Build(bool isBatch)
        {
            try
            {
                ApplyCommonPlayerSettings();
                EnsureShaderKeeperMaterials();

                string outDir = Path.Combine(Directory.GetCurrentDirectory(), "Builds", "Shaderwing_Win64");
                if (Directory.Exists(outDir))
                    Directory.Delete(outDir, true);
                Directory.CreateDirectory(outDir);

                string exePath = Path.Combine(outDir, "Shaderwing.exe");
                var opts = new BuildPlayerOptions
                {
                    scenes = GameScenes,
                    locationPathName = exePath,
                    target = BuildTarget.StandaloneWindows64,
                    options = BuildOptions.CompressWithLz4HC
                };

                BuildReport report = BuildPipeline.BuildPlayer(opts);
                BuildSummary summary = report.summary;
                Debug.Log($"[ShaderwingBuild] Windows64 Result={summary.result}, Size={summary.totalSize / (1024 * 1024)}MB, Time={summary.totalTime.TotalSeconds:F1}s, Path={exePath}");
                return summary.result == BuildResult.Succeeded;
            }
            catch (Exception ex)
            {
                Debug.LogError("[ShaderwingBuild] Lỗi Build Windows64: " + ex);
                return false;
            }
        }

        [MenuItem("Shaderwing/3. Build Android (.apk)")]
        public static void BuildAndroidMenu()
        {
            RunAndroidBuild();
        }

        public static void BuildAndroidBatch()
        {
            bool ok = RunAndroidBuild();
            EditorApplication.Exit(ok ? 0 : 1);
        }

        private static bool RunAndroidBuild()
        {
            try
            {
                ApplyCommonPlayerSettings();
                EnsureShaderKeeperMaterials();

                PlayerSettings.SetApplicationIdentifier( UnityEditor.Build.NamedBuildTarget.Android, "com.huynam.shaderwing" );
                PlayerSettings.defaultInterfaceOrientation = UIOrientation.AutoRotation;
                PlayerSettings.allowedAutorotateToLandscapeLeft = true;
                PlayerSettings.allowedAutorotateToLandscapeRight = true;
                PlayerSettings.allowedAutorotateToPortrait = false;
                PlayerSettings.allowedAutorotateToPortraitUpsideDown = false;

                string outDir = Path.Combine(Directory.GetCurrentDirectory(), "Builds", "Android");
                Directory.CreateDirectory(outDir);
                string apkPath = Path.Combine(outDir, "Shaderwing.apk");

                var opts = new BuildPlayerOptions
                {
                    scenes = GameScenes,
                    locationPathName = apkPath,
                    target = BuildTarget.Android,
                    options = BuildOptions.CompressWithLz4HC
                };

                BuildReport report = BuildPipeline.BuildPlayer(opts);
                BuildSummary summary = report.summary;
                Debug.Log($"[ShaderwingBuild] Android Result={summary.result}, Size={summary.totalSize / (1024 * 1024)}MB, Time={summary.totalTime.TotalSeconds:F1}s, Path={apkPath}");
                return summary.result == BuildResult.Succeeded;
            }
            catch (Exception ex)
            {
                Debug.LogError("[ShaderwingBuild] Lỗi Build Android: " + ex);
                return false;
            }
        }
    }
}
#endif
