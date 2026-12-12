using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace Nachtwache.EditorTools
{
    /// <summary>
    /// One-time project setup, run automatically when the project is opened (and via the menu
    /// "Nachtwache/Projekt einrichten"):
    ///  - creates Main.unity and adds it to the build settings,
    ///  - creates Resources materials so the Standard-shader variants (emission, fade) survive
    ///    shader stripping in player builds (the game builds all materials at runtime),
    ///  - keeps all fog variants in builds (fog is enabled from code, not in the scene).
    /// Everything is idempotent.
    /// </summary>
    [InitializeOnLoad]
    public static class NachtwacheProjectSetup
    {
        private const string ScenePath = "Assets/Nachtwache/Scenes/Main.unity";
        private const string ResDir = "Assets/Nachtwache/Resources/Nachtwache";

        static NachtwacheProjectSetup()
        {
            EditorApplication.delayCall += () =>
            {
                if (EditorApplication.isPlayingOrWillChangePlaymode) return;
                if (File.Exists(ScenePath) && File.Exists(ResDir + "/NW_Lit.mat")) return;
                Run();
            };
        }

        [MenuItem("Nachtwache/Projekt einrichten")]
        public static void Run()
        {
            try
            {
                CreateMaterials();
                KeepFogVariants();
                CreateScene();
                PlayerSettings.companyName = "Nachtwache";
                PlayerSettings.productName = "Nachtwache";
                PlayerSettings.runInBackground = true;
                AssetDatabase.SaveAssets();
                Debug.Log("[Nachtwache] Projekt eingerichtet. Szene: " + ScenePath + " – einfach Play drücken.");
            }
            catch (System.Exception ex)
            {
                Debug.LogWarning("[Nachtwache] Einrichtung unvollständig: " + ex.Message);
            }
        }

        private static void CreateMaterials()
        {
            Directory.CreateDirectory(ResDir);
            var standard = Shader.Find("Standard");
            if (standard == null) return;
            if (!File.Exists(ResDir + "/NW_Lit.mat"))
                AssetDatabase.CreateAsset(new Material(standard) { name = "NW_Lit" }, ResDir + "/NW_Lit.mat");
            if (!File.Exists(ResDir + "/NW_Emissive.mat"))
            {
                var m = new Material(standard) { name = "NW_Emissive" };
                m.EnableKeyword("_EMISSION");
                m.SetColor("_EmissionColor", Color.white);
                m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
                AssetDatabase.CreateAsset(m, ResDir + "/NW_Emissive.mat");
            }
            if (!File.Exists(ResDir + "/NW_Fade.mat"))
            {
                var m = new Material(standard) { name = "NW_Fade" };
                m.SetFloat("_Mode", 2f);
                m.SetOverrideTag("RenderType", "Transparent");
                m.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
                m.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
                m.SetInt("_ZWrite", 0);
                m.EnableKeyword("_ALPHABLEND_ON");
                m.renderQueue = (int)RenderQueue.Transparent;
                AssetDatabase.CreateAsset(m, ResDir + "/NW_Fade.mat");
            }
            if (!File.Exists(ResDir + "/NW_FadeEmissive.mat"))
            {
                var m = new Material(AssetDatabase.LoadAssetAtPath<Material>(ResDir + "/NW_Fade.mat")) { name = "NW_FadeEmissive" };
                m.EnableKeyword("_EMISSION");
                AssetDatabase.CreateAsset(m, ResDir + "/NW_FadeEmissive.mat");
            }
        }

        private static void KeepFogVariants()
        {
            var assets = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/GraphicsSettings.asset");
            if (assets == null || assets.Length == 0) return;
            var so = new SerializedObject(assets[0]);
            Set(so, "m_FogStripping", 1);
            SetBool(so, "m_FogKeepLinear", true);
            SetBool(so, "m_FogKeepExp", true);
            SetBool(so, "m_FogKeepExp2", true);
            so.ApplyModifiedProperties();
        }

        private static void Set(SerializedObject so, string name, int v)
        {
            var p = so.FindProperty(name);
            if (p != null) p.intValue = v;
        }

        private static void SetBool(SerializedObject so, string name, bool v)
        {
            var p = so.FindProperty(name);
            if (p != null) p.boolValue = v;
        }

        private static void CreateScene()
        {
            if (!File.Exists(ScenePath))
            {
                Directory.CreateDirectory(Path.GetDirectoryName(ScenePath));
                var active = SceneManager.GetActiveScene();
                bool replaceUntitled = string.IsNullOrEmpty(active.path) && !active.isDirty;
                var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, replaceUntitled ? NewSceneMode.Single : NewSceneMode.Additive);
                EditorSceneManager.SaveScene(scene, ScenePath);
                if (!replaceUntitled) EditorSceneManager.CloseScene(scene, true);
            }
            var scenes = EditorBuildSettings.scenes;
            foreach (var s in scenes) if (s.path == ScenePath) return;
            var list = new System.Collections.Generic.List<EditorBuildSettingsScene>(scenes) { new EditorBuildSettingsScene(ScenePath, true) };
            EditorBuildSettings.scenes = list.ToArray();
        }
    }
}
