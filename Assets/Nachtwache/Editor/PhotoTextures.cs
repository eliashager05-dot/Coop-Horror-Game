using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace Nachtwache.EditorTools
{
    /// <summary>
    /// Packs photo-scanned PBR texture sets from ambientCG (all CC0: free for any use, no
    /// attribution needed) for Unity's Standard shader into Assets/Nachtwache/Resources/Nachtwache/Photo:
    ///   {Name}_Color.jpg   colour
    ///   {Name}_Normal.jpg  normal map (OpenGL convention, as Unity expects)
    ///   {Name}_Mask.png    R = metallic, G = ambient occlusion, A = smoothness (1 - roughness)
    /// The download itself is done by Tools/Unity/fetch-textures.ps1 (called by
    /// "run-unity.ps1 textures"), which unpacks each set into Library/PhotoRaw/{Name}/ and then runs
    /// this in batch mode: -executeMethod Nachtwache.EditorTools.PhotoTextures.Run.
    /// At runtime Gfx uses a set whenever it exists, otherwise the procedural texture.
    /// </summary>
    public static class PhotoTextures
    {
        public const string Folder = "Assets/Nachtwache/Resources/Nachtwache/Photo";
        public const string RawFolder = "Library/PhotoRaw";

        /// <summary>Names used by Gfx; must match Tools/Unity/fetch-textures.ps1.</summary>
        public static readonly string[] Names = { "WoodFloor", "Bricks", "Rock", "Plaster", "Tiles", "Wood", "Fabric", "Rust" };

        [MenuItem("Nachtwache/Foto-Texturen einpacken (nach fetch-textures.ps1)")]
        public static void Menu() => Pack();

        public static void Run()
        {
            bool ok = Pack();
            if (Application.isBatchMode) EditorApplication.Exit(ok ? 0 : 1);
        }

        private static bool Pack()
        {
            Directory.CreateDirectory(Folder);
            int ok = 0;
            foreach (var name in Names)
            {
                string dir = Path.Combine(RawFolder, name);
                if (!Directory.Exists(dir))
                {
                    Debug.LogError($"[PhotoTextures] {name}: {dir} fehlt – erst Tools/Unity/fetch-textures.ps1 ausführen");
                    continue;
                }
                try
                {
                    var maps = new Dictionary<string, byte[]>();
                    foreach (var file in Directory.GetFiles(dir, "*.jpg"))
                        foreach (var kind in new[] { "Color", "NormalGL", "Roughness", "AmbientOcclusion", "Metalness" })
                            if (Path.GetFileNameWithoutExtension(file).EndsWith("_" + kind, StringComparison.OrdinalIgnoreCase))
                                maps[kind] = File.ReadAllBytes(file);
                    if (!maps.ContainsKey("Color") || !maps.ContainsKey("NormalGL") || !maps.ContainsKey("Roughness"))
                        throw new Exception("Farbe, Normal- oder Rauheitskarte fehlt");
                    File.WriteAllBytes(Path.Combine(Folder, name + "_Color.jpg"), maps["Color"]);
                    File.WriteAllBytes(Path.Combine(Folder, name + "_Normal.jpg"), maps["NormalGL"]);
                    File.WriteAllBytes(Path.Combine(Folder, name + "_Mask.png"), PackMask(maps));
                    Debug.Log($"[PhotoTextures] {name}: eingepackt");
                    ok++;
                }
                catch (Exception e)
                {
                    Debug.LogError($"[PhotoTextures] {name} fehlgeschlagen: {e.Message}");
                }
            }
            string credits = Path.Combine(RawFolder, "CREDITS.txt");
            if (File.Exists(credits)) File.Copy(credits, Path.Combine(Folder, "CREDITS.txt"), true);
            AssetDatabase.Refresh();
            Debug.Log($"[PhotoTextures] {ok}/{Names.Length} Sets bereit.");
            return ok == Names.Length;
        }

        /// <summary>R = metallic, G = ambient occlusion, B = 0, A = smoothness.</summary>
        private static byte[] PackMask(Dictionary<string, byte[]> maps)
        {
            var rough = Load(maps["Roughness"]);
            var ao = maps.TryGetValue("AmbientOcclusion", out var a) ? Load(a) : null;
            var metal = maps.TryGetValue("Metalness", out var mt) ? Load(mt) : null;
            int w = rough.width, h = rough.height;
            var r = rough.GetPixels32();
            var outPx = new Color32[w * h];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    float u = (x + 0.5f) / w, v = (y + 0.5f) / h;
                    byte smooth = (byte)(255 - r[y * w + x].r);
                    byte occl = ao != null ? (byte)(ao.GetPixelBilinear(u, v).r * 255f) : (byte)255;
                    byte met = metal != null ? (byte)(metal.GetPixelBilinear(u, v).r * 255f) : (byte)0;
                    outPx[y * w + x] = new Color32(met, occl, 0, smooth);
                }
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false, true);
            tex.SetPixels32(outPx);
            tex.Apply();
            byte[] png = tex.EncodeToPNG();
            UnityEngine.Object.DestroyImmediate(tex);
            UnityEngine.Object.DestroyImmediate(rough);
            if (ao != null) UnityEngine.Object.DestroyImmediate(ao);
            if (metal != null) UnityEngine.Object.DestroyImmediate(metal);
            return png;
        }

        private static Texture2D Load(byte[] bytes)
        {
            var t = new Texture2D(2, 2, TextureFormat.RGBA32, false, true);
            t.LoadImage(bytes, false);
            return t;
        }
    }

    /// <summary>Import settings for the photo textures: normal maps as normal maps, masks as linear data.</summary>
    public sealed class PhotoTextureImporter : AssetPostprocessor
    {
        private void OnPreprocessTexture()
        {
            if (!assetPath.Replace('\\', '/').StartsWith(PhotoTextures.Folder + "/")) return;
            var ti = (TextureImporter)assetImporter;
            ti.mipmapEnabled = true;
            ti.wrapMode = TextureWrapMode.Repeat;
            ti.anisoLevel = 8;
            ti.maxTextureSize = 2048;
            ti.textureCompression = TextureImporterCompression.CompressedHQ;
            if (assetPath.EndsWith("_Normal.jpg"))
            {
                ti.textureType = TextureImporterType.NormalMap;
            }
            else if (assetPath.EndsWith("_Mask.png"))
            {
                ti.textureType = TextureImporterType.Default;
                ti.sRGBTexture = false;
                ti.alphaSource = TextureImporterAlphaSource.FromInput;
            }
            else
            {
                ti.textureType = TextureImporterType.Default;
                ti.sRGBTexture = true;
            }
        }
    }
}
