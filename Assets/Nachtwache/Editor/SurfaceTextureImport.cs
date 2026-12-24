using UnityEditor;
using UnityEngine;

namespace Nachtwache.EditorTools
{
    /// <summary>
    /// Import settings for the generated surface textures (Tools/Textures/generate_textures.py),
    /// chosen by file name: *_Color is sRGB, *_Normal a normal map, *_Mask plain linear data.
    /// </summary>
    public sealed class SurfaceTextureImport : AssetPostprocessor
    {
        private const string Folder = "Assets/Nachtwache/Resources/Nachtwache/Surfaces/";

        // raise this when the settings below change: Unity then imports the textures again
        public override uint GetVersion() => 2;

        private void OnPreprocessTexture()
        {
            if (!assetPath.StartsWith(Folder)) return;
            var t = (TextureImporter)assetImporter;
            string name = System.IO.Path.GetFileNameWithoutExtension(assetPath);
            bool normal = name.EndsWith("_Normal"), mask = name.EndsWith("_Mask");
            t.textureType = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
            // must be said explicitly: imported as a cube map, Resources.Load<Texture2D> finds nothing
            t.textureShape = TextureImporterShape.Texture2D;
            t.sRGBTexture = !normal && !mask;
            t.alphaSource = mask ? TextureImporterAlphaSource.FromInput : TextureImporterAlphaSource.None;
            t.alphaIsTransparency = false;
            t.wrapMode = TextureWrapMode.Repeat;
            t.filterMode = FilterMode.Trilinear;
            t.anisoLevel = 8;
            t.mipmapEnabled = true;
            t.maxTextureSize = 1024;
            t.textureCompression = TextureImporterCompression.CompressedHQ;
        }
    }
}
